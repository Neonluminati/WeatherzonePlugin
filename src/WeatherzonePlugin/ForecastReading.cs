namespace WeatherzonePlugin;

internal sealed record ForecastReading(
	string LocationName,
	string Summary,
	string Icon,
	int? Min,
	int? Max,
	string? ChanceOfRain,
	string? AmountOfRain,
	bool IsDay,
	DateOnly? ForecastDate);
