using MacroDeck.Sdk.Weather;

namespace WeatherzonePlugin;

internal sealed class WeatherzoneStation(WeatherzoneIntegration integration) : IWeatherStation
{
	public Task<WeatherSnapshot> GetSnapshotAsync(CancellationToken cancellationToken = default)
	{
		var reading = integration.Current;
		if (reading is null)
		{
			return Task.FromResult(WeatherSnapshot.Unavailable(integration.LocationName));
		}

		var days = reading.Days
			.Select(day => new WeatherForecastDay(day.Date, WeatherText.Condition(day.Code), day.Min, day.Max))
			.ToArray();

		return Task.FromResult(new WeatherSnapshot
		{
			IsAvailable = true,
			LocationName = integration.Place?.Label ?? reading.LocationName,
			Unit = TemperatureUnit.Celsius,
			Temperature = reading.Temperature,
			Condition = WeatherText.Condition(reading.WeatherCode),
			IsDay = reading.IsDay,
			Days = days
		});
	}
}
