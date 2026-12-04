using System.Text.Json;
using System.Text.RegularExpressions;

namespace WeatherzonePlugin;

internal static partial class WeatherzonePageParser
{
	public static ForecastReading Parse(string html)
	{
		var match = NextData().Match(html);
		if (!match.Success)
		{
			throw new FormatException("Weatherzone page did not include location data.");
		}

		using var document = JsonDocument.Parse(match.Groups[1].Value);
		var page = document.RootElement.GetProperty("props").GetProperty("pageProps");
		var location = page.GetProperty("location");
		var forecast = page.GetProperty("forecast");
		var temperature = forecast.GetProperty("temperature");

		var name = location.GetProperty("name").GetString() ?? "Unknown";
		var state = location.TryGetProperty("stateCode", out var stateCode) ? stateCode.GetString() : null;
		var summary = forecast.GetProperty("summary").GetString() ?? "Unknown";
		var icon = forecast.TryGetProperty("icon", out var iconValue) ? iconValue.GetString() ?? "" : "";

		int? min = temperature.TryGetProperty("min", out var minValue) && minValue.TryGetInt32(out var minNumber) ? minNumber : null;
		int? max = temperature.TryGetProperty("max", out var maxValue) && maxValue.TryGetInt32(out var maxNumber) ? maxNumber : null;

		string? rain = forecast.TryGetProperty("chanceOfRain", out var rainValue) ? rainValue.GetString() : null;
		string? amount = forecast.TryGetProperty("amountOfRain", out var amountValue) ? amountValue.GetString() : null;

		DateOnly? date = null;
		var isDay = true;
		if (location.TryGetProperty("timeZoneDateTime", out var clock)
			&& clock.TryGetProperty("dateTime", out var dateTime)
			&& DateTimeOffset.TryParse(dateTime.GetString(), out var local))
		{
			isDay = local.Hour is >= 6 and < 19;
			date = DateOnly.FromDateTime(local.Date);
		}

		var label = forecast.TryGetProperty("label", out var labelValue) ? labelValue.GetString() : null;
		if (string.Equals(label, "Tomorrow", StringComparison.OrdinalIgnoreCase) && date is not null)
		{
			date = date.Value.AddDays(1);
		}

		return new ForecastReading(
			state is null ? name : $"{name}, {state}",
			summary,
			icon,
			min,
			max,
			rain,
			amount,
			isDay,
			date);
	}

	[GeneratedRegex("""<script id="__NEXT_DATA__"[^>]*>(.*?)</script>""", RegexOptions.Singleline)]
	private static partial Regex NextData();
}
