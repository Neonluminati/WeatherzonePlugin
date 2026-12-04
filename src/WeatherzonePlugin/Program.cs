using MacroDeck.Plugin.Hosting;
using MacroDeck.Plugin.Serilog;
using WeatherzonePlugin;

if (args.Contains("--fetch"))
{
	using var client = new WeatherClient();
	var reading = await client.GetAsync(args.Length > 1 ? args[1] : "2000", CancellationToken.None);
	Console.WriteLine($"{reading.LocationName} | {reading.Temperature:0}° | {reading.Days.Count} days | radar {reading.RadarName}");
	return;
}

var plugin = MacroDeckPlugin.CreatePlugin(args)
	.UseMacroDeckLogging()
	.RegisterIntegration<WeatherzoneIntegration>()
	.Build();

await plugin.RunAsync();
