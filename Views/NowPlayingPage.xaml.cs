using System.Diagnostics;
using SurfPlayer.Controls;
using SurfPlayer.Models;
using SurfPlayer.Services;

namespace SurfPlayer.Views;

public partial class NowPlayingPage : ContentPage
{
	private readonly AudioEngine _engine;
	private readonly PlayerStyles _styles;
	private readonly List<ChipVm> _styleChips;
	private readonly PlayerStyleDrawable _drawable = new();
	private readonly Stopwatch _clock = new();
	private IDispatcherTimer? _timer;
	private Window? _window;
	private bool _inBackground;

	public NowPlayingPage(AudioEngine engine, PlayerStyles styles)
	{
		InitializeComponent();
		BindingContext = _engine = engine;
		_styles = styles;

		_styleChips = PlayerStyles.All.Select(s => new ChipVm(s.Name, s.Id, SelectStyle)).ToList();
		BindableLayout.SetItemsSource(StyleFlex, _styleChips);
		PlayerVisual.Drawable = _drawable;
		ApplyStyle();
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		_engine.PropertyChanged -= OnEngineChanged;
		_engine.PropertyChanged += OnEngineChanged;

		_window = Window;
		if (_window is not null)
		{
			_window.Stopped += OnWindowStopped;
			_window.Resumed += OnWindowResumed;
		}
		_inBackground = false;

		ApplyStyle();
		SyncProgress();
		UpdateAnimation();
	}

	protected override void OnDisappearing()
	{
		base.OnDisappearing();
		_engine.PropertyChanged -= OnEngineChanged;
		if (_window is not null)
		{
			_window.Stopped -= OnWindowStopped;
			_window.Resumed -= OnWindowResumed;
		}
		_timer?.Stop();
	}

	private void OnWindowStopped(object? sender, EventArgs e) { _inBackground = true; _timer?.Stop(); }
	private void OnWindowResumed(object? sender, EventArgs e) { _inBackground = false; SyncProgress(); UpdateAnimation(); }

	private async void OnEngineChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
	{
		if (LyricsPanel.IsVisible)
		{
			if (e.PropertyName == nameof(AudioEngine.Title)) _ = LoadLyricsAsync();
			else if (e.PropertyName == nameof(AudioEngine.PositionText)) HighlightLyric();
		}

		switch (e.PropertyName)
		{
			case nameof(AudioEngine.HasMedia) when !_engine.HasMedia:
				try { await Shell.Current.GoToAsync(".."); } catch { }
				break;
			case nameof(AudioEngine.Progress):
			case nameof(AudioEngine.Title):
				SyncProgress();
				break;
			case nameof(AudioEngine.IsPlaying):
				UpdateAnimation();
				break;
		}
	}

	private void SyncProgress()
	{
		if (_engine.IsSeeking) return;
		SeekSlider.Value = _engine.Progress;
		_drawable.Progress = (float)_engine.Progress;
		if (_timer?.IsRunning != true) PlayerVisual.Invalidate();
	}

	private void UpdateAnimation()
	{
		_drawable.Playing = _engine.IsPlaying;
		if (_engine.IsPlaying && !_inBackground)
		{
			if (_timer is null)
			{
				_timer = Dispatcher.CreateTimer();
				_timer.Interval = TimeSpan.FromMilliseconds(33);
				_timer.Tick += (_, _) =>
				{
					_drawable.Time += (float)Math.Min(0.1, _clock.Elapsed.TotalSeconds);
					_clock.Restart();
					PlayerVisual.Invalidate();
				};
			}
			_clock.Restart();
			_timer.Start();
		}
		else
		{
			_timer?.Stop();
			PlayerVisual.Invalidate();
		}
	}

	private void SelectStyle(int id)
	{
		_styles.CurrentId = id;
		ApplyStyle();
	}

	private void ApplyStyle()
	{
		var style = _styles.Current;
		foreach (var c in _styleChips) c.IsSelected = c.Value == style.Id;
		_drawable.Style = style.Id;

		Root.Background = new LinearGradientBrush(
			new GradientStopCollection
			{
				new GradientStop(Color.FromArgb(style.Top), 0f),
				new GradientStop(Color.FromArgb(style.Bottom), 1f)
			},
			new Point(0, 0), new Point(0, 1));

		var accent = Color.FromArgb(style.Accent);
		SeekSlider.MinimumTrackColor = accent;
		SeekSlider.ThumbColor = accent;
		PlayerVisual.Invalidate();
	}

	private void OnThemeOpen(object? sender, EventArgs e)
	{
		ThemeBackdrop.IsVisible = true;
		ThemeSheet.IsVisible = true;
		ThemeSheet.TranslationY = 0;
		ThemeSheet.Opacity = 1;
	}

