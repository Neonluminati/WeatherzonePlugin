using MacroDeck.Plugin.Hosting.Integrations;
using MacroDeck.Plugin.Hosting.Integrations.HostApis;
using MacroDeck.Plugin.Protocol.Handshake;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.ConfigFlow;
using MacroDeck.Sdk.Ui;
using MacroDeck.Sdk.Weather;
using MacroDeck.Sdk.Widgets;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.Resources;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using Serilog;

namespace WeatherzonePlugin;

public sealed class WeatherzoneIntegration : IPluginIntegration, IConfigFlowProvider, IConfigEntryLifecycle, IWeatherProvider, IWidgetTypeProvider, IUiProvider
{
	internal const string StationId = "location";
	private const string RadarViewId = "radar";
	private const double ScaleLow = 5;
	private const double ScaleHigh = 45;

	private readonly WeatherClient _client = new();
	private readonly IPluginCatalogNotifier _catalogNotifier;
	private readonly ILogger _logger;
	private readonly CancellationTokenSource _stop = new();
	private readonly UiState<PlaceForecast?> _reading = new(null);
	private readonly UiState<string> _placeName = new("Sydney, NSW");
	private Task _loop = Task.CompletedTask;
	private IIntegrationContext? _context;
	private string? _widgetTypeId;
	private readonly UiState<int> _radarZoom = new(1);
	private readonly UiState<int> _radarFrame = new(0);
	private readonly UiState<bool> _showLightning = new(true);
	private readonly UiState<int> _radarRevision = new(0);
	private readonly RadarLoop[] _radarLoops = [new(), new(), new()];
	private UiResource? _radar;
	private string? _radarStamp;
	private int _zoomLoading;
	private IUiEventOrigin? _pressOrigin;

	public WeatherzoneIntegration(IPluginCatalogNotifier catalogNotifier, ILogger logger)
	{
		_catalogNotifier = catalogNotifier;
		_logger = logger.ForContext<WeatherzoneIntegration>();
		Station = new WeatherzoneStation(this);
	}

	public IReadOnlyList<IActionDefinition> Actions { get; } = [];

	internal WeatherzoneStation Station { get; }

	internal string Postcode { get; private set; } = "2000";

	internal PlaceOption? Place { get; private set; }

	internal string LocationName { get; private set; } = "Sydney, NSW";

	internal PlaceForecast? Current => _reading.Value;

	public async Task InitializeAsync(IIntegrationContext context)
	{
		_context = context;
		await LoadLocationAsync(_stop.Token);
		await RefreshAsync(_stop.Token, includeRadar: true);
		_loop = Task.Run(() => RefreshLoopAsync(_stop.Token));
		_ = Task.Run(() => PlayRadarAsync(_stop.Token));
		_catalogNotifier.CatalogChanged(CapabilityKinds.Weather, reason: "location config applied");
	}

	public async Task ShutdownAsync()
	{
		await _stop.CancelAsync();
		try
		{
			await _loop;
		}
		catch (OperationCanceledException)
		{
		}

		_client.Dispose();
		_context = null;
	}

	public IConfigFlow CreateConfigFlow() => new LocationConfigFlow();

	public async Task<bool> ReloadEntriesAsync(CancellationToken cancellationToken = default)
	{
		await LoadLocationAsync(cancellationToken);
		_reading.Value = null;
		_radarStamp = null;
		_radarLoops[0] = new RadarLoop();
		_radarLoops[1] = new RadarLoop();
		_radarLoops[2] = new RadarLoop();
		_catalogNotifier.CatalogChanged(CapabilityKinds.Weather, reason: "location changed");
		await RefreshAsync(cancellationToken, includeRadar: true);
		return true;
	}

	private async Task LoadLocationAsync(CancellationToken cancellationToken)
	{
		if (_context is null)
		{
			return;
		}

		var entries = await _context.Config.GetEntriesAsync();
		if (entries.Count == 0)
		{
			return;
		}

		var stored = await _context.Config.GetStringAsync(entries[0].Id, LocationConfigFlow.PostcodeField);
		if (LocationConfigFlow.IsPostcode(stored))
		{
			Postcode = stored!.Trim();
		}

		Place = PlaceOption.Parse(await _context.Config.GetStringAsync(entries[0].Id, LocationConfigFlow.PlaceField));
		var location = await _context.Config.GetStringAsync(entries[0].Id, LocationConfigFlow.LocationField);
		if (Place is null && (LocationConfigFlow.IsPostcode(Postcode) || !string.IsNullOrWhiteSpace(location)))
		{
			Place = (await _client.FindAsync(Postcode, location, cancellationToken)).FirstOrDefault();
		}

		if (LocationConfigFlow.IsPostcode(Place?.Postcode))
		{
			Postcode = Place!.Postcode;
		}

		if (Place is not null)
		{
			LocationName = Place.Label;
			_placeName.Value = Place.Label;
		}
	}

