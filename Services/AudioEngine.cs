using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LibVLCSharp.Shared;
using SurfPlayer.Models;
using SurfPlayer.ViewModels;

namespace SurfPlayer.Services;

public enum AudioRepeat { Off = 0, One = 1, All = 2 }

public partial class AudioEngine : ObservableObject
{
	public static AudioEngine? Instance { get; private set; }

	private static readonly float[] Speeds = { 0.75f, 1f, 1.25f, 1.5f, 2f };
	private static readonly int[] SleepSteps = { 0, 15, 30, 45, 60 };

	private readonly ThumbnailService _thumbs;
	private readonly EqualizerStore _eqStore;
	private Equalizer? _eq;
	private LibVLC? _libVlc;
	private MediaPlayer? _mp;
	private Media? _media;

	private readonly List<MediaItem> _queue = new();
	private List<int> _order = new();
	private int _cursor = -1;
	private bool _ended;
	private bool _resumeOnFocus;
	private int _sleepIndex;
	private CancellationTokenSource? _sleepCts;
	private readonly Random _rng = new();

	private Android.Media.AudioFocusRequestClass? _focusRequest;
	private FocusListener? _focusListener;
	private NoisyReceiver? _noisy;

	public event Action? StateChanged;

	public AudioEngine(ThumbnailService thumbs, EqualizerStore eqStore)
	{
		_thumbs = thumbs;
		_eqStore = eqStore;
		Instance = this;
		_eqStore.Changed += () => MainThread.BeginInvokeOnMainThread(ApplyEqualizer);
		StateChanged += () => PlayerWidget.Refresh(this);
	}

	public void ApplyEqualizer()
	{
		if (_mp is null) return;
		try
		{
			var eq = new Equalizer();
			var st = _eqStore.State;
			if (st.Enabled)
			{
				eq.SetPreamp((float)st.Preamp);
				for (var i = 0; i < 10; i++)
					eq.SetAmp((float)st.Bands[i], (uint)i);
			}
			_mp.SetEqualizer(eq);
			var old = _eq;
			_eq = eq;
			old?.Dispose();
		}
		catch { }
	}

	[ObservableProperty] private bool _hasMedia;
	[ObservableProperty] private bool _isPlaying;
	[ObservableProperty] private string _title = "";
	[ObservableProperty] private string _subtitle = "";
	[ObservableProperty] private string? _artPath;
	[ObservableProperty] private ImageSource? _artSource;
	[ObservableProperty] private double _progress;
	[ObservableProperty] private string _positionText = "0:00";
	[ObservableProperty] private string _lengthText = "0:00";
	[ObservableProperty] private bool _isSeeking;
	[ObservableProperty] private bool _shuffle;
	[ObservableProperty] private AudioRepeat _repeat = AudioRepeat.Off;
	[ObservableProperty] private float _speed = 1f;
	[ObservableProperty] private string _sleepText = Loc.T("স্লিপ");

	public long PositionMs { get; private set; }
	public long LengthMs { get; private set; }

	public bool HasArt => ArtSource is not null;
	public string PlayGlyph => IsPlaying ? "pause" : "play";
	public string RepeatGlyph => Repeat == AudioRepeat.One ? "repeat_one" : "repeat";
	public bool RepeatActive => Repeat != AudioRepeat.Off;
	public string SpeedText => $"{Speed:0.##}x";
	public bool SleepActive => _sleepIndex != 0;

	private MediaItem? Current =>
		_cursor >= 0 && _cursor < _order.Count ? _queue[_order[_cursor]] : null;

	partial void OnIsPlayingChanged(bool value)
	{
		OnPropertyChanged(nameof(PlayGlyph));
		if (!value) SavePosition();
		RaiseState();
	}

	partial void OnArtSourceChanged(ImageSource? value) => OnPropertyChanged(nameof(HasArt));
	partial void OnRepeatChanged(AudioRepeat value)
	{
		OnPropertyChanged(nameof(RepeatGlyph));
		OnPropertyChanged(nameof(RepeatActive));
		SavePosition();
	}
	partial void OnSpeedChanged(float value) => OnPropertyChanged(nameof(SpeedText));

