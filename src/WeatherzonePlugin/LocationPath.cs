namespace WeatherzonePlugin;

internal static class LocationPath
{
	public const string Default = "nsw/sydney/sydney";

	public static string Normalize(string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return Default;
		}

		var text = value.Trim();
		if (Uri.TryCreate(text, UriKind.Absolute, out var uri)
			&& uri.Host.Contains("weatherzone.com", StringComparison.OrdinalIgnoreCase))
		{
			text = uri.AbsolutePath;
		}

		text = text.Trim().Trim('/');
		if (text.StartsWith("au/", StringComparison.OrdinalIgnoreCase))
		{
			text = text[3..];
		}

		return string.IsNullOrWhiteSpace(text) ? Default : text.ToLowerInvariant();
	}
}
