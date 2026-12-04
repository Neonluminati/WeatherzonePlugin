using MacroDeck.Sdk.Ui;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.Events;
using MacroDeck.Ui.Model.Nodes;
using MacroDeck.Ui.Model.Patches;
using MacroDeck.Ui.Runtime;

namespace WeatherzonePlugin;

internal sealed class ForecastSession : IUiSession
{
	private readonly UiView _view;
	private readonly Action<IUiEventOrigin> _remember;

	public ForecastSession(UiView view, Action<IUiEventOrigin> remember)
	{
		_view = view;
		_remember = remember;
		_view.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
	}

	public event EventHandler? Changed;

#pragma warning disable CS0067
	public event EventHandler<UiSessionFaultedEventArgs>? Faulted;
#pragma warning restore CS0067

	public UiTree BuildTree() => _view.Tree;

	public IReadOnlyList<UiPatch> DrainPatches() => _view.DrainPatches();

	public void Dispatch(UiEvent uiEvent) => _view.Dispatch(uiEvent);

	public void Dispatch(UiEvent uiEvent, IUiEventOrigin origin)
	{
		_remember(origin);
		_view.Dispatch(uiEvent);
	}

	public void Dispose()
	{
		_view.Dispose();
	}

	public ValueTask DisposeAsync()
	{
		Dispose();
		return ValueTask.CompletedTask;
	}
}