	partial void OnShuffleChanged(bool value)
	{
		if (_cursor < 0 || _queue.Count == 0) return;
		var currentQueueIndex = _order[_cursor];
		BuildOrder(currentQueueIndex);
		SaveQueue();
	}

	private bool _stateQueued;

	// Play, pause, length and art changes arrive in bursts. Refreshing the notification, media
	// session and widget for each one competes with audio start-up, so they are merged into one.
	private void RaiseState()
	{
		if (_stateQueued) return;
		_stateQueued = true;
		_ = Task.Delay(180).ContinueWith(_ => MainThread.BeginInvokeOnMainThread(() =>
		{
			_stateQueued = false;
			try { StateChanged?.Invoke(); }
			catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
		}), TaskScheduler.Default);
	}

	private long _startOnceMs;

	public void PlayQueue(IReadOnlyList<MediaItem> items, int index, long startMs = 0)
	{
		if (items.Count == 0) return;
		_startOnceMs = startMs;
		EnsurePlayer();

		_queue.Clear();
		_queue.AddRange(items);
		BuildOrder(Math.Clamp(index, 0, items.Count - 1));
		if (_restored)
		{
			_restored = false;
			EnsurePlayer();
		}
		PositionMs = 0;
		SaveQueue();

		HasMedia = true;
		AudioServiceController.Start();
		LoadCurrent();
	}

	private void BuildOrder(int startQueueIndex)
	{
		_order = Enumerable.Range(0, _queue.Count).ToList();
		if (Shuffle)
		{
			for (var i = _order.Count - 1; i > 0; i--)
			{
				var j = _rng.Next(i + 1);
				(_order[i], _order[j]) = (_order[j], _order[i]);
			}
			var at = _order.IndexOf(startQueueIndex);
			if (at > 0) (_order[0], _order[at]) = (_order[at], _order[0]);
			_cursor = 0;
		}
		else
		{
			_cursor = startQueueIndex;
		}
	}

	public void PlayNext(MediaItem item)
	{
		if (!HasMedia)
		{
			PlayQueue(new[] { item }, 0);
			return;
		}
		_queue.Add(item);
		_order.Insert(_cursor + 1, _queue.Count - 1);
		SaveQueue();
		Toaster.Show(Loc.T("এরপর চালানো হবে"));
	}

	public void AddToQueue(MediaItem item)
	{
		if (!HasMedia)
		{
			PlayQueue(new[] { item }, 0);
			return;
		}
		_queue.Add(item);
		_order.Add(_queue.Count - 1);
		SaveQueue();
		Toaster.Show(Loc.T("কিউতে যোগ হয়েছে"));
	}

	public IReadOnlyList<QueueRowVm> BuildQueueRows()
	{
		var rows = new List<QueueRowVm>(_order.Count);
		for (var pos = 0; pos < _order.Count; pos++)
		{
			var item = _queue[_order[pos]];
			var p = pos;
			var who = item.Kind == (int)MediaKind.Video || string.IsNullOrEmpty(item.Artist) ? item.FolderName : item.Artist;
			rows.Add(new QueueRowVm(item.Title, who, pos == _cursor, () => JumpTo(p)));
		}
		return rows;
	}

	public void JumpTo(int orderPosition)
	{
		if (orderPosition < 0 || orderPosition >= _order.Count) return;
		_cursor = orderPosition;
		LoadCurrent();
	}

	private void EnsurePlayer()
	{
		if (_mp is not null) return;

		VlcHost.EnsureCore();

		_levelled = VlcHost.EvenVolume;
		_libVlc = VlcHost.Get(VlcHost.VolumeOptions());
		_mp = new MediaPlayer(_libVlc);
		ApplyEqualizer();

		HookPlayer(_mp);
	}

