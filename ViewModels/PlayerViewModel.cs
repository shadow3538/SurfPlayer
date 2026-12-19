using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LibVLCSharp.Shared;
using LibVLCSharp.Shared.Structures;
using SurfPlayer.Models;
using SurfPlayer.Services;

namespace SurfPlayer.ViewModels;

public enum PlayerSheet { None, Speed, Audio, Subtitle, More, Sleep, Aspect, Queue, Equalizer, Bookmarks }
public enum RepeatMode { Off = 0, One = 1, All = 2 }
public enum AspectMode { Fit = 0, Fill = 1, Stretch = 2, R16x9 = 3, R4x3 = 4 }

public partial class PlayerViewModel : ObservableObject
{

	private readonly SettingsService _settings;
	private readonly LibraryService _library;
	private readonly PlayerSession _session;
	private readonly VaultService _vault;
	private readonly MediaOpsService _ops;
	private readonly RecycleBinService _bin;
	private readonly EqualizerStore _eqStore;
	private CancellationTokenSource? _sleepCts;
	private bool _boosting;
	private float _preBoostSpeed = 1f;

	private LibVLC? _libVlc;
	private MediaPlayer? _mp;
	private Media? _media;
	private Equalizer? _eq;
	private MediaItem? _current;
	private int _index;
	private int _decoder;
	private int _flip;
	private FramePreview? _frames;