	public bool AllowsMultipleConfigurations => false;

	public IReadOnlyList<WeatherStationInstance> GetInstances()
		=> [new WeatherStationInstance(StationId, LocationName)];

	public IWeatherStation? GetStation(string instanceId)
		=> string.Equals(instanceId, StationId, StringComparison.Ordinal) ? Station : null;

	public async Task InitializeAsync(IWidgetTypeProviderContext context, CancellationToken cancellationToken = default)
	{
		var registration = await context.RegisterWidgetTypeAsync(
			new WidgetTypeDescriptor(
				"forecast",
				"Weatherzone",
				"Forecast for an Australian postcode. Press the tile for the nearest radar."),
			cancellationToken);
		_widgetTypeId = registration.WidgetTypeId;
	}

	public IReadOnlyList<UiSurfaceDeclaration> Surfaces { get; } =
	[
		new() { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared },
		new() { Kind = UiSurfaceKinds.Preview, SessionMode = UiSessionModes.Shared },
		new() { Kind = UiSurfaceKinds.Dialog, SessionMode = UiSessionModes.Exclusive }
	];

	public Task<IUiSession?> CreateSessionAsync(UiSessionRequest request, CancellationToken cancellationToken)
	{
		var surface = request.Surface;
		if (surface.Kind == UiSurfaceKinds.Dialog)
		{
			if (surface.Attributes[UiDialogSurfaceAttributes.ViewId].GetString() != RadarViewId)
			{
				return Task.FromResult<IUiSession?>(null);
			}

			return Task.FromResult<IUiSession?>(new ForecastSession(new UiView(surface, RadarDialog()), _ => { }));
		}

		if (surface.Kind is not (UiSurfaceKinds.Widget or UiSurfaceKinds.Preview))
		{
			return Task.FromResult<IUiSession?>(null);
		}

		if (_widgetTypeId is not null
			&& surface.Attributes[UiWidgetSurfaceAttributes.WidgetType].GetString() != _widgetTypeId)
		{
			return Task.FromResult<IUiSession?>(null);
		}

		var session = new ForecastSession(new UiView(surface, BuildTile()), RememberPress);
		return Task.FromResult<IUiSession?>(session);
	}

	private UiButton BuildTile() => new()
	{
		Key = "weatherzone",
		Background = "transparent",
		Padding = 0.06,
		Events = [UiEventHandler.On(UiComponentEvents.Press, OpenRadar)],
		Children =
		[
			new UiStack
			{
				Key = "body",
				Justify = UiComponentJustify.SpaceBetween,
				Gap = UiSize.FromBasis(0.02, 0.08),
				Fill = true,
				Children =
				[
					new UiStack
					{
						Key = "now",
						Direction = UiComponentDirections.Horizontal,
						Justify = UiComponentJustify.SpaceBetween,
						Align = "center",
						Children =
						[
							new UiTextRun
							{
								Key = "now-icon",
								Text = UiText.From(() => Current is { } reading ? WeatherText.Glyph(reading.WeatherCode) : "…"),
								Size = UiSize.FromBasis(0.2, 0.34)
							},
							new UiTextRun
							{
								Key = "now-temp",
								Text = UiText.From(() => Current is { } reading ? $"{Math.Round(reading.Temperature):0}°" : "—"),
								Size = UiSize.FromBasis(0.24, 0.4),
								Weight = UiComponentTextWeights.Bold
							}
						]
					},
					new UiTextRun
					{
						Key = "summary",
						Text = UiText.From(() => Current is { } reading ? WeatherText.Summary(reading.WeatherCode) : "Loading"),
						Size = UiSize.FromBasis(0.1, 0.2),
						Weight = UiComponentTextWeights.Bold,
						MaxLines = 1
					},
					new UiTextRun
					{
						Key = "location",
						Text = UiText.From(() => _placeName.Value),
						Size = UiSize.FromBasis(0.065, 0.14),
						Role = UiComponentTextRoles.Secondary,
						MaxLines = 1
					},
					new UiStack
					{
						Key = "days",
						Gap = UiSize.FromBasis(0.012, 0.04),
						Fill = true,
						Children = Enumerable.Range(0, 5).Select(DayRow).ToArray()
					}
				]
			}
		]
	};