	private void HookPlayer(MediaPlayer p)
	{
		p.Playing += (_, _) => MainThread.BeginInvokeOnMainThread(() =>
		{
			if (!ReferenceEquals(p, _mp)) return;
			IsPlaying = true;
			if (Math.Abs(Speed - 1f) > 0.001f) p.SetRate(Speed);
		});
		p.Paused += (_, _) => MainThread.BeginInvokeOnMainThread(() =>
		{
			if (ReferenceEquals(p, _mp)) IsPlaying = false;
		});
		p.EndReached += (_, _) => MainThread.BeginInvokeOnMainThread(() =>
		{
			if (ReferenceEquals(p, _mp)) OnEnded();
		});
		p.EncounteredError += (_, _) => MainThread.BeginInvokeOnMainThread(() =>
		{
			if (!ReferenceEquals(p, _mp)) return;
			Toaster.Show(Loc.T("এই ফাইলটি চালানো যায়নি"));
			if (_cursor + 1 < _order.Count) Next();
		});
		p.TimeChanged += (_, e) =>
		{
			var t = e.Time;
			MainThread.BeginInvokeOnMainThread(() =>
			{
				if (ReferenceEquals(p, _mp)) OnTime(t);
			});
		};
		p.LengthChanged += (_, e) =>
		{
			var l = e.Length;
			MainThread.BeginInvokeOnMainThread(() =>
			{
				if (!ReferenceEquals(p, _mp)) return;
				LengthMs = l;
				LengthText = PlayerViewModel.FormatTime(l);
				RaiseState();
			});
		};
	}

	private bool _levelled;
	private bool _fading;
	private int _baseVolume = 100;
	private MediaPlayer? _outPlayer;
	private Media? _outMedia;
	private CancellationTokenSource? _fadeCts;

	private static int CrossfadeMs => Preferences.Get("CrossfadeLevel", 0) * 3000;

	private Media? OpenMedia(MediaItem item)
	{
		var media = CreateMedia(item);
		if (media is not null && item.Kind == (int)MediaKind.Video) media.AddOption(":no-video");
		return media;
	}

	private void StartCrossfade(int fadeMs)
	{
		if (_fading || _mp is null || _libVlc is null || _order.Count < 2) return;
		var next = _cursor + 1 < _order.Count ? _cursor + 1 : (Repeat == AudioRepeat.All ? 0 : -1);
		if (next < 0) return;

		var item = _queue[_order[next]];
		var media = OpenMedia(item);
		if (media is null) return;

		var incoming = new MediaPlayer(_libVlc);
		HookPlayer(incoming);
		incoming.Volume = 0;
		if (_eq is not null) incoming.SetEqualizer(_eq);

		_outPlayer = _mp;
		_outMedia = _media;
		_mp = incoming;
		_media = media;
		_cursor = next;
		_fading = true;
		_ended = false;

		incoming.Media = media;
		incoming.Play();

		Title = item.Title;
		Subtitle = item.Kind == (int)MediaKind.Video || string.IsNullOrEmpty(item.Artist) ? item.FolderName : item.Artist;
		Progress = 0;
		PositionMs = 0;
		LengthMs = item.DurationMs;
		PositionText = "0:00";
		LengthText = PlayerViewModel.FormatTime(item.DurationMs);
		ArtPath = null;
		ArtSource = null;
		SavePosition();
		RaiseState();
		_ = LoadArtAsync(item);

		_fadeCts = new CancellationTokenSource();
		_ = FadeAsync(_outPlayer, incoming, fadeMs, _fadeCts.Token);
	}

	private async Task FadeAsync(MediaPlayer outgoing, MediaPlayer incoming, int ms, CancellationToken token)
	{
		var steps = Math.Max(1, ms / 100);
		try
		{
			for (var i = 1; i <= steps; i++)
			{
				await Task.Delay(100, token);
				var p = i / (double)steps;
				outgoing.Volume = (int)(_baseVolume * Math.Cos(p * Math.PI / 2));
				incoming.Volume = (int)(_baseVolume * Math.Sin(p * Math.PI / 2));
			}
		}
		catch (OperationCanceledException)
		{
			return;
		}
		FinishFade();
	}

	private void FinishFade()
	{
		if (!_fading) return;
		_fading = false;
		_fadeCts?.Cancel();
		_fadeCts = null;

		var player = _outPlayer;
		var media = _outMedia;
		_outPlayer = null;
		_outMedia = null;
		if (_mp is not null) _mp.Volume = _baseVolume;

		Task.Run(() =>
		{
			try
			{
				player?.Stop();
				player?.Dispose();
				media?.Dispose();
			}
			catch { }
		});
	}

