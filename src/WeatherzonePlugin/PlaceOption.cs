using System.Globalization;

namespace WeatherzonePlugin;

internal sealed record PlaceOption(string Name, string State, double Latitude, double Longitude, string Postcode)
{
	public string Label => string.IsNullOrWhiteSpace(State) ? Name : $"{Name}, {State}";

	public string Value => string.Join('|',
		Name,
		State,
		Latitude.ToString("0.0000", CultureInfo.InvariantCulture),
		Longitude.ToString("0.0000", CultureInfo.InvariantCulture),
		Postcode);

	public static PlaceOption? Parse(string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return null;
		}

		var parts = value.Split('|');
		if (parts.Length < 4
			|| !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var latitude)
			|| !double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var longitude))
		{
			return null;
		}

		return new PlaceOption(parts[0], parts[1], latitude, longitude, parts.Length > 4 ? parts[4] : "");
	}
}
