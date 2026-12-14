using SurfPlayer.Services;
using SurfPlayer.ViewModels;

namespace SurfPlayer.Views;

public partial class PlayerPage : ContentPage
{
	private readonly PlayerViewModel _vm;
	private double _scale = 1;
	private bool _panLeft;
	private Window? _window;

	public PlayerPage(PlayerViewModel vm)
	{
		InitializeComponent();
		Shell.SetPresentationMode(this, PresentationMode.NotAnimated);
		BackgroundColor = Colors.Black;
		BindingContext = _vm = vm;
		_vm.Exiting += () => { if (Content is not null) Content.IsVisible = false; };
		SizeChanged += (_, _) => _vm.SetScreen(Width, Height);

		Gestures.SingleTap += () => _vm.ToggleControls();
		Gestures.DoubleTap += x =>
		{
			if (x < 0.33) _vm.SeekBy(-_vm.DoubleTapSeconds);
			else if (x > 0.66) _vm.SeekBy(_vm.DoubleTapSeconds);
			else _vm.TogglePlayPauseCommand.Execute(null);
		};
		Gestures.LongPressStart += () => _vm.BeginBoost();
		Gestures.LongPressEnd += () => _vm.EndBoost();
		Gestures.PanStarted += left => { _panLeft = left; _vm.BeginGesture(); };
		Gestures.PanDelta += (x, y) => _vm.UpdateGesture(_panLeft, x, y, Width, Height);
		Gestures.PanEnded += () => _vm.EndGesture();
		Gestures.Pinch += factor =>
		{
			_scale = Math.Clamp(_scale * factor, 1, 4);
			Surface.Scale = _scale;
		};
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		PlayerPlatform.PipModeChanged += OnPipChanged;
		_vm.PropertyChanged += OnVmChanged;
		SyncSeekBar();
		_window = Window;
		if (_window is not null) _window.Stopped += OnWindowStopped;
		await _vm.StartAsync();
	}

	protected override void OnDisappearing()
	{
		base.OnDisappearing();
		PlayerPlatform.PipModeChanged -= OnPipChanged;
		_vm.PropertyChanged -= OnVmChanged;
		if (_window is not null) _window.Stopped -= OnWindowStopped;
		_vm.Shutdown();
	}

	private void OnVmChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
	{
		if (e.PropertyName is nameof(PlayerViewModel.Progress) or nameof(PlayerViewModel.Title))
			SyncSeekBar();
	}

	private void SyncSeekBar()
	{
		if (!_vm.IsSeeking) SeekSlider.Value = _vm.Progress;
	}

	protected override bool OnBackButtonPressed()
	{
		if (_vm.HandleBack()) return true;
		_ = _vm.ExitAsync();
		return true;
	}

	private void OnPipChanged(bool inPip) =>
		MainThread.BeginInvokeOnMainThread(() => _vm.IsInPip = inPip);

	private void OnWindowStopped(object? sender, EventArgs e) => _vm.OnAppStopped();

	private void OnLockedTap(object? sender, TappedEventArgs e) => _vm.PingLockIcon();

	private void OnSeekStarted(object? sender, EventArgs e) => _vm.BeginSeek();
	private void OnSeekChanged(object? sender, ValueChangedEventArgs e) => _vm.PreviewSeek(e.NewValue);
	private void OnSeekCompleted(object? sender, EventArgs e) => _vm.CommitSeek(SeekSlider.Value);
}