	private void RecreatePlayer()
	{
		var oldPlayer = _mp;
		var oldMedia = _media;
		_mp = null;
		_media = null;
		EnsurePlayer();
		Task.Run(() =>
		{
			try
			{
				oldPlayer?.Stop();
				oldPlayer?.Dispose();
				oldMedia?.Dispose();
			}
			catch { }
		});
	}

	private Media? CreateMedia(MediaItem item)
	{
		if (_libVlc is null) return null;

		if (!string.IsNullOrEmpty(item.Path) && File.Exists(item.Path))
			return new Media(_libVlc, item.Path, FromType.FromPath);

		try
		{
			var baseUri = item.Kind == (int)MediaKind.Video
				? Android.Provider.MediaStore.Video.Media.ExternalContentUri!
				: Android.Provider.MediaStore.Audio.Media.ExternalContentUri!;
			var uri = Android.Content.ContentUris.WithAppendedId(baseUri, item.MediaStoreId);
			var pfd = Android.App.Application.Context.ContentResolver!.OpenFileDescriptor(uri, "r");
			return pfd is null ? null : new Media(_libVlc, pfd.DetachFd());
		}
		catch
		{
			return null;
		}
	}

	private void LoadCurrent()
	{
		var item = Current;
		if (item is null) return;
		if (_restored)
		{
			_restored = false;
			EnsurePlayer();
			AudioServiceController.Start();
		}
		if (_mp is null) return;
		FinishFade();
		if (_levelled != VlcHost.EvenVolume) RecreatePlayer();

		_ended = false;
		Title = item.Title;
		Subtitle = item.Kind == (int)MediaKind.Video || string.IsNullOrEmpty(item.Artist) ? item.FolderName : item.Artist;
		IsSeeking = false;
		Progress = 0;
		PositionMs = 0;
		LengthMs = item.DurationMs;
		PositionText = "0:00";
		LengthText = PlayerViewModel.FormatTime(item.DurationMs);
		ArtPath = null;
		ArtSource = null;

		var media = CreateMedia(item);
		if (media is null)
		{
			Toaster.Show(Loc.T("ফাইলটি খোলা যায়নি"));
			return;
		}
		if (item.Kind == (int)MediaKind.Video)
			media.AddOption(":no-video");
		if (_startOnceMs > 1000)
		{
			media.AddOption(":start-time=" + (_startOnceMs / 1000.0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
			_startOnceMs = 0;
		}

		var old = _media;
		_media = media;
		_mp.Media = media;
		RequestFocus();
		RegisterNoisy();
		_mp.Play();
		old?.Dispose();

		SavePosition();
		RaiseState();
		_ = LoadArtAsync(item);
	}

	private async Task LoadArtAsync(MediaItem item)
	{
		var path = await _thumbs.GetAsync(item);
		if (path is null || !ReferenceEquals(item, Current)) return;
		MainThread.BeginInvokeOnMainThread(() =>
		{
			ArtPath = path;
			ArtSource = ImageSource.FromFile(path);
			RaiseState();
		});
	}

	private void OnTime(long t)
	{
		if (IsSeeking) return;
		PositionMs = t;
		if (LengthMs > 0) Progress = Math.Clamp((double)t / LengthMs, 0, 1);
		var shown = PlayerViewModel.FormatTime(t);
		if (shown != PositionText) PositionText = shown;
		var fade = CrossfadeMs;
		if (fade > 0 && !_fading && !_restored && Repeat != AudioRepeat.One && LengthMs > fade * 3 && t > 0 && LengthMs - t <= fade)
			StartCrossfade(fade);
		if (Environment.TickCount64 - _lastSessionSave > 5000) SavePosition();
	}

	private void OnEnded()
	{
		if (Repeat == AudioRepeat.One)
		{
			LoadCurrent();
			return;
		}

		if (_cursor + 1 < _order.Count)
		{
			_cursor++;
			LoadCurrent();
		}
		else if (Repeat == AudioRepeat.All)
		{
			_cursor = 0;
			LoadCurrent();
		}
		else
		{
			_ended = true;
			IsPlaying = false;
			Progress = 0;
			PositionText = "0:00";
			RaiseState();
		}
	}

	public void Play()
	{
		if (!HasMedia) return;
		if (_restored)
		{
			_startOnceMs = PositionMs;
			LoadCurrent();
			return;
		}
		if (_mp is null) return;
		if (_ended)
		{
			LoadCurrent();
			return;
		}
		RequestFocus();
		_mp.Play();
	}

	public void Pause()
	{
		if (_mp is null || !HasMedia) return;
		FinishFade();
		_mp.SetPause(true);
	}

	public void Toggle()
	{
		if (!HasMedia) return;
		if (_mp is null || _restored)
		{
			Play();
			return;
		}
		if (_mp.IsPlaying) Pause();
		else Play();
	}

	public void Next()
	{
		if (!HasMedia || _order.Count == 0) return;
		_cursor = _cursor + 1 < _order.Count ? _cursor + 1 : 0;
		LoadCurrent();
	}

	public void Previous()
	{
		if (!HasMedia || _order.Count == 0) return;
		if (PositionMs > 3000)
		{
			SeekMs(0);
			return;
		}
		_cursor = _cursor - 1 >= 0 ? _cursor - 1 : _order.Count - 1;
		LoadCurrent();
	}

	public void SeekMs(long ms)
	{
		if (_mp is null && !_restored) return;
		ms = Math.Clamp(ms, 0, LengthMs > 0 ? LengthMs : long.MaxValue);
		if (_mp is not null) _mp.Time = ms;
		PositionMs = ms;
		PositionText = PlayerViewModel.FormatTime(ms);
		if (LengthMs > 0) Progress = Math.Clamp((double)ms / LengthMs, 0, 1);
		SavePosition();
		RaiseState();
	}

	public void BeginSeek() => IsSeeking = true;

	public void PreviewSeek(double value)
	{
		if (IsSeeking) PositionText = PlayerViewModel.FormatTime((long)(value * LengthMs));
	}

	public void CommitSeek(double value)
	{
		if (LengthMs > 0) SeekMs((long)(value * LengthMs));
		IsSeeking = false;
	}

	public void StopAndClear()
	{
		FinishFade();
		_restored = false;
		_sleepCts?.Cancel();
		_sleepIndex = 0;
		SleepText = Loc.T("স্লিপ");
		OnPropertyChanged(nameof(SleepActive));

		UnregisterNoisy();
		AbandonFocus();

		var mp = _mp;
		var media = _media;
		_mp = null;
		_libVlc = null;
		_media = null;

		_queue.Clear();
		_order = new List<int>();
		_cursor = -1;
		HasMedia = false;
		IsPlaying = false;
		Title = "";
		Subtitle = "";
		ArtSource = null;
		ArtPath = null;
		Progress = 0;

		AudioServiceController.Stop();
		ForgetSession();
		RaiseState();

		Task.Run(() =>
		{
			try
			{
				mp?.Stop();
				mp?.Dispose();
				media?.Dispose();
			}
			catch { }
		});
	}

	[RelayCommand] private void TogglePlayPause() => Toggle();
	[RelayCommand] private void NextTrack() => Next();
	[RelayCommand] private void PreviousTrack() => Previous();
	[RelayCommand] private void ToggleShuffle() => Shuffle = !Shuffle;
	[RelayCommand] private void Close() => StopAndClear();

	[RelayCommand]
	private void CycleRepeat() => Repeat = (AudioRepeat)(((int)Repeat + 1) % 3);

	[RelayCommand]
	private void CycleSpeed()
	{
		var i = Array.IndexOf(Speeds, Speed);
		Speed = Speeds[(i + 1) % Speeds.Length];
		_mp?.SetRate(Speed);
		RaiseState();
	}

	[RelayCommand]
	private void CycleSleep()
	{
		_sleepIndex = (_sleepIndex + 1) % SleepSteps.Length;
		var minutes = SleepSteps[_sleepIndex];
		_sleepCts?.Cancel();
		OnPropertyChanged(nameof(SleepActive));

		if (minutes == 0)
		{
			SleepText = Loc.T("স্লিপ");
			return;
		}

		SleepText = Loc.F("{0} মিনিট", minutes);
		var cts = new CancellationTokenSource();
		_sleepCts = cts;
		_ = SleepAsync(minutes, cts.Token);
		Toaster.Show(Loc.F("{0} মিনিট পরে বন্ধ হবে", minutes));
	}

	private async Task SleepAsync(int minutes, CancellationToken token)
	{
		try
		{
			await Task.Delay(TimeSpan.FromMinutes(minutes), token);
			Pause();
			_sleepIndex = 0;
			SleepText = Loc.T("স্লিপ");
			OnPropertyChanged(nameof(SleepActive));
		}
		catch (OperationCanceledException) { }
	}

	private static Android.Media.AudioManager? AudioManager =>
		Android.App.Application.Context.GetSystemService(Android.Content.Context.AudioService) as Android.Media.AudioManager;

	private bool _hasFocus;

	private void RequestFocus()
	{
		if (_hasFocus) return;

		var am = AudioManager;
		if (am is null) return;

		_focusListener ??= new FocusListener(this);

		if (OperatingSystem.IsAndroidVersionAtLeast(26))
		{
			if (_focusRequest is null)
			{
				var attrs = new Android.Media.AudioAttributes.Builder();
				attrs.SetUsage(Android.Media.AudioUsageKind.Media);
				attrs.SetContentType(Android.Media.AudioContentType.Music);

				var builder = new Android.Media.AudioFocusRequestClass.Builder(Android.Media.AudioFocus.Gain);
				builder.SetAudioAttributes(attrs.Build()!);
				builder.SetOnAudioFocusChangeListener(_focusListener);
				_focusRequest = builder.Build();
			}
			am.RequestAudioFocus(_focusRequest!);
		}
		else
		{
#pragma warning disable CA1422
			am.RequestAudioFocus(_focusListener, Android.Media.Stream.Music, Android.Media.AudioFocus.Gain);
#pragma warning restore CA1422
		}
		_hasFocus = true;
	}

	private void AbandonFocus()
	{
		_hasFocus = false;
		var am = AudioManager;
		if (am is null) return;
		try
		{
			if (OperatingSystem.IsAndroidVersionAtLeast(26) && _focusRequest is not null)
				am.AbandonAudioFocusRequest(_focusRequest);
		}
		catch { }
	}

	internal void HandleFocus(Android.Media.AudioFocus change)
	{
		switch (change)
		{
			case Android.Media.AudioFocus.Loss:
				_hasFocus = false;
				_resumeOnFocus = false;
				Pause();
				break;
			case Android.Media.AudioFocus.LossTransient:
				_hasFocus = false;
				_resumeOnFocus = _mp?.IsPlaying == true;
				Pause();
				break;
			case Android.Media.AudioFocus.LossTransientCanDuck:
				_baseVolume = 35;
				if (_mp is not null && !_fading) _mp.Volume = _baseVolume;
				break;
			case Android.Media.AudioFocus.Gain:
				_hasFocus = true;
				_baseVolume = 100;
				if (_mp is not null && !_fading) _mp.Volume = _baseVolume;
				if (_resumeOnFocus)
				{
					_resumeOnFocus = false;
					_mp?.Play();
				}
				break;
		}
	}

	private void RegisterNoisy()
	{
		if (_noisy is not null) return;
		try
		{
			_noisy = new NoisyReceiver { Callback = () => MainThread.BeginInvokeOnMainThread(Pause) };
			Android.App.Application.Context.RegisterReceiver(
				_noisy, new Android.Content.IntentFilter(Android.Media.AudioManager.ActionAudioBecomingNoisy));
		}
		catch { }
	}

	private void UnregisterNoisy()
	{
		if (_noisy is null) return;
		try { Android.App.Application.Context.UnregisterReceiver(_noisy); } catch { }
		_noisy = null;
	}

	private sealed class FocusListener : Java.Lang.Object, Android.Media.AudioManager.IOnAudioFocusChangeListener
	{
		private readonly AudioEngine _engine;
		public FocusListener(AudioEngine engine) => _engine = engine;

		public void OnAudioFocusChange(Android.Media.AudioFocus focusChange) =>
			MainThread.BeginInvokeOnMainThread(() => _engine.HandleFocus(focusChange));
	}

	private sealed class NoisyReceiver : Android.Content.BroadcastReceiver
	{
		public Action? Callback { get; set; }

		public override void OnReceive(Android.Content.Context? context, Android.Content.Intent? intent)
		{
			if (intent?.Action == Android.Media.AudioManager.ActionAudioBecomingNoisy)
				Callback?.Invoke();
		}
	}
}
