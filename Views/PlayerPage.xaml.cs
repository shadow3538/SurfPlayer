using SurfPlayer.Controls;
using SurfPlayer.Services;
using SurfPlayer.ViewModels;

namespace SurfPlayer.Views;

public partial class PlayerPage : ContentPage
{
	private readonly PlayerViewModel _vm;
	private double _scale = 1;
	private bool _panLeft;
	private Window? _window;
	private readonly BandBarsDrawable _bands = new();
	private int _bandDrag = -1;
	private bool _syncingSpeed;

	public PlayerPage(PlayerViewModel vm)
	{
		InitializeComponent();
		Shell.SetPresentationMode(this, PresentationMode.NotAnimated);
		BackgroundColor = Colors.Black;
		BindingContext = _vm = vm;
		_vm.Exiting += () => { if (Content is not null) Content.IsVisible = false; };
		SizeChanged += (_, _) => _vm.SetScreen(Width, Height);

		BandsView.Drawable = _bands;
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
		_vm.SurfaceNudge += OnSurfaceNudge;
		_vm.EqVisualChanged += OnEqVisualChanged;
		SyncSeekBar();
		SyncSpeed();
		_window = Window;
		if (_window is not null)
		{
			_window.Stopped += OnWindowStopped;
			_window.Resumed += OnWindowResumed;
		}
		await _vm.StartAsync();
	}

	protected override void OnDisappearing()
	{
		base.OnDisappearing();
		PlayerPlatform.PipModeChanged -= OnPipChanged;
		_vm.PropertyChanged -= OnVmChanged;
		_vm.SurfaceNudge -= OnSurfaceNudge;
		_vm.EqVisualChanged -= OnEqVisualChanged;
		if (_window is not null)
		{
			_window.Stopped -= OnWindowStopped;
			_window.Resumed -= OnWindowResumed;
		}
		_vm.Shutdown();
	}

	private void OnVmChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
	{
		if (e.PropertyName is nameof(PlayerViewModel.Progress) or nameof(PlayerViewModel.Title))
			SyncSeekBar();
		else if (e.PropertyName == nameof(PlayerViewModel.Speed))
			SyncSpeed();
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

	private void OnWindowResumed(object? sender, EventArgs e) => _vm.OnAppResumed();

	private async void OnSurfaceNudge()
	{
		Surface.Margin = new Thickness(0, 0, 0, 1);
		await Task.Delay(90);
		Surface.Margin = new Thickness(0);
	}

	private void SyncSpeed()
	{
		_syncingSpeed = true;
		SpeedSlider.Value = _vm.Speed;
		_syncingSpeed = false;
	}

	private void OnSpeedChanged(object? sender, ValueChangedEventArgs e)
	{
		if (!_syncingSpeed) _vm.SetSpeedValue(e.NewValue);
	}

	private void OnEqVisualChanged()
	{
		_bands.Gains = _vm.EqBars;
		_bands.Dimmed = !_vm.EqEnabled;
		BandsView.Invalidate();
	}

	private void DragBands(TouchEventArgs e, bool start)
	{
		if (e.Touches.Length == 0 || (!start && _bandDrag < 0)) return;
		var bounds = new RectF(0, 0, (float)BandsView.Width, (float)BandsView.Height);
		var (bar, db) = _bands.HitTest(e.Touches[0], bounds, start ? -1 : _bandDrag);
		_bandDrag = _bands.Active = bar;
		_vm.SetEqBar(bar, db);
	}

	private void EndBands()
	{
		_bandDrag = _bands.Active = -1;
		BandsView.Invalidate();
	}

	private void OnBandsStart(object? sender, TouchEventArgs e) => DragBands(e, true);
	private void OnBandsDrag(object? sender, TouchEventArgs e) => DragBands(e, false);
	private void OnBandsEnd(object? sender, TouchEventArgs e) => EndBands();
	private void OnBandsCancel(object? sender, EventArgs e) => EndBands();

	private void OnLockedTap(object? sender, TappedEventArgs e) => _vm.PingLockIcon();

	private void OnSeekStarted(object? sender, EventArgs e) => _vm.BeginSeek();
	private void OnSeekChanged(object? sender, ValueChangedEventArgs e) => _vm.PreviewSeek(e.NewValue);
	private void OnSeekCompleted(object? sender, EventArgs e) => _vm.CommitSeek(SeekSlider.Value);
}
