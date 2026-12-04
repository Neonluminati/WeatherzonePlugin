using MacroDeck.Sdk.Weather;

namespace WeatherzonePlugin;

internal static class WeatherText
{
	public static string Summary(int code) => code switch
	{
		0 => "Clear",
		1 or 2 => "Mostly sunny",
		3 => "Cloudy",
		45 or 48 => "Fog",
		51 or 53 or 55 or 56 or 57 => "Drizzle",
		61 or 63 or 65 => "Rain",
		66 or 67 => "Freezing rain",
		71 or 73 or 75 or 77 => "Snow",
		80 or 81 or 82 => "Showers",
		85 or 86 => "Snow showers",
		95 or 96 or 99 => "Thunderstorm",
		_ => "Unknown"
	};

	public static string Glyph(int code) => code switch
	{
		0 or 1 => "☀",
		2 => "🌤",
		3 => "☁",
		45 or 48 => "🌫",
		51 or 53 or 55 or 56 or 57 => "🌦",
		71 or 73 or 75 or 77 or 85 or 86 => "❄",
		95 or 96 or 99 => "⛈",
		>= 61 and <= 82 => "🌧",
		_ => "☁"
	};

	public static WeatherCondition Condition(int code) => code switch
	{
		0 => WeatherCondition.Clear,
		1 => WeatherCondition.MainlyClear,
		2 => WeatherCondition.PartlyCloudy,
		3 => WeatherCondition.Overcast,
		45 or 48 => WeatherCondition.Fog,
		51 or 53 or 55 => WeatherCondition.Drizzle,
		61 or 63 or 65 => WeatherCondition.Rain,
		71 or 73 or 75 or 77 => WeatherCondition.Snow,
		80 or 81 or 82 => WeatherCondition.RainShowers,
		85 or 86 => WeatherCondition.SnowShowers,
		95 or 96 or 99 => WeatherCondition.Thunderstorm,
		_ => WeatherCondition.Unknown
	};
}
