namespace WeatherzonePlugin;

internal static class RadarSites
{
	private static readonly (string Id, string Name, double Latitude, double Longitude)[] Sites =
	[
		("071", "Sydney", -33.70, 151.21),
		("003", "Wollongong", -34.26, 150.87),
		("004", "Newcastle", -32.73, 151.98),
		("040", "Canberra", -35.66, 149.51),
		("028", "Grafton", -29.62, 152.95),
		("053", "Moree", -29.50, 149.85),
		("069", "Namoi", -31.02, 150.19),
		("055", "Wagga Wagga", -35.16, 147.46),
		("093", "Brewarrina", -29.96, 146.81),
		("094", "Hillston", -33.49, 145.52),
		("096", "Yeoval", -32.75, 148.68),
		("002", "Melbourne", -37.86, 144.75),
		("001", "Broadmeadows", -37.69, 144.95),
		("068", "Bairnsdale", -37.89, 147.56),
		("097", "Mildura", -34.24, 142.09),
		("095", "Rainbow", -35.99, 141.99),
		("049", "Yarrawonga", -36.03, 146.02),
		("066", "Brisbane", -27.72, 153.24),
		("019", "Cairns", -16.82, 145.68),
		("106", "Townsville", -19.42, 146.55),
		("024", "Bowen", -20.01, 148.07),
		("072", "Emerald", -23.55, 148.24),
		("023", "Gladstone", -23.86, 151.26),
		("008", "Gympie", -26.18, 152.66),
		("022", "Mackay", -21.12, 149.22),
		("075", "Mount Isa", -20.71, 139.56),
		("056", "Longreach", -23.44, 144.27),
		("067", "Warrego", -26.41, 146.26),
		("078", "Weipa", -12.67, 141.92),
		("036", "Mornington Island", -16.66, 139.17),
		("041", "Willis Island", -16.29, 149.97),
		("074", "Greenvale", -19.00, 145.00),
		("098", "Taroom", -25.65, 149.80),
		("107", "Richmond", -20.75, 143.14),
		("064", "Adelaide", -34.62, 138.47),
		("033", "Ceduna", -32.13, 133.70),
		("014", "Mount Gambier", -37.75, 140.78),
		("027", "Woomera", -31.16, 136.80),
		("070", "Perth", -32.39, 115.87),
		("031", "Albany", -34.94, 117.82),
		("017", "Broome", -17.95, 122.24),
		("005", "Carnarvon", -24.88, 113.67),
		("015", "Dampier", -20.65, 116.71),
		("032", "Esperance", -33.83, 121.89),
		("006", "Geraldton", -28.80, 114.70),
		("044", "Giles", -25.03, 128.30),
		("039", "Halls Creek", -18.23, 127.66),
		("048", "Kalgoorlie", -30.79, 121.45),
		("029", "Learmonth", -22.10, 114.00),
		("016", "Port Hedland", -20.37, 118.63),
		("058", "South Doodlakine", -31.77, 117.95),
		("079", "Watheroo", -30.30, 116.29),
		("007", "Wyndham", -15.45, 128.12),
		("063", "Darwin", -12.46, 130.93),
		("009", "Gove", -12.28, 136.82),
		("042", "Katherine", -14.47, 132.26),
		("025", "Alice Springs", -23.80, 133.89),
		("077", "Warruwi", -11.65, 133.38),
		("076", "Hobart", -43.05, 147.48),
		("037", "Hobart Airport", -42.84, 147.51),
		("052", "North West Tasmania", -41.18, 145.58)
	];

	public static (string Id, string Name) Nearest(double latitude, double longitude)
	{
		var best = Sites[0];
		var bestDistance = double.MaxValue;
		var latitudeScale = Math.Cos(latitude * Math.PI / 180);
		foreach (var site in Sites)
		{
			var dLat = site.Latitude - latitude;
			var dLon = (site.Longitude - longitude) * latitudeScale;
			var distance = dLat * dLat + dLon * dLon;
			if (distance < bestDistance)
			{
				best = site;
				bestDistance = distance;
			}
		}

		return (best.Id, best.Name);
	}
}