	private UiStack DayRow(int index) => new()
	{
		Key = $"day-{index}",
		Direction = UiComponentDirections.Horizontal,
		Align = "center",
		Gap = UiSize.FromBasis(0.012, 0.04),
		Fill = true,
		Children =
		[
			new UiTextRun
			{
				Key = "dow",
				Text = UiText.From(() => DayLabel(index)),
				Size = UiSize.FromBasis(0.08, 0.72),
				Weight = UiComponentTextWeights.Bold,
				MainSize = 0.14
			},
			new UiTextRun
			{
				Key = "glyph",
				Text = UiText.From(() => Day(index) is { } day ? WeatherText.Glyph(day.Code) : ""),
				Size = UiSize.FromBasis(0.08, 0.72),
				MainSize = 0.12
			},
			new UiTextRun
			{
				Key = "min",
				Text = UiText.From(() => Day(index) is { } day ? $"{day.Min}°" : ""),
				Size = UiSize.FromBasis(0.075, 0.7),
				Align = "end",
				MainSize = 0.16
			},
			new UiRangeBar
			{
				Key = "bar",
				Start = UiValue.From(() => Position(Day(index)?.Min)),
				End = UiValue.From(() => Position(Day(index)?.Max)),
				StartColor = "#7CDB4A",
				EndColor = "#E85D04",
				Thickness = UiSize.FromBasis(0.035, 0.4),
				Fill = true
			},
			new UiTextRun
			{
				Key = "max",
				Text = UiText.From(() => Day(index) is { } day ? $"{day.Max}°" : ""),
				Size = UiSize.FromBasis(0.075, 0.7),
				Weight = UiComponentTextWeights.Bold,
				MainSize = 0.16
			}
		]
	};

	private UiLayer RadarDialog() => new()
	{
		Key = "radar",
		Fill = true,
		Children =
		[
			new UiButton
			{
				Key = "frame",
				Fill = true,
				Background = "#000000",
				Corner = "tile",
				Source = UiValue.From(CurrentRadarFrame),
				Fit = UiComponentImageFits.Cover
			},
			new UiStack
			{
				Key = "zoom",
				Fill = true,
				Justify = UiComponentJustify.End,
				Align = "start",
				Padding = UiSize.FromBasis(0.03, 0.04),
				Children =
				[
					new UiStack
					{
						Key = "zoom-row",
						Direction = UiComponentDirections.Horizontal,
						Justify = UiComponentJustify.Start,
						Align = "center",
						Gap = UiSize.FromBasis(0.012),
						Children =
						[
							RadarZoomButton("lightning", LightningLabel, ToggleLightning, 0.26),
							RadarZoomButton("wider", () => "Zoom out", () => ChangeZoom(-1), 0.24),
							RadarStatus("level", RadarZoomLabel, 0.18),
							RadarZoomButton("closer", () => "Zoom in", () => ChangeZoom(1), 0.24)
						]
					}
				]
			}
		]
	};

	private UiButton RadarZoomButton(string key, Func<string> label, Action press, double width) => new()
	{
		Key = key,
		Fill = false,
		MainSize = width,
		Justify = UiComponentJustify.Center,
		Align = "center",
		Background = "#102033",
		Corner = "tile",
		Padding = UiSize.FromBasis(0.02, 0.16),
		Events = [UiEventHandler.On(UiComponentEvents.Press, press)],
		Children =
		[
			new UiTextRun
			{
				Key = $"{key}-label",
				Text = UiText.From(label),
				Size = UiSize.FromBasis(0.032, 0.42),
				Weight = UiComponentTextWeights.Bold,
				Align = "center"
			}
		]
	};

