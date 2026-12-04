using MacroDeck.Sdk.Weather;

namespace WeatherzonePlugin;

internal static class ConditionMap
{
	public static WeatherCondition FromIcon(string icon, string summary)
	{
		var text = $"{icon} {summary}".ToLowerInvariant();
		if (text.Contains("thunder", StringComparison.Ordinal) || text.Contains("storm", StringComparison.Ordinal))
		{
			return WeatherCondition.Thunderstorm;
		}

		if (text.Contains("snow", StringComparison.Ordinal))
		{
			return WeatherCondition.Snow;
		}

		if (text.Contains("fog", StringComparison.Ordinal))
		{
			return WeatherCondition.Fog;
		}

		if (text.Contains("shower", StringComparison.Ordinal))
		{
			return WeatherCondition.RainShowers;
		}

		if (text.Contains("drizzle", StringComparison.Ordinal))
		{
			return WeatherCondition.Drizzle;
		}

		if (text.Contains("rain", StringComparison.Ordinal))
		{
			return WeatherCondition.Rain;
		}

		if (text.Contains("partly", StringComparison.Ordinal)
			|| text.Contains("mostly cloudy", StringComparison.Ordinal)
			|| text.Contains("mostly_cloudy", StringComparison.Ordinal))
		{
			return WeatherCondition.PartlyCloudy;
		}

		if (text.Contains("cloud", StringComparison.Ordinal) || text.Contains("overcast", StringComparison.Ordinal))
		{
			return WeatherCondition.Overcast;
		}

		if (text.Contains("mostly sunny", StringComparison.Ordinal) || text.Contains("mostly_sunny", StringComparison.Ordinal))
		{
			return WeatherCondition.MainlyClear;
		}

		if (text.Contains("sunny", StringComparison.Ordinal) || text.Contains("clear", StringComparison.Ordinal))
		{
			return WeatherCondition.Clear;
		}

		return WeatherCondition.Unknown;
	}
}
