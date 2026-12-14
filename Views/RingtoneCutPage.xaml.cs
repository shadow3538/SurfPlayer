using Android.Content;
using Android.Provider;
using SurfPlayer.Models;
using SurfPlayer.Services;
using SurfPlayer.ViewModels;

namespace SurfPlayer.Views;

public partial class RingtoneCutPage : ContentPage
{
	private const double MinSeconds = 3;

	private readonly ConverterEngine _engine;
	private readonly AudioEngine _audio;
	private readonly MediaItem? _item = RingtoneHelper.CutTarget;
	private Android.Media.MediaPlayer? _preview;
	private IDispatcherTimer? _timer;
	private double _start, _end, _total;
	private bool _updating;

	public RingtoneCutPage(ConverterEngine engine, AudioEngine audio)
	{
		InitializeComponent();
		_engine = engine;
		_audio = audio;
		SongLabel.Text = _item?.Title ?? "No song selected";
		_total = Math.Max(MinSeconds, (_item?.DurationMs ?? 0) / 1000.0);
		_end = Math.Min(30, _total);
		StartSlider.Maximum = _total;
		EndSlider.Maximum = _total;
		Sync();
	}

	private void Sync()
	{
		_updating = true;
		StartSlider.Value = _start;
		EndSlider.Value = _end;
		_updating = false;
		StartLabel.Text = "Start: " + PlayerViewModel.FormatTime((long)(_start * 1000));
		EndLabel.Text = "End: " + PlayerViewModel.FormatTime((long)(_end * 1000));
		LengthInfo.Text = $"Ringtone length: {_end - _start:0} seconds";
	}

	private void SetStart(double value)
	{
		StopPreview();
		_start = Math.Clamp(value, 0, _total - MinSeconds);
		if (_end < _start + MinSeconds) _end = _start + MinSeconds;
		Sync();
	}

	private void SetEnd(double value)
	{
		StopPreview();
		_end = Math.Clamp(value, MinSeconds, _total);
		if (_start > _end - MinSeconds) _start = _end - MinSeconds;
		Sync();
	}

	private void OnStartChanged(object? sender, ValueChangedEventArgs e) { if (!_updating) SetStart(e.NewValue); }
	private void OnEndChanged(object? sender, ValueChangedEventArgs e) { if (!_updating) SetEnd(e.NewValue); }
	private void OnStartBack(object? sender, EventArgs e) => SetStart(_start - 1);
	private void OnStartForward(object? sender, EventArgs e) => SetStart(_start + 1);
	private void OnEndBack(object? sender, EventArgs e) => SetEnd(_end - 1);
	private void OnEndForward(object? sender, EventArgs e) => SetEnd(_end + 1);

	private void OnPreview(object? sender, EventArgs e)
	{
		if (_preview is not null) { StopPreview(); return; }
		if (_item is null) return;
		try
		{
			_audio.Pause();
			var uri = ContentUris.WithAppendedId(MediaStore.Audio.Media.ExternalContentUri!, _item.MediaStoreId);
			_preview = new Android.Media.MediaPlayer();
			_preview.SetDataSource(Android.App.Application.Context, uri);
			_preview.Prepare();
			_preview.SeekTo((int)(_start * 1000));
			_preview.Start();
			PreviewButton.Text = "Stop";

			_timer = Dispatcher.CreateTimer();
			_timer.Interval = TimeSpan.FromMilliseconds(200);
			_timer.Tick += (_, _) =>
			{
				if (_preview is null || !_preview.IsPlaying || _preview.CurrentPosition >= _end * 1000) StopPreview();
			};
			_timer.Start();
		}
		catch (Exception ex)
		{
			StopPreview();
			Toaster.Show("Could not play: " + ex.Message);
		}
	}

	private void StopPreview()
	{
		_timer?.Stop();
		_timer = null;
		try { _preview?.Release(); } catch { }
		_preview = null;
		PreviewButton.Text = "Play selection";
	}

	private async void OnSave(object? sender, EventArgs e)
	{
		if (_item is null) return;
		if (_engine.IsRunning)
		{
			Toaster.Show("A conversion is running. Try again when it finishes.");
			return;
		}
		StopPreview();
		SaveButton.IsEnabled = false;
		_engine.BeginBatch(1);
		try
		{
			var uri = await _engine.CutRingtoneAsync(_item, _start, _end - _start);
			RingtoneHelper.Apply(uri);
		}
		catch (Exception ex)
		{
			Toaster.Show("Could not make the ringtone: " + ex.Message);
		}
		finally
		{
			_engine.EndBatch();
			SaveButton.IsEnabled = true;
		}
	}

	protected override void OnDisappearing()
	{
		StopPreview();
		base.OnDisappearing();
	}

	private async void OnBack(object? sender, EventArgs e)
	{
		try { await Shell.Current.GoToAsync(".."); } catch { }
	}
}
