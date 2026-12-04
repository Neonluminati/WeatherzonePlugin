namespace WeatherzonePlugin;

internal sealed class WeatherzoneClient : IDisposable
{
	private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(20) };

	public WeatherzoneClient()
	{
		_http.DefaultRequestHeaders.UserAgent.ParseAdd("WeatherzoneMacroDeck/1.0");
		_http.DefaultRequestHeaders.Accept.ParseAdd("text/html");
	}

	public async Task<ForecastReading> GetForecastAsync(string path, CancellationToken cancellationToken)
	{
		var normalized = LocationPath.Normalize(path);
		using var response = await _http.GetAsync(new Uri($"https://www.weatherzone.com.au/{normalized}"), cancellationToken);
		response.EnsureSuccessStatusCode();
		var html = await response.Content.ReadAsStringAsync(cancellationToken);
		return WeatherzonePageParser.Parse(html);
	}

	public void Dispose() => _http.Dispose();
}
