using System.Net.Http.Headers;
using System.Text.Json;

namespace WeatherzonePlugin;

internal sealed class WeatherClient : IDisposable
{
	private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(20) };

	public WeatherClient()
	{
		_http.DefaultRequestHeaders.UserAgent.ParseAdd("WeatherzoneMacroDeck/1.0");
	}

	public async Task<IReadOnlyList<PlaceOption>> FindPlacesAsync(string postcode, CancellationToken cancellationToken)
	{
		using var placeResponse = await _http.GetAsync(new Uri($"https://api.zippopotam.us/au/{postcode}"), cancellationToken);
		if (placeResponse.StatusCode == System.Net.HttpStatusCode.NotFound)
		{
			return [];
		}

		placeResponse.EnsureSuccessStatusCode();
		using var placeJson = JsonDocument.Parse(await placeResponse.Content.ReadAsStringAsync(cancellationToken));
		var places = placeJson.RootElement.GetProperty("places");
		var options = new List<PlaceOption>();
		foreach (var place in places.EnumerateArray())
		{
			var name = place.GetProperty("place name").GetString() ?? postcode;
			var state = place.GetProperty("state abbreviation").GetString() ?? "";
			var latitude = double.Parse(place.GetProperty("latitude").GetString()!, System.Globalization.CultureInfo.InvariantCulture);
			var longitude = double.Parse(place.GetProperty("longitude").GetString()!, System.Globalization.CultureInfo.InvariantCulture);
			options.Add(new PlaceOption(name, state, latitude, longitude, postcode));
		}

		return options
			.DistinctBy(option => option.Value)
			.OrderBy(option => option.Label, StringComparer.OrdinalIgnoreCase)
			.ToArray();
	}

	public async Task<IReadOnlyList<PlaceOption>> FindByNameAsync(string name, CancellationToken cancellationToken)
	{
		var uri = new Uri(
			"https://geocoding-api.open-meteo.com/v1/search?name="
			+ Uri.EscapeDataString(name)
			+ "&count=20&language=en&format=json&countryCode=AU");
		using var response = await _http.GetAsync(uri, cancellationToken);
		response.EnsureSuccessStatusCode();
		using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
		if (!json.RootElement.TryGetProperty("results", out var results))
		{
			return [];
		}

		var options = new List<PlaceOption>();
		foreach (var place in results.EnumerateArray())
		{
			var placeName = place.GetProperty("name").GetString();
			if (string.IsNullOrWhiteSpace(placeName))
			{
				continue;
			}

			var state = StateCode(place.TryGetProperty("admin1", out var admin) ? admin.GetString() : null);
			var postcode = "";
			if (place.TryGetProperty("postcodes", out var postcodes) && postcodes.GetArrayLength() > 0)
			{
				postcode = postcodes[0].GetString() ?? "";
			}

			options.Add(new PlaceOption(
				placeName,
				state,
				place.GetProperty("latitude").GetDouble(),
				place.GetProperty("longitude").GetDouble(),
				postcode));
		}

		return options
			.DistinctBy(option => option.Label)
			.ToArray();
	}

	private static string StateCode(string? admin) => admin switch
	{
		"New South Wales" => "NSW",
		"Victoria" => "VIC",
		"Queensland" => "QLD",
		"South Australia" => "SA",
		"Western Australia" => "WA",
		"Tasmania" => "TAS",
		"Northern Territory" => "NT",
		"Australian Capital Territory" => "ACT",
		_ => admin ?? ""
	};

	public async Task<IReadOnlyList<PlaceOption>> FindAsync(string? postcode, string? location, CancellationToken cancellationToken)
	{
		postcode = postcode?.Trim() ?? "";
		location = location?.Trim() ?? "";
		var hasPostcode = postcode.Length == 4 && postcode.All(char.IsDigit);
		var hasLocation = location.Length > 0;
		IReadOnlyList<PlaceOption> places = [];

		if (hasPostcode)
		{
			places = await FindPlacesAsync(postcode, cancellationToken);
			if (hasLocation)
			{
				places = places
					.Where(place => place.Name.Contains(location, StringComparison.OrdinalIgnoreCase)
						|| location.Contains(place.Name, StringComparison.OrdinalIgnoreCase))
					.ToArray();
			}
		}

		if (places.Count == 0 && hasLocation)
		{
			places = await FindByNameAsync(location, cancellationToken);
			if (hasPostcode)
			{
				var inPostcode = places.Where(place => place.Postcode == postcode).ToArray();
				if (inPostcode.Length > 0)
				{
					places = inPostcode;
				}
			}
		}

		return places;
	}

	public Task<PlaceForecast> GetAsync(string postcode, CancellationToken cancellationToken)
		=> GetAsync(postcode, place: null, cancellationToken);

	[System.Runtime.Versioning.SupportedOSPlatform("windows")]
	public async Task<PlaceForecast> GetAsync(string postcode, PlaceOption? place, CancellationToken cancellationToken)
	{
		place ??= (await FindPlacesAsync(postcode, cancellationToken)).FirstOrDefault()
			?? throw new InvalidOperationException($"No places found for postcode {postcode}.");

		var name = place.Name;
		var state = place.State;
		var latitude = place.Latitude;
		var longitude = place.Longitude;

		var token = await AnonymousTokenAsync(cancellationToken);
		var locationCode = await AplocCodeAsync(name, latitude, longitude, token, cancellationToken);
		using var observationJson = await GetJsonAsync(
			$"https://www.weatherzone.com/api/observation/latest?locationType=APLOC&locationCode={locationCode}",
			token,
			cancellationToken);
		var observation = FirstObject(observationJson.RootElement);
		var temperature = ReadDouble(observation, "temperature");
		var observedAt = observation.TryGetProperty("timestamp", out var stamp) ? stamp.GetString() : null;

		using var mappedJson = await GetJsonAsync(
			$"https://wz6.wxapi.com.au/weather/mapped-location/APLOC/{locationCode}/FORECAST_DAILY",
			token,
			cancellationToken);
		var mapped = mappedJson.RootElement.GetProperty("body");
		var forecastType = mapped.GetProperty("locationType").GetString();
		var forecastCode = mapped.GetProperty("locationCode").GetString();
		var forecastSource = mapped.GetProperty("dataType").GetString();
		using var dailyJson = await GetJsonAsync(
			$"https://wz6.wxapi.com.au/weather/forecast/daily/{forecastType}/{forecastCode}/{forecastSource}?days=7",
			token,
			cancellationToken);

		var days = ReadDays(dailyJson.RootElement).Take(5).ToArray();
		if (days.Length == 0)
		{
			throw new InvalidOperationException("Weatherzone returned no daily forecast.");
		}

		var radar = RadarSites.Nearest(latitude, longitude);
		var hour = observedAt is not null && DateTimeOffset.TryParse(observedAt, out var when)
			? when.ToOffset(TimeSpan.FromHours(11)).Hour
			: DateTimeOffset.Now.Hour;

		return new PlaceForecast(
			postcode,
			state is null ? name : $"{name}, {state}",
			latitude,
			longitude,
			temperature,
			days[0].Code,
			hour is >= 6 and < 19,
			days,
			radar.Id,
			radar.Name,
			[]);
	}

	private async Task<string> AnonymousTokenAsync(CancellationToken cancellationToken)
	{
		using var json = JsonDocument.Parse(await _http.GetStringAsync(new Uri("https://wz6.wxapi.com.au/token/anonymous"), cancellationToken));
		return json.RootElement.GetProperty("body").GetString()
			?? throw new InvalidOperationException("Weatherzone did not return a session.");
	}

	private async Task<string> AplocCodeAsync(string name, double latitude, double longitude, string token, CancellationToken cancellationToken)
	{
		var query = Uri.EscapeDataString(name);
		using var search = await GetJsonAsync(
			$"https://wz6.wxapi.com.au/weather/search/location?q={query}&weatherData=false",
			token,
			cancellationToken);
		var match = FindAploc(search.RootElement, name);
		if (match is not null)
		{
			return match;
		}

		var culture = System.Globalization.CultureInfo.InvariantCulture;
		using var nearest = await GetJsonAsync(
			$"https://wz6.wxapi.com.au/weather/search/location/nearest?latitude={latitude.ToString(culture)}&longitude={longitude.ToString(culture)}&weatherData=false",
			token,
			cancellationToken);
		return FindAploc(nearest.RootElement, name)
			?? throw new InvalidOperationException($"Weatherzone has no location for {name}.");
	}

	private static string? FindAploc(JsonElement element, string name)
	{
		string? fallback = null;
		foreach (var node in Walk(element, 0))
		{
			if (node.ValueKind != JsonValueKind.Object
				|| !node.TryGetProperty("locationType", out var type)
				|| type.GetString() != "APLOC"
				|| !node.TryGetProperty("locationCode", out var code))
			{
				continue;
			}

			fallback ??= code.GetString();
			if (node.TryGetProperty("name", out var placeName)
				&& string.Equals(placeName.GetString(), name, StringComparison.OrdinalIgnoreCase))
			{
				return code.GetString();
			}
		}

		return fallback;
	}

	private static IEnumerable<ForecastDay> ReadDays(JsonElement element)
	{
		foreach (var node in Walk(element, 0))
		{
			if (node.ValueKind != JsonValueKind.Object || !node.TryGetProperty("date", out var dateNode))
			{
				continue;
			}

			if (!TryTemperatures(node, out var min, out var max))
			{
				continue;
			}

			var label = FirstString(node, "precis", "precisCode", "summary", "description", "icon") ?? "";
			if (!DateOnly.TryParse(dateNode.GetString(), System.Globalization.CultureInfo.InvariantCulture, out var date))
			{
				continue;
			}

			yield return new ForecastDay(date, CodeFrom(label), min, max);
		}
	}

	private static bool TryTemperatures(JsonElement node, out int min, out int max)
	{
		min = 0;
		max = 0;
		if (node.TryGetProperty("temperature", out var temperature) && temperature.ValueKind == JsonValueKind.Object)
		{
			if (temperature.TryGetProperty("min", out var minNode) && temperature.TryGetProperty("max", out var maxNode))
			{
				min = (int)Math.Round(minNode.GetDouble());
				max = (int)Math.Round(maxNode.GetDouble());
				return true;
			}
		}

		double? low = ReadOptional(node, "temperatureMin", "minTemperature", "tempMin");
		double? high = ReadOptional(node, "temperatureMax", "maxTemperature", "tempMax");
		if (low is null || high is null)
		{
			return false;
		}

		min = (int)Math.Round(low.Value);
		max = (int)Math.Round(high.Value);
		return true;
	}

	private static int CodeFrom(string label)
	{
		var text = label.ToLowerInvariant();
		if (text.Contains("thunder")) return 95;
		if (text.Contains("snow")) return 71;
		if (text.Contains("shower") || text.Contains("rain")) return 80;
		if (text.Contains("drizzle")) return 51;
		if (text.Contains("fog")) return 45;
		if (text.Contains("cloud") || text.Contains("overcast")) return 3;
		if (text.Contains("mostly") || text.Contains("partly")) return 2;
		if (text.Contains("sunny") || text.Contains("clear") || text.Contains("fine")) return 1;
		return 2;
	}

	private static JsonElement FirstObject(JsonElement element)
	{
		if (element.ValueKind == JsonValueKind.Array && element.GetArrayLength() > 0)
		{
			return element[0];
		}

		if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty("body", out var body))
		{
			return FirstObject(body);
		}

		return element;
	}

	private static double ReadDouble(JsonElement node, string name)
		=> node.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
			? value.GetDouble()
			: throw new InvalidOperationException("Weatherzone observation had no temperature.");

	private static double? ReadOptional(JsonElement node, params string[] names)
	{
		foreach (var name in names)
		{
			if (node.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number)
			{
				return value.GetDouble();
			}
		}

		return null;
	}

	private static string? FirstString(JsonElement node, params string[] names)
	{
		foreach (var name in names)
		{
			if (node.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
			{
				return value.GetString();
			}
		}

		return null;
	}

	private static IEnumerable<JsonElement> Walk(JsonElement element, int depth)
	{
		if (depth > 6)
		{
			yield break;
		}

		yield return element;
		if (element.ValueKind == JsonValueKind.Array)
		{
			foreach (var item in element.EnumerateArray())
			{
				foreach (var child in Walk(item, depth + 1))
				{
					yield return child;
				}
			}
		}
		else if (element.ValueKind == JsonValueKind.Object)
		{
			foreach (var property in element.EnumerateObject())
			{
				foreach (var child in Walk(property.Value, depth + 1))
				{
					yield return child;
				}
			}
		}
	}

	private async Task<JsonDocument> GetJsonAsync(string url, string token, CancellationToken cancellationToken)
	{
		using var request = new HttpRequestMessage(HttpMethod.Get, url);
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
		using var response = await _http.SendAsync(request, cancellationToken);
		response.EnsureSuccessStatusCode();
		return JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
	}

	[System.Runtime.Versioning.SupportedOSPlatform("windows")]
	public Task<IReadOnlyList<byte[]>> RadarFramesAsync(double latitude, double longitude, int zoom, CancellationToken cancellationToken)
		=> new RadarComposer(_http).BuildAsync(latitude, longitude, zoom, cancellationToken);

	public Task<string?> NewestRadarTimestampAsync(CancellationToken cancellationToken)
		=> new RadarComposer(_http).NewestTimestampAsync(cancellationToken);

	public void Dispose() => _http.Dispose();
}