	private void OnThemeClose(object? sender, EventArgs e)
	{
		ThemeBackdrop.IsVisible = false;
		ThemeSheet.IsVisible = false;
	}

	private List<LyricLine> _lyrics = new();
	private int _lyricIndex = -1;

	private void OnLyricsOpen(object? sender, EventArgs e)
	{
		LyricsPanel.IsVisible = true;
		_ = LoadLyricsAsync();
	}

	private void OnLyricsClose(object? sender, EventArgs e) => LyricsPanel.IsVisible = false;

	private async Task LoadLyricsAsync()
	{
		var item = _engine.CurrentItem;
		_lyrics = new List<LyricLine>();
		_lyricIndex = -1;
		LyricsList.ItemsSource = _lyrics;
		NoLyricsLabel.IsVisible = false;
		if (item is null) return;

		var lines = await LyricsService.LoadAsync(item);
		if (!ReferenceEquals(item, _engine.CurrentItem)) return;
		_lyrics = lines;
		LyricsList.ItemsSource = _lyrics;
		NoLyricsLabel.IsVisible = _lyrics.Count == 0;
		HighlightLyric();
	}

	private void HighlightLyric()
	{
		var index = -1;
		for (var i = 0; i < _lyrics.Count && _lyrics[i].TimeMs >= 0 && _lyrics[i].TimeMs <= _engine.PositionMs; i++)
			index = i;
		if (index == _lyricIndex) return;

		if (_lyricIndex >= 0 && _lyricIndex < _lyrics.Count) _lyrics[_lyricIndex].IsCurrent = false;
		_lyricIndex = index;
		if (index < 0) return;
		_lyrics[index].IsCurrent = true;
		LyricsList.ScrollTo(index, position: ScrollToPosition.Center, animate: true);
	}

	private void OnLyricTapped(object? sender, TappedEventArgs e)
	{
		if (sender is BindableObject { BindingContext: LyricLine { TimeMs: >= 0 } line })
			_engine.SeekMs(line.TimeMs);
	}

	private async void OnAddLyrics(object? sender, EventArgs e)
	{
		var item = _engine.CurrentItem;
		if (item is null) return;
		try
		{
			var picked = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Choose an .lrc file" });
			if (picked is null) return;
			if (!await LyricsService.ImportAsync(item, picked))
				Toaster.Show("Lyrics can only be added to songs on this phone");
			await LoadLyricsAsync();
		}
		catch (Exception ex)
		{
			Toaster.Show("Could not add lyrics: " + ex.Message);
		}
	}

	private async void OnRingtone(object? sender, EventArgs e)
	{
		if (_engine.CurrentItem is { } item) await RingtoneHelper.SetAsync(item);
	}

	private async void OnCarMode(object? sender, EventArgs e)
	{
		try { await Shell.Current.GoToAsync("carmode"); } catch { }
	}

	private async void OnEqualizer(object? sender, EventArgs e)
	{
		try { await Shell.Current.GoToAsync("equalizer"); } catch { }
	}

	protected override bool OnBackButtonPressed()
	{
		if (LyricsPanel.IsVisible) { LyricsPanel.IsVisible = false; return true; }
		if (ThemeSheet.IsVisible) { OnThemeClose(null, EventArgs.Empty); return true; }
		if (QueueSheet.IsVisible) { OnQueueClose(null, EventArgs.Empty); return true; }
		return base.OnBackButtonPressed();
	}

	private async void OnBack(object? sender, EventArgs e)
	{
		try { await Shell.Current.GoToAsync(".."); } catch { }
	}

	private void OnQueue(object? sender, EventArgs e)
	{
		QueueList.ItemsSource = _engine.BuildQueueRows();
		QueueBackdrop.IsVisible = true;
		QueueSheet.IsVisible = true;
		QueueSheet.TranslationY = 0;
		QueueSheet.Opacity = 1;
	}

	private void OnQueueClose(object? sender, EventArgs e)
	{
		QueueBackdrop.IsVisible = false;
		QueueSheet.IsVisible = false;
	}

	private void OnQueueRowTapped(object? sender, TappedEventArgs e) => OnQueueClose(null, EventArgs.Empty);
	private void OnCloseTapped(object? sender, TappedEventArgs e) => _engine.StopAndClear();

	private void OnSeekStarted(object? sender, EventArgs e) => _engine.BeginSeek();
	private void OnSeekChanged(object? sender, ValueChangedEventArgs e) => _engine.PreviewSeek(e.NewValue);
	private void OnSeekCompleted(object? sender, EventArgs e) => _engine.CommitSeek(SeekSlider.Value);
}
