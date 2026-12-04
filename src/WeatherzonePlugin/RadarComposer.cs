using System.Runtime.Versioning;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text.Json;

namespace WeatherzonePlugin;

[SupportedOSPlatform("windows")]
internal sealed class RadarComposer(HttpClient http)
{
	private const int TileSize = 512;
	private const int FrameCount = 6;

	public async Task<RadarFrameSet> BuildAsync(double latitude, double longitude, int radarZoom, CancellationToken cancellationToken)
	{
		var timestamps = await LatestTimestampsAsync(cancellationToken);
		var (originX, originY, pixelX, pixelY) = TileWindow(longitude, latitude, radarZoom);
		var mapZoom = radarZoom + 1;
		var basemap = await LayerAsync("basemap", mapZoom, originX, originY, timestamps[0], staticLayer: true, cancellationToken);
		var borders = await LayerAsync("states", mapZoom, originX, originY, timestamps[0], staticLayer: true, cancellationToken);
		var labels = await LayerAsync("labels", mapZoom, originX, originY, timestamps[0], staticLayer: true, cancellationToken);

		var withLightning = new List<byte[]>();
		var radarOnly = new List<byte[]>();
		try
		{
			foreach (var timestamp in timestamps)
			{
				var radarTask = LayerAsync("radar", radarZoom, originX, originY, timestamp, staticLayer: false, cancellationToken);
				var lightningTask = LayerAsync("lightning", radarZoom, originX, originY, timestamp, staticLayer: false, cancellationToken);
				using var radar = await radarTask;
				using var lightning = await lightningTask;
				withLightning.Add(Compose(basemap, borders, radar, lightning, labels, pixelX, pixelY));
				radarOnly.Add(Compose(basemap, borders, radar, lightning: null, labels, pixelX, pixelY));
			}
		}
		finally
		{
			basemap.Dispose();
			borders.Dispose();
			labels.Dispose();
		}

		return new RadarFrameSet(withLightning, radarOnly);
	}

	public async Task<string?> NewestTimestampAsync(CancellationToken cancellationToken)
	{
		var stamps = await LatestTimestampsAsync(cancellationToken);
		return stamps.Length == 0 ? null : stamps[^1];
	}

	private async Task<string[]> LatestTimestampsAsync(CancellationToken cancellationToken)
	{
		using var json = JsonDocument.Parse(await http.GetStringAsync(
			new Uri("https://gs.weatherzone.com.au/cog-server/api/radar-bom-au/reflectivity-310/metadata"),
			cancellationToken));
		var stamps = json.RootElement.GetProperty("parameterValues").GetProperty("timestamp");
		var all = stamps.EnumerateArray().Select(item => item.GetString()).Where(item => item is not null).Cast<string>().ToArray();
		return all.TakeLast(FrameCount).ToArray();
	}

	private static (int OriginX, int OriginY, int PixelX, int PixelY) TileWindow(double longitude, double latitude, int zoom)
	{
		var span = 1 << zoom;
		var x = (longitude + 180d) / 360d * span;
		var sine = Math.Sin(latitude * Math.PI / 180d);
		var y = (0.5d - Math.Log((1d + sine) / (1d - sine)) / (4d * Math.PI)) * span;
		var tileX = (int)Math.Floor(x);
		var tileY = (int)Math.Floor(y);
		var originX = tileX - 1;
		var originY = tileY - 1;
		var pixelX = (int)Math.Round((x - originX) * TileSize);
		var pixelY = (int)Math.Round((y - originY) * TileSize);
		return (originX, originY, pixelX, pixelY);
	}

	private async Task<Bitmap> LayerAsync(string layer, int zoom, int originX, int originY, string timestamp, bool staticLayer, CancellationToken cancellationToken)
	{
		var tiles = new byte[9][];
		var downloads = new Task[9];
		for (var row = 0; row < 3; row++)
		{
			for (var column = 0; column < 3; column++)
			{
				var index = row * 3 + column;
				var url = TileUrl(layer, zoom, originY + row, originX + column, timestamp, staticLayer);
				downloads[index] = DownloadTileAsync(url, tiles, index, cancellationToken);
			}
		}

		await Task.WhenAll(downloads);
		var image = new Bitmap(TileSize * 3, TileSize * 3);
		using var graphics = Graphics.FromImage(image);
		for (var index = 0; index < tiles.Length; index++)
		{
			if (tiles[index] is not { Length: > 0 })
			{
				continue;
			}

			using var stream = new MemoryStream(tiles[index]);
			using var tile = new Bitmap(stream);
			graphics.DrawImage(tile, index % 3 * TileSize, index / 3 * TileSize, TileSize, TileSize);
		}

		return image;
	}

	private async Task DownloadTileAsync(string url, byte[][] tiles, int index, CancellationToken cancellationToken)
	{
		try
		{
			tiles[index] = await http.GetByteArrayAsync(new Uri(url), cancellationToken);
		}
		catch (HttpRequestException)
		{
		}
	}

	private static string TileUrl(string layer, int zoom, int row, int column, string timestamp, bool staticLayer)
	{
		if (!staticLayer)
		{
			var product = layer == "lightning"
				? "lightning-intensity/wztln-300s/tile/web-mercator-512/" + $"{zoom}/{row}/{column}/lightning-intensity/png"
				: "radar-bom-au/reflectivity-310/tile/web-mercator-512/" + $"{zoom}/{row}/{column}/radar-dbz-wz-ramp/png";
			return "https://gs.weatherzone.com.au/cog-server/api/"
				+ product
				+ $"?timestamp={Uri.EscapeDataString(timestamp)}";
		}

		var name = layer switch
		{
			"states" => "map:states",
			"labels" => "map:locations/map:text_white_small_v2",
			_ => "map:basemap"
		};
		var format = layer == "basemap" ? "image/jpeg" : "image/png";
		return $"https://gs.weatherzone.com.au/map/v1/wmts/rest/{name}/EPSG:900913_512/EPSG:900913_512:{zoom}/{row}/{column}?format={format}";
	}

	private static byte[] Compose(Bitmap basemap, Bitmap borders, Bitmap radar, Bitmap? lightning, Bitmap labels, int pixelX, int pixelY)
	{
		const int width = 1280;
		const int height = 800;
		using var frame = new Bitmap(width, height);
		using var graphics = Graphics.FromImage(frame);
		var left = Math.Clamp(pixelX - width / 2, 0, basemap.Width - width);
		var top = Math.Clamp(pixelY - height / 2, 0, basemap.Height - height);
		var source = new Rectangle(left, top, width, height);
		var destination = new Rectangle(0, 0, width, height);
		graphics.DrawImage(basemap, destination, source, GraphicsUnit.Pixel);
		graphics.DrawImage(borders, destination, source, GraphicsUnit.Pixel);
		graphics.DrawImage(radar, destination, source, GraphicsUnit.Pixel);
		if (lightning is not null)
		{
			graphics.DrawImage(lightning, destination, source, GraphicsUnit.Pixel);
		}

		graphics.DrawImage(labels, destination, source, GraphicsUnit.Pixel);
		using var output = new MemoryStream();
		frame.Save(output, ImageFormat.Png);
		return output.ToArray();
	}
}

internal sealed record RadarFrameSet(IReadOnlyList<byte[]> WithLightning, IReadOnlyList<byte[]> RadarOnly);