	[ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSeekPreview))] private ImageSource? _seekPreview;
	public bool HasSeekPreview => SeekPreview is not null;

	private void CycleFlip()
	{
		_flip = (_flip + 1) % 3;
		Toaster.Show(_flip switch { 1 => "Mirrored", 2 => "Flipped upside down", _ => "Normal picture" });
		ReloadPlayer();
	}

	private void ClearFrames()
	{
		_frames?.Dispose();
		_frames = null;
		SeekPreview = null;
	}
	private bool _started;
	private bool _shutDown;
	private long _posMs;
	private long _lengthMs;
	private long _lastSavedMs;
	private double _screenW = 16, _screenH = 9;
	private CancellationTokenSource? _hideCts;
	private CancellationTokenSource? _hudCts;
	private CancellationTokenSource? _lockCts;

	private int _gestureMode;
	private long _gestureStartMs;
	private long _gestureTargetMs;
	private float _gestureStartValue;
	private bool _gestureActive;

	public PlayerViewModel(SettingsService settings, LibraryService library, PlayerSession session, VaultService vault,
		MediaOpsService ops, EqualizerStore eqStore, RecycleBinService bin)
	{
		_bin = bin;
		_vault = vault;
		_ops = ops;
		_eqStore = eqStore;
		_decoder = settings.DecoderMode;
		_shuffle = settings.GetBool("VideoShuffle", false);
		_settings = settings;
		_library = library;
		_session = session;

		SpeedChips = MakeGroup(new[] { 25, 50, 75, 100, 125, 150, 175, 200, 300, 400 },
			v => $"{v / 100.0:0.##}x", 100, SetSpeed);
		AspectChips = MakeGroup(new[] { 0, 1, 2, 3, 4 },
			v => ((AspectMode)v) switch
			{
				AspectMode.Fit => Loc.T("ফিট"),
				AspectMode.Fill => Loc.T("ফিল (ক্রপ)"),
				AspectMode.Stretch => Loc.T("স্ট্রেচ"),
				AspectMode.R16x9 => "16:9",
				_ => "4:3"
			}, 0, v => { Aspect = (AspectMode)v; });
		DecoderChips = MakeGroup(new[] { 1, 2, 3 },
			v => v switch { 1 => "HW decoder", 2 => "HW+ decoder", _ => "SW decoder" }, settings.DecoderMode, ApplyDecoderFromDialog);
		SleepChips = MakeGroup(new[] { 0, 15, 30, 45, 60, 90 },
			v => v == 0 ? Loc.T("বন্ধ") : Loc.F("{0} মিনিট", v), 0, StartSleep);
		BuildMoreRows();
		BuildShortcuts();
		RepeatChips = MakeGroup(new[] { 0, 1, 2 },
			v => ((RepeatMode)v) switch { RepeatMode.Off => Loc.T("বন্ধ"), RepeatMode.One => Loc.T("একটি"), _ => Loc.T("সব") },
			0, v => { Repeat = (RepeatMode)v; });
	}

	[ObservableProperty] private MediaPlayer? _player;
	[ObservableProperty] private string _title = "";
	[ObservableProperty] private bool _isPlaying;
	[ObservableProperty] private bool _isLoading = true;
	[ObservableProperty] private bool _showControls = true;
	[ObservableProperty] private bool _isLocked;
	[ObservableProperty] private bool _showLockIcon;
	[ObservableProperty] private bool _isInPip;
	[ObservableProperty] private bool _isSeeking;
	[ObservableProperty] private double _progress;
	[ObservableProperty] private string _positionText = "0:00";
	[ObservableProperty] private string _lengthText = "0:00";
	[ObservableProperty] private float _speed = 1f;
	[ObservableProperty] private PlayerSheet _activeSheet = PlayerSheet.None;
	[ObservableProperty] private AspectMode _aspect = AspectMode.Fit;
	[ObservableProperty] private RepeatMode _repeat = RepeatMode.Off;
	[ObservableProperty] private bool _shuffle;
	[ObservableProperty] private long? _markA;
	[ObservableProperty] private long? _markB;
	[ObservableProperty] private double _boostPercent = 100;
	[ObservableProperty] private int _audioDelayMs;
	[ObservableProperty] private int _subDelayMs;
	[ObservableProperty] private IReadOnlyList<ChipVm> _audioTracks = Array.Empty<ChipVm>();
	[ObservableProperty] private IReadOnlyList<ChipVm> _subTracks = Array.Empty<ChipVm>();
	[ObservableProperty] private IReadOnlyList<ChipVm> _eqChips = Array.Empty<ChipVm>();

	[ObservableProperty] private bool _showHud;
	[ObservableProperty] private string _hudGlyph = "play";
	[ObservableProperty] private string _hudText = "";
	[ObservableProperty] private double _hudValue;
	[ObservableProperty] private bool _hudHasBar;

	public bool ShowFrameStep => !IsPlaying && !IsLoading && _mp is not null;
	partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(ShowFrameStep));

	public IReadOnlyList<ChipVm> SpeedChips { get; }
	public IReadOnlyList<ChipVm> AspectChips { get; }
	public IReadOnlyList<ChipVm> RepeatChips { get; }
	public IReadOnlyList<ChipVm> DecoderChips { get; }
	public IReadOnlyList<ChipVm> SleepChips { get; }
	public IReadOnlyList<ChipVm> MoreRows { get; private set; } = Array.Empty<ChipVm>();

	[ObservableProperty] private IReadOnlyList<ChipVm> _queueRows = Array.Empty<ChipVm>();
	[ObservableProperty] private bool _nightMode;

	public bool IsSleepSheet => ActiveSheet == PlayerSheet.Sleep;
	public bool IsAspectSheet => ActiveSheet == PlayerSheet.Aspect;
	public bool IsQueueSheet => ActiveSheet == PlayerSheet.Queue;

	public bool ShowSeekButtons => _settings.ShowSeekButtons;
	public bool ShowPrevNext => _settings.ShowPrevNextButtons;
	public int DoubleTapSeconds => _settings.DoubleTapSeconds;
	public string DecoderLabel => _decoder switch { 2 => "HW+", 3 => "SW", _ => "HW" };
	public string AbText => MarkA is null ? Loc.T("A-B লুপ: বন্ধ") : MarkB is null ? Loc.T("A-B লুপ: A সেট হয়েছে") : Loc.T("A-B লুপ: চালু");

	public bool ShowOverlay => ShowControls && !IsLocked && !IsInPip;
	public bool GesturesEnabled => !IsLocked && !IsInPip;
	public bool HasSheet => ActiveSheet != PlayerSheet.None && !IsInPip;
	public bool IsSpeedSheet => ActiveSheet == PlayerSheet.Speed;
	public bool IsAudioSheet => ActiveSheet == PlayerSheet.Audio;
	public bool IsSubtitleSheet => ActiveSheet == PlayerSheet.Subtitle;
	public bool IsMoreSheet => ActiveSheet == PlayerSheet.More;
	public string PlayGlyph => IsPlaying ? "pause" : "play";
	public string SpeedText => $"{Speed:0.##}x";
	public string RepeatGlyph => Repeat == RepeatMode.One ? "repeat_one" : "repeat";
	public bool RepeatActive => Repeat != RepeatMode.Off;
	public bool AbActive => MarkA.HasValue;
	public bool CanSaveClip => MarkA.HasValue && MarkB.HasValue && !IsSavingClip;
	[ObservableProperty] [NotifyPropertyChangedFor(nameof(CanSaveClip))] private bool _isSavingClip;

	[RelayCommand]
	private async Task SaveClipAsync()
	{
		if (MarkA is not { } a || MarkB is not { } b || _current is null || IsSavingClip) return;
		var engine = IPlatformApplication.Current?.Services.GetService(typeof(ConverterEngine)) as ConverterEngine;
		if (engine is null) return;
		if (engine.IsRunning)
		{
			Toaster.Show("A conversion is running. Try again when it finishes.");
			return;
		}

		var item = _current;
		IsSavingClip = true;
		Toaster.Show("Saving the clip…");
		engine.BeginBatch(1);
		try
		{
			var result = await engine.RunAsync(new ConvertJob(item, ConvertMode.TrimCopy, a / 1000.0, (b - a) / 1000.0,
				0, false, 0, 0, 0, false, $"clip_{DateTime.Now:HHmmss}"));
			Toaster.Show(result.Success ? "Clip saved in Movies/SurfPlayer"
				: result.Cancelled ? "Cancelled" : "Could not save the clip: " + result.Error);
		}
		catch (Exception ex)
		{
			Toaster.Show("Could not save the clip: " + ex.Message);
		}
		finally
		{
			engine.EndBatch();
			IsSavingClip = false;
		}
	}
	public string BoostText => $"{(int)BoostPercent}%";
	public string AudioDelayText => $"{AudioDelayMs:+0;-0;0} ms";
	public string SubDelayText => $"{SubDelayMs:+0;-0;0} ms";
	public string SheetTitle => ActiveSheet switch
	{
		PlayerSheet.Speed => Loc.T("প্লেব্যাক স্পিড"),
		PlayerSheet.Audio => Loc.T("অডিও"),
		PlayerSheet.Subtitle => Loc.T("সাবটাইটেল"),
		PlayerSheet.Sleep => Loc.T("স্লিপ টাইমার"),
		PlayerSheet.Aspect => Loc.T("ভিডিও সাইজ"),
		PlayerSheet.Queue => Loc.T("প্লেলিস্ট"),
		PlayerSheet.Equalizer => "Equalizer",
		PlayerSheet.Bookmarks => "Bookmarks",
		_ => Loc.T("আরও")
	};

	private void RaiseOverlay()
	{
		OnPropertyChanged(nameof(ShowOverlay));
		OnPropertyChanged(nameof(GesturesEnabled));
		OnPropertyChanged(nameof(HasSheet));
		OnPropertyChanged(nameof(ShowPanel));
		OnPropertyChanged(nameof(ShowSpeedCard));
	}

	partial void OnShowControlsChanged(bool value) => RaiseOverlay();
	partial void OnIsLockedChanged(bool value) => RaiseOverlay();
	partial void OnIsInPipChanged(bool value) => RaiseOverlay();

	partial void OnIsPlayingChanged(bool value)
	{
		OnPropertyChanged(nameof(PlayGlyph));
		OnPropertyChanged(nameof(ShowFrameStep));
		PlayerPlatform.IsVideoPlaying = value;
	}

	partial void OnActiveSheetChanged(PlayerSheet value)
	{
		RaiseOverlay();
		OnPropertyChanged(nameof(IsSpeedSheet));
		OnPropertyChanged(nameof(IsAudioSheet));
		OnPropertyChanged(nameof(IsSubtitleSheet));
		OnPropertyChanged(nameof(IsMoreSheet));
		OnPropertyChanged(nameof(IsSleepSheet));
		OnPropertyChanged(nameof(IsAspectSheet));
		OnPropertyChanged(nameof(IsQueueSheet));
		OnPropertyChanged(nameof(IsEqualizerSheet));
		OnPropertyChanged(nameof(IsBookmarksSheet));
		OnPropertyChanged(nameof(IsListSheet));
		OnPropertyChanged(nameof(SheetTitle));
	}

	partial void OnSpeedChanged(float value)
	{
		OnPropertyChanged(nameof(SpeedText));
		OnPropertyChanged(nameof(SpeedDisplay));
		RefreshShortcutStates();
	}

	partial void OnRepeatChanged(RepeatMode value)
	{
		OnPropertyChanged(nameof(RepeatGlyph));
		OnPropertyChanged(nameof(RepeatActive));
		RefreshShortcutStates();
		Select(RepeatChips, (int)value);
	}

	partial void OnAspectChanged(AspectMode value)
	{
		Select(AspectChips, (int)value);
		ApplyAspect();
	}

	partial void OnMarkAChanged(long? value)
	{
		OnPropertyChanged(nameof(AbActive));
		OnPropertyChanged(nameof(AbText));
		OnPropertyChanged(nameof(CanSaveClip));
		RefreshShortcutStates();
	}

	partial void OnMarkBChanged(long? value)
	{
		OnPropertyChanged(nameof(AbText));
		OnPropertyChanged(nameof(CanSaveClip));
	}

	partial void OnBoostPercentChanged(double value)
	{
		OnPropertyChanged(nameof(BoostText));
		if (_mp is not null)
			_mp.Volume = PlayerGain();
	}

	private int PlayerGain() => (int)Math.Clamp(BoostPercent, 100, _decoder == 2 ? 200 : 100);

	partial void OnAudioDelayMsChanged(int value)
	{
		OnPropertyChanged(nameof(AudioDelayText));
		_mp?.SetAudioDelay(value * 1000L);
	}

	partial void OnSubDelayMsChanged(int value)
	{
		OnPropertyChanged(nameof(SubDelayText));
		_mp?.SetSpuDelay(value * 1000L);
	}

	public async Task StartAsync()
	{
		if (_started) return;
		_started = true;

		if (_session.Queue.Count == 0)
		{
			await BackAsync();
			return;
		}

		AudioEngine.Instance?.Pause();
		if (_session.IsVault) PlayerPlatform.SetSecure(true);

		_index = _session.Index;
		var first = _session.Queue[_index];
		_decoder = DecoderFor(first);
		var landscape = first.Width <= 0 || first.Width >= first.Height;
		PlayerPlatform.VideoAspect = first.Width > 0 && first.Height > 0 ? (double)first.Width / first.Height : 16.0 / 9;
		PlayerPlatform.PipEnabled = _settings.AutoPip;
		await Task.Delay(120);
		var startOrientation = first.Kind == (int)MediaKind.Audio ? 0
			: _settings.DefaultOrientation switch { 1 => 1, 2 => 2, _ => landscape ? 1 : 2 };
		PlayerPlatform.EnterPlayerMode(startOrientation);
		PlayerPlatform.UpdatePip(_settings.AutoPip);

		try
		{
			_libVlc = VlcHost.Get(VlcHost.BuildOptions(_settings, _flip, _decoder == 2));
			_boostApplied = _decoder == 2;
			_mp = new MediaPlayer(_libVlc);
			HookEvents(_mp);

			var eqChips = new List<ChipVm>();
			for (var i = 0; i < EqualizerStore.Presets.Length; i++)
				eqChips.Add(new ChipVm(Loc.T(EqualizerStore.Presets[i].Name), i, SetEqualizer));
			EqChips = eqChips;
			var activeEq = Array.FindIndex(EqualizerStore.Presets, pr => pr.Name == _eqStore.State.Name);
			Select(EqChips, _eqStore.State.Enabled ? activeEq : -1);
			ApplyEq();

			Player = _mp;
			await Task.Delay(60);
			LoadIndex(_index);
		}
		catch (Exception ex)
		{
			Toaster.Show(Loc.T("প্লেয়ার চালু করা যায়নি: ") + ex.Message);
			IsLoading = false;
		}
	}

	private void HookEvents(MediaPlayer mp)
	{
		mp.Playing += (_, _) => MainThread.BeginInvokeOnMainThread(OnPlaying);
		mp.Paused += (_, _) => MainThread.BeginInvokeOnMainThread(() => { IsPlaying = false; ShowControls = true; });
		mp.EndReached += (_, _) => MainThread.BeginInvokeOnMainThread(OnEnded);
		mp.EncounteredError += (_, _) => MainThread.BeginInvokeOnMainThread(() =>
		{
			IsLoading = false;
			Toaster.Show(Loc.T("ফাইলটি চালানো যায়নি"));
		});
		mp.TimeChanged += (_, e) =>
		{
			var t = e.Time;
			var id = _mediaId;
			MainThread.BeginInvokeOnMainThread(() => { if (id == _mediaId) OnTime(t); });
		};
		mp.LengthChanged += (_, e) =>
		{
			var l = e.Length;
			var id = _mediaId;
			MainThread.BeginInvokeOnMainThread(() =>
			{
				if (id != _mediaId) return;
				_lengthMs = l;
				LengthText = FormatTime(l);
			});
		};
		mp.Buffering += (_, e) =>
		{
			var loading = e.Cache < 100f;
			MainThread.BeginInvokeOnMainThread(() => IsLoading = loading);
		};
	}

	private Media? CreateMedia(MediaItem item)
	{
		if (_libVlc is null) return null;

		if (item.IsExternal)
		{
			try
			{
				var uri = Android.Net.Uri.Parse(item.ExternalUri)!;
				var scheme = uri.Scheme ?? "";
				if (scheme is "http" or "https" or "rtsp" or "rtmp")
					return new Media(_libVlc, new System.Uri(item.ExternalUri));
				if (scheme == "file" && !string.IsNullOrEmpty(uri.Path))
					return new Media(_libVlc, uri.Path, FromType.FromPath);
				var pfdExt = Android.App.Application.Context.ContentResolver!.OpenFileDescriptor(uri, "r");
				return pfdExt is null ? null : new Media(_libVlc, pfdExt.DetachFd());
			}
			catch
			{
				return null;
			}
		}

		if (!string.IsNullOrEmpty(item.Path) && File.Exists(item.Path))
			return new Media(_libVlc, item.Path, FromType.FromPath);

		try
		{
			var uri = Android.Content.ContentUris.WithAppendedId(
				Android.Provider.MediaStore.Video.Media.ExternalContentUri!, item.MediaStoreId);
			var pfd = Android.App.Application.Context.ContentResolver!.OpenFileDescriptor(uri, "r");
			if (pfd is null) return null;
			return new Media(_libVlc, pfd.DetachFd());
		}
		catch
		{
			return null;
		}
	}

	private void LoadIndex(int index, long? startAt = null, bool countPlay = true)
	{
		if (_mp is null || _libVlc is null) return;

		var target = _session.Queue[Math.Clamp(index, 0, _session.Queue.Count - 1)];
		_decoder = DecoderFor(target);
		OnPropertyChanged(nameof(DecoderLabel));
		OnPropertyChanged(nameof(CanBoost));
		OnPropertyChanged(nameof(CannotBoost));
		Select(DecoderChips, _decoder);
		if ((_decoder == 2) != _boostApplied)
		{
			if (_decoder != 2) BoostPercent = 100;
			SwapPlayer(out var previousPlayer, out var previousMedia);
			DisposeLater(previousPlayer, previousMedia);
		}

		SaveCurrent(false);

		_index = Math.Clamp(index, 0, _session.Queue.Count - 1);
		var item = _session.Queue[_index];
		_current = item;

		Title = item.Title;
		_mediaId++;
		ClearFrames();
		IsSeeking = false;
		_gestureActive = false;
		_gestureMode = 0;
		_lastUiSlot = -1;
		Progress = 0;
		_posMs = 0;
		_lastSavedMs = 0;
		_lengthMs = item.DurationMs;
		PositionText = "0:00";
		LengthText = FormatTime(item.DurationMs);
		MarkA = null;
		MarkB = null;
		_externalSubtitle = null;
		_afterReload = null;
		IsLoading = true;

		var media = CreateMedia(item);
		if (media is null)
		{
			IsLoading = false;
			Toaster.Show(Loc.T("ফাইলটি খোলা যায়নি"));
			return;
		}

		switch (_flip != 0 ? 3 : _decoder)
		{
			case 1:
				media.AddOption(":avcodec-hw=any");
				media.AddOption(":codec=mediacodec_ndk,all");
				break;
			case 2:
				media.AddOption(":avcodec-hw=any");
				media.AddOption(":codec=mediacodec_ndk,mediacodec_jni,all");
				media.AddOption(":file-caching=1500");
				break;
			case 3:
				media.AddOption(":avcodec-hw=none");
				media.AddOption(":codec=avcodec,all");
				break;
		}

		var resume = startAt ?? ResumeMs(item);
		if (resume > 0)
			media.AddOption(":start-time=" + (resume / 1000.0).ToString("0.###", CultureInfo.InvariantCulture));
		if (startAt is null && resume > 0) ShowResume();
		else DismissResume();

		var old = _media;
		_media = media;
		_mp.Media = media;
		_mediaId++;
		_mp.Play();
		old?.Dispose();

		PlayerPlatform.VideoAspect = item.Width > 0 && item.Height > 0 ? (double)item.Width / item.Height : 16.0 / 9;
		if (item.MediaStoreId >= 0 && countPlay)
			_ = _library.SavePositionAsync(MediaKind.Video, item.MediaStoreId, item.LastPositionMs, true);
	}

	private long ResumeMs(MediaItem item)
	{
		if (!_settings.RememberPosition) return 0;
		var p = item.LastPositionMs;
		if (p < 5000) return 0;
		if (item.DurationMs > 0 && p > item.DurationMs * 0.95) return 0;
		return p;
	}

	private void OnPlaying()
	{
		IsPlaying = true;
		IsLoading = false;
		if (_mp is null) return;

		if (Math.Abs(Speed - 1f) > 0.001f) _mp.SetRate(Speed);
		_mp.Volume = PlayerGain();
		if (_muted) _mp.Mute = true;
		ApplyAspect();
		ScheduleHide();
		if (_nudgePending)
		{
			_nudgePending = false;
			_ = Task.Delay(300).ContinueWith(_ => MainThread.BeginInvokeOnMainThread(() => SurfaceNudge?.Invoke()));
		}
		if (_afterReload is { } state)
		{
			_afterReload = null;
			_ = RestoreAfterReloadAsync(state);
		}
	}

	private long _lastUiSlot = -1;
	private volatile int _mediaId;

	private void OnTime(long t)
	{
		if (IsSeeking || _shutDown) return;
		_posMs = t;
		var slot = t / 500;
		if (slot != _lastUiSlot)
		{
			_lastUiSlot = slot;
			if (_lengthMs > 0) Progress = Math.Clamp((double)t / _lengthMs, 0, 1);
			PositionText = FormatTime(t);
		}

		if (MarkA.HasValue && MarkB.HasValue && t >= MarkB.Value && _mp is not null)
			_mp.Time = MarkA.Value;

		if (Math.Abs(t - _lastSavedMs) >= 5000)
		{
			_lastSavedMs = t;
			SaveCurrent(false);
		}
	}

	private void OnEnded()
	{
		if (_shutDown) return;
		_posMs = 0;
		SaveCurrent(true);

		switch (Repeat)
		{
			case RepeatMode.One:
				LoadIndex(_index);
				return;
			case RepeatMode.All:
				LoadIndex(_index + 1 >= _session.Queue.Count ? 0 : _index + 1);
				return;
		}

		if (Shuffle && _session.Queue.Count > 1)
		{
			LoadIndex(NextIndex());
		}
		else if (_index + 1 < _session.Queue.Count)
		{
			LoadIndex(_index + 1);
		}
		else
		{
			IsPlaying = false;
			ShowControls = true;
		}
	}

	private void SaveCurrent(bool completed)
	{
		if (_current is null || _current.IsExternal || !_settings.RememberPosition) return;
		var pos = completed ? 0 : _posMs;
		if (!completed && _lengthMs > 0 && pos > _lengthMs - 5000) pos = 0;
		if (_current.MediaStoreId < 0)
			_ = _vault.SavePositionAsync((int)-_current.MediaStoreId, pos);
		else
			_ = _library.SavePositionAsync(MediaKind.Video, _current.MediaStoreId, pos);
	}

	[RelayCommand]
	private void TogglePlayPause()
	{
		if (_mp is null) return;
		if (_mp.IsPlaying) _mp.SetPause(true);
		else _mp.Play();
		ScheduleHide();
	}

	[RelayCommand]
	private void Next()
	{
		if (_session.Queue.Count == 0) return;
		LoadIndex(NextIndex());
	}

	private static readonly Random Rng = new();

	private int NextIndex()
	{
		var n = _session.Queue.Count;
		if (Shuffle && n > 1)
		{
			var r = Rng.Next(n - 1);
			return r >= _index ? r + 1 : r;
		}
		return _index + 1 >= n ? 0 : _index + 1;
	}

	[RelayCommand]
	private void Previous()
	{
		if (_session.Queue.Count == 0) return;
		if (_posMs > 4000) { SeekTo(0); return; }
		LoadIndex(_index - 1 < 0 ? _session.Queue.Count - 1 : _index - 1);
	}

	[RelayCommand] private void SeekBack() => SeekBy(-10);
	[RelayCommand] private void SeekForward() => SeekBy(10);

	public void SeekBy(int seconds)
	{
		if (_mp is null) return;
		var target = Math.Clamp(_posMs + seconds * 1000L, 0, _lengthMs > 0 ? _lengthMs : long.MaxValue);
		SeekTo(target);
		ShowHudFor(seconds < 0 ? "replay" : "forward", Loc.F("{0}{1} সেকেন্ড", (seconds > 0 ? "+" : ""), seconds), null);
	}

	private void SeekTo(long ms)
	{
		if (_mp is null) return;
		_mp.Time = ms;
		_posMs = ms;
		PositionText = FormatTime(ms);
		if (_lengthMs > 0) Progress = Math.Clamp((double)ms / _lengthMs, 0, 1);
	}

	private bool _exiting;

	public event Action? Exiting;

	public async Task ExitAsync()
	{
		if (_exiting) return;
		_exiting = true;
		Exiting?.Invoke();
		await Task.Delay(30);
		Shutdown();
		await Task.Delay(150);
		try { await Shell.Current.GoToAsync(".."); }
		catch { }
	}

	[RelayCommand]
	private Task BackAsync() => ExitAsync();

	public bool HandleBack()
	{
		if (ActiveSheet != PlayerSheet.None) { ActiveSheet = PlayerSheet.None; ScheduleHide(); return true; }
		if (IsLocked) { PingLockIcon(); return true; }
		return false;
	}

	public void ToggleControls()
	{
		ShowControls = !ShowControls;
		if (ShowControls) ScheduleHide();
	}

	private void ScheduleHide()
	{
		_hideCts?.Cancel();
		if (!IsPlaying || ActiveSheet != PlayerSheet.None) return;
		var cts = new CancellationTokenSource();
		_hideCts = cts;
		_ = HideLaterAsync(cts.Token);
	}

	private async Task HideLaterAsync(CancellationToken token)
	{
		try
		{
			await Task.Delay(Math.Max(1, _settings.ControlHideSeconds) * 1000, token);
			ShowControls = false;
		}
		catch (OperationCanceledException) { }
	}

	[RelayCommand]
	private void ToggleLock()
	{
		IsLocked = true;
		ShowControls = false;
		PingLockIcon();
		ShowHudFor("vault", Loc.T("লক করা হয়েছে"), null);
	}

	[RelayCommand]
	private void Unlock()
	{
		IsLocked = false;
		ShowLockIcon = false;
		ShowControls = true;
		ScheduleHide();
		ShowHudFor("unlock", Loc.T("আনলক হয়েছে"), null);
	}

	public void PingLockIcon()
	{
		ShowLockIcon = true;
		_lockCts?.Cancel();
		var cts = new CancellationTokenSource();
		_lockCts = cts;
		_ = HideLockLaterAsync(cts.Token);
	}

	private async Task HideLockLaterAsync(CancellationToken token)
	{
		try
		{
			await Task.Delay(2500, token);
			ShowLockIcon = false;
		}
		catch (OperationCanceledException) { }
	}

	private int _rotation;

	[RelayCommand]
	private void CycleRotation()
	{
		_rotation = (_rotation + 1) % 3;
		var (mode, text) = _rotation switch
		{
			1 => (1, Loc.T("ল্যান্ডস্কেপ")),
			2 => (2, Loc.T("পোর্ট্রেট")),
			_ => (0, Loc.T("অটো রোটেশন"))
		};
		PlayerPlatform.SetOrientation(mode);
		ShowHudFor("rotate", text, null);
		ScheduleHide();
	}

	[RelayCommand]
	private void EnterPip()
	{
		if (!PlayerPlatform.EnterPip())
			Toaster.Show(Loc.T("এই ফোনে PiP চালু করা যায়নি"));
	}

	public void OnAppStopped()
	{
		if (_mp is not { IsPlaying: true } || IsInPip) return;

		var engine = AudioEngine.Instance;
		if (_settings.BackgroundPlay && engine is not null && _current is { IsExternal: false } && !_session.IsVault)
		{
			var pos = _posMs;
			engine.PlayQueue(_session.Queue, _index, pos);
			_ = BackAsync();
			return;
		}

		_mp.SetPause(true);
	}

	private void ApplyDecoder(int mode)
	{
		if (mode == _decoder) return;
		_decoder = mode;
		if (_current is not null) _settings.SetVideoDecoder(VideoKey(_current), mode);
		OnPropertyChanged(nameof(DecoderLabel));
		OnPropertyChanged(nameof(CanBoost));
		OnPropertyChanged(nameof(CannotBoost));
		Select(DecoderChips, mode);

		var pos = _posMs;
		if (_current is not null && _mp is not null)
			LoadIndex(_index, pos > 1000 ? pos : null, countPlay: false);
		ShowHudFor("tune", Loc.F("ডিকোডার: {0}", DecoderLabel), null);
	}

	private void SetSpeed(int value)
	{
		Speed = value / 100f;
		ApplyRate(Speed);
		Select(SpeedChips, value);
		ShowHudFor("speed", SpeedText, null);
	}

	public void SetScreen(double w, double h)
	{
		if (w <= 0 || h <= 0) return;
		_screenW = w;
		_screenH = h;
		if (Aspect is AspectMode.Fill or AspectMode.Stretch) ApplyAspect();
	}

	private string ScreenRatio() => $"{(int)Math.Round(_screenW)}:{(int)Math.Round(_screenH)}";

	private void ApplyAspect()
	{
		if (_mp is null) return;
		try
		{
			_mp.AspectRatio = null;
			_mp.CropGeometry = null;
			switch (Aspect)
			{
				case AspectMode.Fill: _mp.CropGeometry = ScreenRatio(); break;
				case AspectMode.Stretch: _mp.AspectRatio = ScreenRatio(); break;
				case AspectMode.R16x9: _mp.AspectRatio = "16:9"; break;
				case AspectMode.R4x3: _mp.AspectRatio = "4:3"; break;
			}
		}
		catch { }
	}

	[RelayCommand]
	private void CycleAspect()
	{
		Aspect = (AspectMode)(((int)Aspect + 1) % 5);
		ShowHudFor("aspect", AspectChips[(int)Aspect].Label, null);
		ScheduleHide();
	}

	[RelayCommand]
	private void CycleRepeat()
	{
		Repeat = (RepeatMode)(((int)Repeat + 1) % 3);
		ShowHudFor(RepeatGlyph, Repeat switch { RepeatMode.One => Loc.T("একটি ভিডিও রিপিট"), RepeatMode.All => Loc.T("সব রিপিট"), _ => Loc.T("রিপিট বন্ধ") }, null);
		ScheduleHide();
	}

	[RelayCommand]
	private void CycleAb()
	{
		if (!MarkA.HasValue)
		{
			MarkA = _posMs;
			ShowHudFor("loop", Loc.T("A বিন্দু সেট হয়েছে"), null);
		}
		else if (!MarkB.HasValue)
		{
			if (_posMs <= MarkA.Value + 500)
			{
				ShowHudFor("loop", Loc.T("B বিন্দু A-এর পরে হতে হবে"), null);
			}
			else
			{
				MarkB = _posMs;
				ShowHudFor("loop", Loc.T("A-B লুপ চালু"), null);
			}
		}
		else
		{
			MarkA = null;
			MarkB = null;
			ShowHudFor("loop", Loc.T("A-B লুপ বন্ধ"), null);
		}
		ScheduleHide();
	}

	private void BuildMoreRows()
	{
		var rows = new List<ChipVm>();
		void Row(string label, string glyph, Action action)
		{
			rows.Add(new ChipVm(label, rows.Count, _ =>
			{
				action();
				if (ActiveSheet == PlayerSheet.More) { ActiveSheet = PlayerSheet.None; ScheduleHide(); }
			}) { Glyph = glyph });
		}

		Row("Playing Queue", "queue", OpenQueueSheet);
		Row("Aspect Ratio", "aspect", () => ActiveSheet = PlayerSheet.Aspect);
		Row("Bookmark", "bookmark", OpenBookmarks);
		Row("Cut", "cut", CutClip);
		Row("Information", "info", ShowInfo);
		Row("Share", "share", ShareCurrent);
		Row("Delete", "delete", () => _ = DeleteCurrentAsync());
		MoreRows = rows;
	}

	private void TakeScreenshot()
	{
		if (_mp is null || _current is null) { return; }
		var name = "Surf_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".png";
		var tmp = System.IO.Path.Combine(FileSystem.CacheDirectory, name);
		try
		{
			if (!_mp.TakeSnapshot(0, tmp, 0, 0))
			{
				Toaster.Show(Loc.T("স্ক্রিনশট নেওয়া যায়নি"));
				return;
			}
		}
		catch
		{
			Toaster.Show(Loc.T("স্ক্রিনশট নেওয়া যায়নি"));
			return;
		}

		_ = Task.Run(async () =>
		{
			for (var i = 0; i < 20; i++)
			{
				if (File.Exists(tmp) && new FileInfo(tmp).Length > 0) break;
				await Task.Delay(100);
			}
			var ok = SaveToGallery(tmp, name);
			try { File.Delete(tmp); } catch { }
			Toaster.Show(ok ? Loc.T("স্ক্রিনশট গ্যালারিতে সেভ হয়েছে") : Loc.T("স্ক্রিনশট সেভ করা যায়নি"));
		});
	}

	private static bool SaveToGallery(string file, string name)
	{
		try
		{
			if (!File.Exists(file)) return false;
			var ctx = Android.App.Application.Context;
			if (OperatingSystem.IsAndroidVersionAtLeast(29))
			{
				var values = new Android.Content.ContentValues();
				values.Put(Android.Provider.MediaStore.IMediaColumns.DisplayName, name);
				values.Put(Android.Provider.MediaStore.IMediaColumns.MimeType, "image/png");
				values.Put(Android.Provider.MediaStore.IMediaColumns.RelativePath, "Pictures/SurfPlayer");
				var uri = ctx.ContentResolver!.Insert(Android.Provider.MediaStore.Images.Media.ExternalContentUri!, values);
				if (uri is null) return false;
				using var outStream = ctx.ContentResolver.OpenOutputStream(uri);
				if (outStream is null) return false;
				using var input = File.OpenRead(file);
				input.CopyTo(outStream);
				return true;
			}
			else
			{
				var dir = System.IO.Path.Combine(
					Android.OS.Environment.GetExternalStoragePublicDirectory(Android.OS.Environment.DirectoryPictures)!.AbsolutePath,
					"SurfPlayer");
				Directory.CreateDirectory(dir);
				var dest = System.IO.Path.Combine(dir, name);
				File.Copy(file, dest, true);
				Android.Media.MediaScannerConnection.ScanFile(ctx, new[] { dest }, null, null);
				return true;
			}
		}
		catch
		{
			return false;
		}
	}

	[RelayCommand]
	private void NextFrame()
	{
		if (_mp is null) return;
		try { _mp.NextFrame(); } catch { }
		_hideCts?.Cancel();
	}

	[RelayCommand]
	private void PreviousFrame()
	{
		if (_mp is null) return;
		try
		{
			var fps = _mp.Fps > 1 ? _mp.Fps : 25f;
			var step = (long)Math.Max(1, Math.Round(1000.0 / fps));
			_mp.SetPause(true);
			var t = Math.Max(0, _mp.Time - step);
			_mp.Time = t;
			_posMs = t;
			PositionText = FormatTime(t);
		}
		catch { }
		_hideCts?.Cancel();
	}

	private void ToggleShuffle()
	{
		Shuffle = !Shuffle;
		_settings.SetBool("VideoShuffle", Shuffle);
		ShowHudFor("repeat", Shuffle ? Loc.T("শাফল চালু") : Loc.T("শাফল বন্ধ"), null);
	}

	private void ShowInfo()
	{
		if (_current is null) return;
		_ = Dialogs.InfoAsync(Loc.T("ভিডিও তথ্য"), MediaOpsService.Describe(new[] { _current }), Loc.T("ঠিক আছে"));
	}

	private void OpenQueueSheet()
	{
		QueueRows = _session.Queue
			.Select((m, i) => new ChipVm(m.Title, i, x => { LoadIndex(x); ActiveSheet = PlayerSheet.None; ScheduleHide(); })
			{ IsSelected = i == _index })
			.ToList();
		ActiveSheet = PlayerSheet.Queue;
	}

	private void ToggleNight()
	{
		NightMode = !NightMode;
		ShowHudFor("night", NightMode ? Loc.T("নাইট মোড চালু") : Loc.T("নাইট মোড বন্ধ"), null);
	}

	private void ShareCurrent()
	{
		if (_current is null) return;
		if (_session.IsVault) { Toaster.Show(Loc.T("ভল্টের ফাইল শেয়ার করা যায় না")); return; }
		if (_current.IsExternal) { Toaster.Show(Loc.T("এই ফাইল এখান থেকে শেয়ার করা যাবে না")); return; }
		MediaOpsService.Share(new[] { _current });
	}

	private void PlayAsAudio()
	{
		if (_session.Queue.Count == 0) return;
		var engine = AudioEngine.Instance;
		if (engine is null) return;
		engine.PlayQueue(_session.Queue, _index);
		_ = BackAsync();
	}

	private async Task DeleteCurrentAsync()
	{
		if (_current is null) return;
		if (_session.IsVault) { Toaster.Show(Loc.T("ভল্টের ভিডিও ভল্ট থেকে মুছুন")); return; }
		if (_current.IsExternal) { Toaster.Show(Loc.T("এই ফাইল এখান থেকে মোছা যাবে না")); return; }

		if (await _bin.AskAndDeleteAsync(new[] { _current }, $"“{_current.Title}”") == DeleteOutcome.Done)
			await BackAsync();
	}

	private void StartSleep(int minutes)
	{
		_sleepCts?.Cancel();
		Select(SleepChips, minutes);
		ActiveSheet = PlayerSheet.None;
		if (minutes == 0)
		{
			Toaster.Show(Loc.T("স্লিপ টাইমার বন্ধ"));
			return;
		}

		var cts = new CancellationTokenSource();
		_sleepCts = cts;
		Toaster.Show(Loc.F("{0} মিনিট পরে বন্ধ হবে", minutes));
		_ = SleepAsync(minutes, cts.Token);
	}

	private async Task SleepAsync(int minutes, CancellationToken token)
	{
		try
		{
			await Task.Delay(TimeSpan.FromMinutes(minutes), token);
			_mp?.SetPause(true);
			ShowControls = true;
			ShowHudFor("timer", Loc.T("স্লিপ টাইমার: বন্ধ হয়েছে"), null);
		}
		catch (OperationCanceledException) { }
	}

	public void BeginBoost()
	{
		if (_mp is null || _boosting || IsLocked) return;
		_boosting = true;
		_preBoostSpeed = Speed;
		ApplyRate(2f);
		ShowHudFor("speed", Loc.T("২x গতি"), null);
	}

	public void EndBoost()
	{
		if (!_boosting) return;
		_boosting = false;
		ApplyRate(_preBoostSpeed);
	}

	[RelayCommand]
	private void OpenSpeed() { ActiveSheet = PlayerSheet.Speed; _hideCts?.Cancel(); }

	[RelayCommand]
	private void OpenAudio() { RefreshTracks(); ActiveSheet = PlayerSheet.Audio; _hideCts?.Cancel(); }

	[RelayCommand]
	private void OpenSubtitle() { RefreshTracks(); BuildSubtitleStyleChips(); ActiveSheet = PlayerSheet.Subtitle; _hideCts?.Cancel(); }

	[RelayCommand]
	private void OpenMore() { ActiveSheet = PlayerSheet.More; _hideCts?.Cancel(); }

	[RelayCommand]
	private void CloseSheet() { ActiveSheet = PlayerSheet.None; ScheduleHide(); }

	[ObservableProperty] private IReadOnlyList<ChipVm> _subPositionChips = Array.Empty<ChipVm>();
	[ObservableProperty] private IReadOnlyList<ChipVm> _subBackgroundChips = Array.Empty<ChipVm>();

	private string? _externalSubtitle;
	private (int Spu, int Audio, bool Paused)? _afterReload;

	private void BuildSubtitleStyleChips()
	{
		var positions = new[] { "Bottom", "Raised", "High" };
		var backgrounds = new[] { "None", "Shaded", "Black" };
		SubPositionChips = MakeGroup(new[] { 0, 1, 2 }, v => positions[v], _settings.SubtitlePosition, v =>
		{
			if (_settings.SubtitlePosition == v) return;
			_settings.SubtitlePosition = v;
			ReloadPlayer();
		});
		SubBackgroundChips = MakeGroup(new[] { 0, 1, 2 }, v => backgrounds[v], _settings.SubtitleBackground, v =>
		{
			if (_settings.SubtitleBackground == v) return;
			_settings.SubtitleBackground = v;
			ReloadPlayer();
		});
	}

	private void ReloadPlayer()
	{
		if (_mp is null || _current is null || _shutDown) return;

		var position = _posMs;
		var external = _externalSubtitle;
		MediaPlayer? oldPlayer;
		Media? oldMedia;
		try
		{
			var restore = (_mp.Spu, _mp.AudioTrack, !IsPlaying);
			SwapPlayer(out oldPlayer, out oldMedia);
			LoadIndex(_index, position, countPlay: false);
			_externalSubtitle = external;
			_afterReload = restore;
		}
		catch (Exception ex)
		{
			Toaster.Show("Could not apply the change: " + ex.Message);
			return;
		}

		DisposeLater(oldPlayer, oldMedia);
	}

	private async Task RestoreAfterReloadAsync((int Spu, int Audio, bool Paused) state)
	{
		var player = _mp;
		if (player is null) return;
		if (_externalSubtitle is not null) player.AddSlave(MediaSlaveType.Subtitle, _externalSubtitle, true);
		await Task.Delay(600);
		if (_shutDown || !ReferenceEquals(player, _mp)) return;
		if (_externalSubtitle is null) player.SetSpu(state.Spu);
		player.SetAudioTrack(state.Audio);
		player.SetSpuDelay(SubDelayMs * 1000L);
		player.SetAudioDelay(AudioDelayMs * 1000L);
		if (state.Paused) player.SetPause(true);
	}

	private static string TrackName(int id, string? name) =>
		id == -1 ? Loc.T("বন্ধ") : string.IsNullOrWhiteSpace(name) ? Loc.F("ট্র্যাক {0}", id) : name!;

	private void RefreshTracks()
	{
		if (_mp is null) return;
		try
		{
			var audio = _mp.AudioTrackDescription ?? Array.Empty<TrackDescription>();
			var currentAudio = _mp.AudioTrack;
			AudioTracks = audio
				.Where(t => t.Id != -1)
				.Select(t => new ChipVm(TrackName(t.Id, t.Name), t.Id, SelectAudio) { IsSelected = t.Id == currentAudio })
				.ToList();
			((List<ChipVm>)AudioTracks).Add(new ChipVm("Disable", -1, SelectAudio) { IsSelected = currentAudio == -1 });

			var subs = _mp.SpuDescription ?? Array.Empty<TrackDescription>();
			var currentSub = _mp.Spu;
			var list = subs
				.Where(t => t.Id != -1)
				.Select(t => new ChipVm(TrackName(t.Id, t.Name), t.Id, SelectSubtitle) { IsSelected = t.Id == currentSub })
				.ToList();
			SubTracks = list;
		}
		catch { }
	}

	private void SelectAudio(int id)
	{
		_mp?.SetAudioTrack(id);
		foreach (var c in AudioTracks) c.IsSelected = c.Value == id;
	}

	private void SelectSubtitle(int id)
	{
		if (_mp is not null && _mp.Spu == id) id = -1;
		_mp?.SetSpu(id);
		foreach (var c in SubTracks) c.IsSelected = c.Value == id;
	}

	[RelayCommand]
	private async Task AddSubtitleFileAsync()
	{
		try
		{
			var result = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = Loc.T("সাবটাইটেল ফাইল বেছে নিন") });
			if (result is null || _mp is null) return;
			var uri = new Uri(result.FullPath).AbsoluteUri;
			if (_mp.AddSlave(MediaSlaveType.Subtitle, uri, true))
			{
				_externalSubtitle = uri;
				ShowHudFor("subtitles", Loc.T("সাবটাইটেল যোগ হয়েছে"), null);
				await Task.Delay(600);
				RefreshTracks();
			}
			else
			{
				Toaster.Show(Loc.T("সাবটাইটেল যোগ করা যায়নি"));
			}
		}
		catch (Exception ex)
		{
			Toaster.Show(Loc.T("ফাইল বেছে নেওয়া যায়নি: ") + ex.Message);
		}
	}

	[RelayCommand] private void AudioDelayMinus() => AudioDelayMs -= 100;
	[RelayCommand] private void AudioDelayPlus() => AudioDelayMs += 100;
	[RelayCommand] private void SubDelayMinus() => SubDelayMs -= 100;
	[RelayCommand] private void SubDelayPlus() => SubDelayMs += 100;

	private void SetEqualizer(int index)
	{
		var (name, gains) = EqualizerStore.Presets[index];
		_eqStore.Apply(name, gains);
		ApplyEq();
		Select(EqChips, index);
	}

	private void ApplyEq()
	{
		if (_mp is null) return;
		try
		{
			var eq = new Equalizer();
			var st = _eqStore.State;
			if (st.Enabled)
			{
				eq.SetPreamp((float)st.Preamp);
				for (var i = 0; i < 10; i++) eq.SetAmp((float)st.Bands[i], (uint)i);
			}
			_mp.SetEqualizer(eq);
			var old = _eq;
			_eq = eq;
			old?.Dispose();
		}
		catch { }
	}

	public void BeginSeek()
	{
		IsSeeking = true;
		_hideCts?.Cancel();
	}

	public void PreviewSeek(double value)
	{
		if (!IsSeeking) return;
		PositionText = FormatTime((long)(value * _lengthMs));
		if (_current is null || _lengthMs <= 0) return;
		var frames = _frames ??= new FramePreview(_current);
		frames.Request((long)(value * _lengthMs), image =>
		{
			if (IsSeeking && ReferenceEquals(frames, _frames)) SeekPreview = image;
		});
	}

	public void CommitSeek(double value)
	{
		if (_lengthMs > 0) SeekTo((long)(value * _lengthMs));
		IsSeeking = false;
		SeekPreview = null;
		ScheduleHide();
	}

	public void BeginGesture()
	{
		_gestureMode = 0;
		_gestureActive = true;
	}

	public void UpdateGesture(bool leftHalf, double totalX, double totalY, double width, double height)
	{
		if (!_gestureActive || _mp is null || width <= 0 || height <= 0) return;

		if (_gestureMode == 0)
		{
			if (Math.Abs(totalX) < 14 && Math.Abs(totalY) < 14) return;

			if (Math.Abs(totalX) > Math.Abs(totalY))
			{
				if (!_settings.GestureSeek) { _gestureActive = false; return; }
				_gestureMode = 1;
				_gestureStartMs = _posMs;
				IsSeeking = true;
			}
			else if (leftHalf)
			{
				if (!_settings.GestureBrightness) { _gestureActive = false; return; }
				_gestureMode = 2;
				_gestureStartValue = PlayerPlatform.GetBrightness();
			}
			else
			{
				if (!_settings.GestureVolume) { _gestureActive = false; return; }
				_gestureMode = 3;
				_gestureStartValue = PlayerPlatform.GetVolume() + (_decoder == 2 ? (float)(BoostPercent - 100) / 100f : 0f);
			}
		}

		switch (_gestureMode)
		{
			case 1:
			{
				var span = _lengthMs > 0 ? Math.Min(_lengthMs, 180_000) : 120_000;
				var delta = (long)(totalX / width * span);
				_gestureTargetMs = Math.Clamp(_gestureStartMs + delta, 0, _lengthMs > 0 ? _lengthMs : long.MaxValue);
				var diff = (_gestureTargetMs - _gestureStartMs) / 1000;
				ShowHudFor(diff >= 0 ? "forward" : "replay",
					$"{FormatTime(_gestureTargetMs)}  ({(diff >= 0 ? "+" : "-")}{Math.Abs(diff)}s)", null);
				break;
			}
			case 2:
			{
				var v = Math.Clamp(_gestureStartValue + (float)(-totalY / height * 1.3), 0.02f, 1f);
				PlayerPlatform.SetBrightness(v);
				ShowHudFor("brightness", $"{(int)Math.Round(v * 100)}%", v);
				break;
			}
			case 3:
			{
				var top = _decoder == 2 ? 2f : 1f;
				var v = Math.Clamp(_gestureStartValue + (float)(-totalY / height * 1.3), 0f, top);
				PlayerPlatform.SetVolume(Math.Min(v, 1f));
				if (_decoder == 2) BoostPercent = 100 + Math.Max(0f, v - 1f) * 100;
				ShowHudFor("volume", $"{(int)Math.Round(v * 100)}%", v / top);
				break;
			}
		}
	}

	public void EndGesture()
	{
		if (_gestureMode == 1)
		{
			SeekTo(_gestureTargetMs);
			IsSeeking = false;
		}
		_gestureMode = 0;
		_gestureActive = false;
	}

	private void ShowHudFor(string glyph, string text, double? value)
	{
		HudGlyph = glyph;
		HudText = text;
		HudHasBar = value.HasValue;
		HudValue = value ?? 0;
		ShowHud = true;

		_hudCts?.Cancel();
		var cts = new CancellationTokenSource();
		_hudCts = cts;
		_ = HideHudLaterAsync(cts.Token);
	}

	private async Task HideHudLaterAsync(CancellationToken token)
	{
		try
		{
			await Task.Delay(900, token);
			ShowHud = false;
		}
		catch (OperationCanceledException) { }
	}

	public void Shutdown()
	{
		if (_shutDown) return;
		_shutDown = true;

		_hideCts?.Cancel();
		_hudCts?.Cancel();
		_lockCts?.Cancel();
		_sleepCts?.Cancel();

		SaveCurrent(false);

		Player = null;

		var mp = _mp;
		var media = _media;
		var eq = _eq;
		_mp = null;
		_libVlc = null;
		ClearFrames();
		_media = null;
		_eq = null;

		PlayerPlatform.ExitPlayerMode();

		Task.Run(() =>
		{
			try
			{
				mp?.Stop();
				mp?.Dispose();
				media?.Dispose();
				eq?.Dispose();
			}
			catch { }
		});
	}

	private static IReadOnlyList<ChipVm> MakeGroup(int[] values, Func<int, string> label, int selected, Action<int> onTap)
	{
		var list = new List<ChipVm>();
		foreach (var v in values)
		{
			var value = v;
			list.Add(new ChipVm(label(value), value, x =>
			{
				onTap(x);
				Select(list, x);
			}));
		}
		Select(list, selected);
		return list;
	}

	private static void Select(IEnumerable<ChipVm> chips, int value)
	{
		foreach (var c in chips) c.IsSelected = c.Value == value;
	}

	public static string FormatTime(long ms)
	{
		if (ms < 0) ms = 0;
		var t = TimeSpan.FromMilliseconds(ms);
		return t.TotalHours >= 1
			? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}"
			: $"{t.Minutes}:{t.Seconds:00}";
	}
}
