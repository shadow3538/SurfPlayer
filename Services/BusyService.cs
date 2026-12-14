using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SurfPlayer.Services;

public partial class BusyService : ObservableObject
{
	private CancellationTokenSource? _cts;

	[ObservableProperty] private bool _isBusy;
	[ObservableProperty] private string _text = "";
	[ObservableProperty] private double _progress;

	public CancellationToken Token => _cts?.Token ?? CancellationToken.None;

	public void Begin(string text)
	{
		_cts = new CancellationTokenSource();
		Text = text;
		Progress = 0;
		IsBusy = true;
	}

	public void Update(string text, double progress)
	{
		Text = text;
		Progress = Math.Clamp(progress, 0, 1);
	}

	public void End()
	{
		IsBusy = false;
		_cts?.Dispose();
		_cts = null;
	}

	[RelayCommand]
	private void Cancel() => _cts?.Cancel();
}