	private UiButton RadarStatus(string key, Func<string> label, double width) => new()
	{
		Key = key,
		Fill = false,
		MainSize = width,
		Justify = UiComponentJustify.Center,
		Align = "center",
		Background = "#00000000",
		Corner = "tile",
		Padding = UiSize.FromBasis(0.02, 0.16),
		Children =
		[
			new UiTextRun
			{
				Key = $"{key}-label",
				Text = UiText.From(label),
				Size = UiSize.FromBasis(0.032, 0.42),
				Weight = UiComponentTextWeights.Bold,
				Align = "center",
				Color = "#000000"
			}
		]
	};

	private string LightningLabel() => _showLightning.Value ? "Lightning on" : "Lightning off";

	private void ToggleLightning() => _showLightning.Value = !_showLightning.Value;

	private string RadarZoomLabel() => _radarZoom.Value switch
	{
		0 => "Wide",
		2 => "Close",
		_ => "Local"
	};

	private ForecastDay? Day(int index)
		=> Current is { } reading && index < reading.Days.Count ? reading.Days[index] : null;

	private string DayLabel(int index)
		=> Day(index) is { } day ? day.Date.ToString("ddd")[..2] : "";

	private static double Position(int? temperature)
		=> temperature is int value ? Math.Clamp((value - ScaleLow) / (ScaleHigh - ScaleLow), 0.02, 0.98) : 0;

	private void OpenRadar()
	{
		if (_pressOrigin is not { } origin)
		{
			return;
		}

		_ = origin.ShowModalAsync(new ModalDefinition { ViewId = RadarViewId, Title = "Radar" }, CancellationToken.None);
	}

	internal void RememberPress(IUiEventOrigin origin) => _pressOrigin = origin;

	private UiResource CurrentRadarFrame()
	{
		_ = _radarRevision.Value;
		var loop = _radarLoops[Math.Clamp(_radarZoom.Value, 0, 2)];
		var frames = _showLightning.Value ? loop.WithLightning : loop.RadarOnly;
		frames ??= _radarLoops[1].WithLightning;
		if (frames is not { Length: > 0 })
		{
			return _radar!;
		}

		return frames[_radarFrame.Value % frames.Length];
	}

	private void ChangeZoom(int direction)
	{
		var next = Math.Clamp(_radarZoom.Value + direction, 0, 2);
		_radarZoom.Value = next;
		_radarFrame.Value = 0;
		if (!HasFrames(next) && Current is { } reading)
		{
			_ = LoadZoomAsync(next, reading.Latitude, reading.Longitude);
		}
	}

	private bool HasFrames(int zoom)
	{
		var loop = _radarLoops[Math.Clamp(zoom, 0, 2)];
		var frames = _showLightning.Value ? loop.WithLightning : loop.RadarOnly;
		return frames is { Length: > 0 };
	}

	private async Task LoadZoomAsync(int zoom, double latitude, double longitude)
	{
		if (_context is null || (_zoomLoading & (1 << zoom)) != 0)
		{
			return;
		}

		_zoomLoading |= 1 << zoom;
		try
		{
			var frames = await _client.RadarFramesAsync(latitude, longitude, zoom + 7, _stop.Token);
			_radarLoops[zoom] = await RegisterFramesAsync(frames, zoom, _stop.Token);
			_radarRevision.Value++;
		}
		catch (Exception exception)
		{
			_logger.Warning(exception, "Could not load radar zoom {Zoom}.", zoom);
		}
		finally
		{
			_zoomLoading &= ~(1 << zoom);
		}
	}

	private async Task<RadarLoop> RegisterFramesAsync(RadarFrameSet frames, int zoom, CancellationToken cancellationToken)
	{
		var revision = _radarRevision.Value + 1;
		return new RadarLoop
		{
			WithLightning = await RegisterSetAsync(frames.WithLightning, zoom, revision, lightning: true, cancellationToken),
			RadarOnly = await RegisterSetAsync(frames.RadarOnly, zoom, revision, lightning: false, cancellationToken)
		};
	}

	private async Task<UiResource[]> RegisterSetAsync(
		IReadOnlyList<byte[]> frames,
		int zoom,
		int revision,
		bool lightning,
		CancellationToken cancellationToken)
	{
		var resources = new UiResource[frames.Count];
		var kind = lightning ? "lightning" : "radar";
		for (var index = 0; index < frames.Count; index++)
		{
			resources[index] = await _context!.UiResources.RegisterAsync(
				$"radar-{revision}-{zoom}-{kind}-{index}",
				frames[index],
				"image/png",
				cancellationToken);
		}

		return resources;
	}

