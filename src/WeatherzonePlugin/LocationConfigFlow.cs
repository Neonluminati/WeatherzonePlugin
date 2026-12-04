using MacroDeck.Localization;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.ConfigFlow;

namespace WeatherzonePlugin;

internal sealed class LocationConfigFlow : IConfigFlow
{
	internal const string PostcodeField = "postcode";
	internal const string LocationField = "location";
	internal const string PlaceField = "place";

	private const string QueryStep = "query";
	private const string PlaceStep = "place";

	private readonly WeatherClient _client = new();

	public Task<ConfigFlowResult> StartAsync(IConfigFlowContext context, CancellationToken cancellationToken)
		=> Task.FromResult(ConfigFlowResult.Step(QueryForm()));

	public async Task<ConfigFlowResult> SubmitAsync(
		string stepId,
		IReadOnlyDictionary<string, object?> input,
		IConfigFlowContext context,
		CancellationToken cancellationToken)
	{
		if (string.Equals(stepId, QueryStep, StringComparison.Ordinal))
		{
			var postcode = (input.GetValueOrDefault(PostcodeField) as string)?.Trim() ?? "";
			var location = (input.GetValueOrDefault(LocationField) as string)?.Trim() ?? "";
			var hasPostcode = postcode.Length > 0;
			var hasLocation = location.Length > 0;

			if (!hasPostcode && !hasLocation)
			{
				return ConfigFlowResult.Error(QueryForm(), "Enter a postcode, a place name, or both.");
			}

			if (hasPostcode && !IsPostcode(postcode))
			{
				return ConfigFlowResult.Error(
					QueryForm(),
					"Enter a 4-digit Australian postcode.",
					new Dictionary<string, LocalizedText> { [PostcodeField] = "Enter a 4-digit Australian postcode." });
			}

			IReadOnlyList<PlaceOption> places;
			try
			{
				places = await _client.FindAsync(postcode, location, cancellationToken);
			}
			catch (Exception)
			{
				return ConfigFlowResult.Error(QueryForm(), "Could not look up that location. Try it again.");
			}

			if (places.Count == 0)
			{
				return ConfigFlowResult.Error(QueryForm(), "No matching Australian locations.");
			}

			if (places.Count == 1)
			{
				return Done(places[0]);
			}

			var hint = hasPostcode && hasLocation
				? $"Places matching {location} in {postcode}."
				: hasPostcode
					? $"Locations in {postcode}."
					: $"Places matching {location}.";
			return ConfigFlowResult.Step(PlaceForm(hint, places));
		}

		if (!string.Equals(stepId, PlaceStep, StringComparison.Ordinal))
		{
			return ConfigFlowResult.Error(QueryForm(), "Unknown step.");
		}

		if (PlaceOption.Parse(input.GetValueOrDefault(PlaceField) as string) is not { } place)
		{
			return ConfigFlowResult.Error(QueryForm(), "Choose a location from the list.");
		}

		return Done(place);
	}

	private static ConfigFlowResult Done(PlaceOption place)
	{
		var values = new Dictionary<string, ConfigFlowValue>
		{
			[PlaceField] = ConfigFlowValue.Plain(place.Value),
			[LocationField] = ConfigFlowValue.Plain(place.Name)
		};
		if (IsPostcode(place.Postcode))
		{
			values[PostcodeField] = ConfigFlowValue.Plain(place.Postcode);
		}

		return ConfigFlowResult.Complete($"Weatherzone ({place.Label})", values);
	}

	internal static bool IsPostcode(string? value)
		=> value is not null && value.Trim().Length == 4 && value.Trim().All(char.IsDigit);

	private static ConfigFlowStep QueryForm() => new()
	{
		StepId = QueryStep,
		Title = "Weatherzone location",
		Description = "Enter a postcode, a place name, or both. Both picks the suburb inside that postcode.",
		Fields =
		[
			ActionParameter.Text(PostcodeField, label: "Postcode", required: false),
			ActionParameter.Text(LocationField, label: "Location", required: false)
		]
	};

	private static ConfigFlowStep PlaceForm(string description, IReadOnlyList<PlaceOption> places) => new()
	{
		StepId = PlaceStep,
		Title = "Choose the place",
		Description = description,
		Fields =
		[
			ActionParameter.Choice(
				PlaceField,
				options: places.Select(place => new ActionParameterOption { Value = place.Value, Label = place.Label }).ToList(),
				label: "Location",
				required: true).AsSearchable()
		]
	};
}
