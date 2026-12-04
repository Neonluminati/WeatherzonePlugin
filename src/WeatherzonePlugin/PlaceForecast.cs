namespace WeatherzonePlugin;

internal sealed record ForecastDay(DateOnly Date, int Code, int Min, int Max);

internal sealed record PlaceForecast(
	string Postcode,
	string LocationName,
	double Latitude,
	double Longitude,
	double Temperature,
	int WeatherCode,
	bool IsDay,
	IReadOnlyList<ForecastDay> Days,
	string RadarId,
	string RadarName,
	IReadOnlyList<byte[]> RadarFrames);