	private async Task PlayRadarAsync(CancellationToken cancellationToken)
	{
		using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(700));
		while (await WaitAsync(timer, cancellationToken))
		{
			var loop = _radarLoops[Math.Clamp(_radarZoom.Value, 0, 2)];
			var frames = _showLightning.Value ? loop.WithLightning : loop.RadarOnly;
			if (frames is { Length: > 1 })
			{
				_radarFrame.Value = (_radarFrame.Value + 1) % frames.Length;
			}
		}
	}

	private async Task RefreshLoopAsync(CancellationToken cancellationToken)
	{
		using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
		var weatherDue = DateTimeOffset.UtcNow.AddMinutes(1);
		while (await WaitAsync(timer, cancellationToken))
		{
			var now = DateTimeOffset.UtcNow;
			var includeWeather = now >= weatherDue;
			string? stamp = null;
			try
			{
				stamp = await _client.NewestRadarTimestampAsync(cancellationToken);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				return;
			}
			catch (Exception exception)
			{
				_logger.Warning(exception, "Could not check for a new Weatherzone radar image.");
			}

			var includeRadar = stamp is not null && stamp != _radarStamp;
			if (!includeWeather && !includeRadar)
			{
				continue;
			}

			await RefreshAsync(cancellationToken, includeRadar);
			if (includeRadar)
			{
				_radarStamp = stamp;
			}

			if (includeWeather)
			{
				weatherDue = DateTimeOffset.UtcNow.AddMinutes(1);
			}
		}
	}

	private async Task RefreshAsync(CancellationToken cancellationToken, bool includeRadar = false)
	{
		try
		{
			var reading = await _client.GetAsync(Postcode, Place, cancellationToken);
			if (Place is not null)
			{
				reading = reading with { LocationName = Place.Label };
			}

			var placeChanged = !string.Equals(LocationName, reading.LocationName, StringComparison.Ordinal);
			_reading.Value = reading;
			LocationName = reading.LocationName;
			_placeName.Value = reading.LocationName;
			if (_context is not null)
			{
				await _context.WeatherProvider.NotifySnapshotsChangedAsync(cancellationToken);
				if (placeChanged)
				{
					_catalogNotifier.CatalogChanged(CapabilityKinds.Weather, reason: "location changed");
				}
			}

			_logger.Information("Weatherzone {Location} {Temperature}° via postcode {Postcode}, radar {Radar}.",
				reading.LocationName, Math.Round(reading.Temperature), reading.Postcode, reading.RadarName);

			if (includeRadar && _context is not null)
			{
				var zoom = Math.Clamp(_radarZoom.Value, 0, 2);
				var bytes = await _client.RadarFramesAsync(reading.Latitude, reading.Longitude, zoom + 7, cancellationToken);
				var frames = await RegisterFramesAsync(bytes, zoom, cancellationToken);
				_radarLoops[zoom] = frames;
				if (zoom != 0)
				{
					_radarLoops[0] = new RadarLoop();
				}

				if (zoom != 1)
				{
					_radarLoops[1] = new RadarLoop();
				}

				if (zoom != 2)
				{
					_radarLoops[2] = new RadarLoop();
				}

				var visible = (_showLightning.Value ? frames.WithLightning : frames.RadarOnly) ?? [];
				_radar = visible.Length > 0 ? visible[0] : _radar;
				_radarRevision.Value++;
				_radarStamp = await _client.NewestRadarTimestampAsync(cancellationToken);
				foreach (var other in new[] { 0, 1, 2 })
				{
					if (other != zoom && !HasFrames(other))
					{
						_ = LoadZoomAsync(other, reading.Latitude, reading.Longitude);
					}
				}
			}
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
		}
		catch (Exception exception)
		{
			_logger.Warning(exception, "Weatherzone refresh failed for postcode {Postcode}.", Postcode);
		}
	}

	private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken cancellationToken)
	{
		try
		{
			return await timer.WaitForNextTickAsync(cancellationToken);
		}
		catch (OperationCanceledException)
		{
			return false;
		}
	}

	private sealed class RadarLoop
	{
		public UiResource[]? WithLightning { get; init; }

		public UiResource[]? RadarOnly { get; init; }
	}
}
