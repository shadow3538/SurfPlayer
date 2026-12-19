using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LibVLCSharp.Shared;
using LibVLCSharp.Shared.Structures;
using SurfPlayer.Models;
using SurfPlayer.Services;

namespace SurfPlayer.ViewModels;

public partial class PlayerViewModel
{
	[ObservableProperty] private bool _showDecoderDialog;
	[ObservableProperty] private bool _showResumeToast;
	[ObservableProperty] private bool _subSettingsOpen;
	[ObservableProperty] private string _stereoModeText = "Stereo";
	[ObservableProperty] private string _outputDeviceText = "";
	[ObservableProperty] private IReadOnlyList<ChipVm> _bookmarkRows = Array.Empty<ChipVm>();
	[ObservableProperty] private IReadOnlyList<ShortcutVm> _compactShortcuts = Array.Empty<ShortcutVm>();
	[ObservableProperty] private IReadOnlyList<ShortcutVm> _expandedShortcuts = Array.Empty<ShortcutVm>();
	[ObservableProperty] private IReadOnlyList<ShortcutVm> _checklistShortcuts = Array.Empty<ShortcutVm>();
	[ObservableProperty] [NotifyPropertyChangedFor(nameof(ShortcutsCollapsed))] private bool _shortcutsExpanded;
	[ObservableProperty] private bool _shortcutsVisible = true;
	[ObservableProperty] [NotifyPropertyChangedFor(nameof(IsEqTabEffect), nameof(IsEqTabBands))] private int _eqTab = 1;
	[ObservableProperty] private bool _videoDisplay = true;

	public event Action? SurfaceNudge;
	public event Action? EqVisualChanged;

	private CancellationTokenSource? _toastCts;
	private Dictionary<string, ShortcutVm> _shortcuts = new();
	private bool _muted;
	private int _stereo;
	private int _videoTrackBefore;
	private bool _boostApplied;
	private bool _nudgePending;
	private float _wantedRate = 1f;
	private int _rateBusy;

	public bool ShortcutsCollapsed => !ShortcutsExpanded;
	public bool IsEqTabEffect => EqTab == 0;
	public bool IsEqTabBands => EqTab == 1;
	public bool IsEqualizerSheet => ActiveSheet == PlayerSheet.Equalizer;
	public bool IsBookmarksSheet => ActiveSheet == PlayerSheet.Bookmarks;
	public bool ShowPanel => HasSheet && ActiveSheet != PlayerSheet.Speed;
	public bool ShowSpeedCard => HasSheet && ActiveSheet == PlayerSheet.Speed;
	public bool IsListSheet => ActiveSheet is PlayerSheet.Sleep or PlayerSheet.Aspect or PlayerSheet.Queue or PlayerSheet.Bookmarks;
	public bool CanBoost => _decoder == 2;
	public bool CannotBoost => _decoder != 2;
	public string SpeedDisplay => $"{Speed:0.00}x";

	public bool EqEnabled
	{
		get => _eqStore.State.Enabled;
		set
		{
			if (_eqStore.State.Enabled == value) return;
			_eqStore.SetEnabled(value);
			ApplyEq();
			OnPropertyChanged();
			EqVisualChanged?.Invoke();
		}
	}

	public double[] EqBars
	{
		get
		{
			var bands = _eqStore.State.Bands;
			var bars = new double[5];
			for (var i = 0; i < 5; i++) bars[i] = Math.Round((bands[2 * i] + bands[2 * i + 1]) / 2 * 2) / 2;
			return bars;
		}
	}

	private static string VideoKey(MediaItem item) => item.IsExternal ? "x" + item.ExternalUri : "v" + item.MediaStoreId;

	private int DecoderFor(MediaItem item) => _settings.GetVideoDecoder(VideoKey(item));

	partial void OnShortcutsVisibleChanged(bool value) => _settings.ShortcutsVisible = value;
	partial void OnNightModeChanged(bool value) => RefreshShortcutStates();
	partial void OnShuffleChanged(bool value) => RefreshShortcutStates();

	partial void OnVideoDisplayChanged(bool value)
	{
		if (_mp is null) return;
		try
		{
			if (!value)
			{
				_videoTrackBefore = _mp.VideoTrack;
				_mp.SetVideoTrack(-1);
				return;
			}

			var wanted = _videoTrackBefore;
			if (wanted < 0)
				foreach (var track in _mp.VideoTrackDescription ?? Array.Empty<TrackDescription>())
					if (track.Id >= 0) { wanted = track.Id; break; }
			_mp.SetVideoTrack(wanted);
		}
		catch { }
	}

	[RelayCommand]
	private void OpenDecoderDialog()
	{
		Select(DecoderChips, _decoder);
		ShowDecoderDialog = true;
		_hideCts?.Cancel();
	}

	[RelayCommand]
	private void CloseDecoderDialog()
	{
		ShowDecoderDialog = false;
		ScheduleHide();
	}

	private void ApplyDecoderFromDialog(int mode)
	{
		ShowDecoderDialog = false;
		ApplyDecoder(mode);
		ScheduleHide();
	}

	private void ShowResume()
	{
		ShowResumeToast = true;
		_toastCts?.Cancel();
		var cts = new CancellationTokenSource();
		_toastCts = cts;
		_ = HideResumeAsync(cts.Token);
	}

	private async Task HideResumeAsync(CancellationToken token)
	{
		try
		{
			await Task.Delay(2000, token);
			ShowResumeToast = false;
		}
		catch (OperationCanceledException) { }
	}

	[RelayCommand]
	private void DismissResume()
	{
		_toastCts?.Cancel();
		ShowResumeToast = false;
	}

	[RelayCommand]
	private void StartOver()
	{
		_toastCts?.Cancel();
		ShowResumeToast = false;
		SeekTo(0);
	}

	private void ApplyRate(float rate)
	{
		_wantedRate = rate;
		if (Interlocked.Exchange(ref _rateBusy, 1) == 1) return;
		Task.Run(() =>
		{
			try
			{
				float last;
				do
				{
					last = _wantedRate;
					_mp?.SetRate(last);
				}
				while (Math.Abs(last - _wantedRate) > 0.0001f);
			}
			catch { }
			finally
			{
				Volatile.Write(ref _rateBusy, 0);
			}
		});
	}

	public void SetSpeedValue(double value)
	{
		var v = (float)Math.Clamp(Math.Round(value * 20) / 20, 0.25, 4.0);
		if (Math.Abs(v - Speed) < 0.001f) return;
		Speed = v;
		ApplyRate(v);
		Select(SpeedChips, (int)Math.Round(v * 100));
	}

	[RelayCommand] private void SpeedDown() => SetSpeedValue(Speed - 0.05);
	[RelayCommand] private void SpeedUp() => SetSpeedValue(Speed + 0.05);
	[RelayCommand] private void SpeedReset() => SetSpeedValue(1);

	[RelayCommand]
	private async Task EditSpeedAsync()
	{
		var text = await Shell.Current.DisplayPromptAsync("Playback speed", "Between 0.25 and 4.0", "OK", "Cancel",
			initialValue: Speed.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), keyboard: Keyboard.Numeric);
		if (double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value))
			SetSpeedValue(value);
	}

	private void BuildShortcuts()
	{
		ShortcutVm Make(string id, string label, string glyph, Action action) => new(id, label, glyph, action);

		_shortcuts = new Dictionary<string, ShortcutVm>
		{
			["night"] = Make("night", "Night Mode", "night", ToggleNight),
			["custom"] = Make("custom", "Customise Items", "edit", OpenMore),
			["shuffle"] = Make("shuffle", "Shuffle", "shuffle", ToggleShuffle),
			["loop"] = Make("loop", "Loop", "repeat", CycleRepeat),
			["mute"] = Make("mute", "Mute", "mute", ToggleMute),
			["sleep"] = Make("sleep", "Sleep Timer", "timer", () => ActiveSheet = PlayerSheet.Sleep),
			["ab"] = Make("ab", "A - B Repeat", "ab", CycleAb),
			["effect"] = Make("effect", "Audio Effect", "wave", () => OpenEqualizer(0)),
			["eq"] = Make("eq", "Equalizer", "equalizer", () => OpenEqualizer(1)),
			["speed"] = Make("speed", "Speed", "speed", OpenSpeed),
			["shot"] = Make("shot", "Screenshot", "camera", TakeScreenshot),
			["bg"] = Make("bg", "Background Play", "headphones", PlayAsAudio),
			["rotate"] = Make("rotate", "Screen Rotation", "rotate", CycleRotation),
			["mirror"] = Make("mirror", "Mirror Mode", "mirror", CycleFlip)
		};

		var saved = _settings.ShortcutIds;
		var enabled = saved.Length == 0 ? null : new HashSet<string>(saved.Split(','));
		foreach (var item in _shortcuts.Values)
		{
			item.IsEnabled = enabled is null || enabled.Contains(item.Id);
			item.EnabledChanged = _ => SaveShortcuts();
		}

		ChecklistShortcuts = Pick("rotate", "speed", "bg", "loop", "mute", "shuffle", "eq", "effect", "sleep", "ab", "night", "custom", "shot", "mirror");
		ShortcutsVisible = _settings.ShortcutsVisible;
		RebuildShortcutRows();
		RefreshShortcutStates();
	}

	private List<ShortcutVm> Pick(params string[] ids) => ids.Select(id => _shortcuts[id]).ToList();

	private void SaveShortcuts()
	{
		_settings.ShortcutIds = string.Join(',', _shortcuts.Values.Where(s => s.IsEnabled).Select(s => s.Id));
		RebuildShortcutRows();
	}

	private void RebuildShortcutRows()
	{
		ExpandedShortcuts = Pick("night", "custom", "shuffle", "loop", "mute", "sleep", "ab", "effect", "eq", "speed", "shot", "bg", "rotate", "mirror")
			.Where(s => s.IsEnabled).ToList();
		CompactShortcuts = Pick("eq", "speed", "shot", "bg", "rotate", "night", "mute", "loop", "shuffle", "sleep", "ab", "effect", "mirror", "custom")
			.Where(s => s.IsEnabled).Take(5).ToList();
	}

	private void RefreshShortcutStates()
	{
		if (_shortcuts.Count == 0) return;
		_shortcuts["night"].IsActive = NightMode;
		_shortcuts["shuffle"].IsActive = Shuffle;
		_shortcuts["loop"].IsActive = Repeat != RepeatMode.Off;
		_shortcuts["mute"].IsActive = _muted;
		_shortcuts["ab"].IsActive = MarkA.HasValue;
		_shortcuts["mirror"].IsActive = _flip != 0;
		_shortcuts["speed"].Text = Speed.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "X";
		_shortcuts["speed"].IsActive = Math.Abs(Speed - 1f) > 0.001f;
	}

	[RelayCommand]
	private void ToggleShortcutRow() => ShortcutsExpanded = !ShortcutsExpanded;

	private void ToggleMute()
	{
		_muted = !_muted;
		if (_mp is not null) _mp.Mute = _muted;
		RefreshShortcutStates();
		ShowHudFor(_muted ? "mute" : "volume", _muted ? "Muted" : "Sound on", null);
	}

	private void OpenEqualizer(int tab)
	{
		EqTab = tab;
		OutputDeviceText = DescribeOutput();
		ActiveSheet = PlayerSheet.Equalizer;
		_hideCts?.Cancel();
		OnPropertyChanged(nameof(EqEnabled));
		EqVisualChanged?.Invoke();
	}

	[RelayCommand] private void ShowEffectTab() => EqTab = 0;
	[RelayCommand] private void ShowBandsTab() => EqTab = 1;

	public void SetEqBar(int bar, double db)
	{
		var bands = _eqStore.State.Bands;
		if (!_eqStore.State.Enabled)
		{
			_eqStore.SetEnabled(true);
			OnPropertyChanged(nameof(EqEnabled));
		}
		if (Math.Abs(bands[2 * bar] - db) < 0.01 && Math.Abs(bands[2 * bar + 1] - db) < 0.01) return;

		_eqStore.SetBand(2 * bar, db);
		_eqStore.SetBand(2 * bar + 1, db);
		ApplyEq();
		Select(EqChips, -1);
		EqVisualChanged?.Invoke();
	}

	private static string DescribeOutput()
	{
		try
		{
			var manager = Android.App.Application.Context.GetSystemService(Android.Content.Context.AudioService) as Android.Media.AudioManager;
			var devices = manager?.GetDevices(Android.Media.GetDevicesTargets.Outputs) ?? Array.Empty<Android.Media.AudioDeviceInfo>();
			foreach (var device in devices)
			{
				var name = device.ProductNameFormatted?.ToString() ?? "";
				switch (device.Type)
				{
					case Android.Media.AudioDeviceType.BluetoothA2dp: return "Bluetooth - " + name;
					case Android.Media.AudioDeviceType.WiredHeadphones:
					case Android.Media.AudioDeviceType.WiredHeadset:
					case Android.Media.AudioDeviceType.UsbHeadset: return "Headphones";
				}
			}
		}
		catch { }
		return "Phone speaker";
	}

	[RelayCommand]
	private void CycleStereo()
	{
		_stereo = (_stereo + 1) % 4;
		var (mode, text) = _stereo switch
		{
			1 => (AudioOutputChannel.RStereo, "Reverse stereo"),
			2 => (AudioOutputChannel.Left, "Left only"),
			3 => (AudioOutputChannel.Right, "Right only"),
			_ => (AudioOutputChannel.Stereo, "Stereo")
		};
		_mp?.SetChannel(mode);
		StereoModeText = text;
	}

	[RelayCommand]
	private async Task AddAudioFileAsync()
	{
		try
		{
			var result = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Choose an audio file" });
			if (result is null || _mp is null) return;
			var uri = new Uri(result.FullPath).AbsoluteUri;
			if (!_mp.AddSlave(MediaSlaveType.Audio, uri, true))
			{
				Toaster.Show("Could not add the audio file");
				return;
			}
			await Task.Delay(600);
			RefreshTracks();
		}
		catch (Exception ex)
		{
			Toaster.Show("Could not choose the file: " + ex.Message);
		}
	}

	[RelayCommand] private void ToggleSubSettings() => SubSettingsOpen = !SubSettingsOpen;

	private string BookmarkKey => "bm_" + SettingsService.Hash(_current is null ? "" : VideoKey(_current));

	private List<long> ReadBookmarks() =>
		Preferences.Get(BookmarkKey, "").Split(',', StringSplitOptions.RemoveEmptyEntries)
			.Select(t => long.TryParse(t, out var v) ? v : -1).Where(v => v >= 0).OrderBy(v => v).ToList();

	private void WriteBookmarks(List<long> list)
	{
		if (list.Count == 0) Preferences.Remove(BookmarkKey);
		else Preferences.Set(BookmarkKey, string.Join(',', list));
	}

	private void OpenBookmarks()
	{
		BuildBookmarkRows();
		ActiveSheet = PlayerSheet.Bookmarks;
	}

	private void BuildBookmarkRows()
	{
		var list = ReadBookmarks();
		var rows = new List<ChipVm>
		{
			new($"Add bookmark at {FormatTime(_posMs)}", -1, _ =>
			{
				if (!list.Contains(_posMs)) list.Add(_posMs);
				WriteBookmarks(list.OrderBy(v => v).ToList());
				Toaster.Show("Bookmark added");
				BuildBookmarkRows();
			}) { Glyph = "plus" }
		};
		for (var i = 0; i < list.Count; i++)
		{
			var at = list[i];
			rows.Add(new ChipVm(FormatTime(at), i, _ =>
			{
				SeekTo(at);
				ActiveSheet = PlayerSheet.None;
				ScheduleHide();
			}) { Glyph = "bookmark" });
		}
		if (list.Count > 0)
			rows.Add(new ChipVm("Clear all bookmarks", -2, _ =>
			{
				WriteBookmarks(new List<long>());
				BuildBookmarkRows();
			}) { Glyph = "delete" });
		BookmarkRows = rows;
	}

	private void CutClip()
	{
		if (MarkA.HasValue && MarkB.HasValue) SaveClipCommand.Execute(null);
		else Toaster.Show("Set points A and B with the A - B shortcut first");
	}

	public void OnAppResumed()
	{
		if (_mp is null || _shutDown || IsInPip || _decoder == 3) return;
		_ = RefreshSurfaceAsync();
	}

	private async Task RefreshSurfaceAsync()
	{
		var player = _mp;
		Player = null;
		await Task.Delay(80);
		if (_shutDown || !ReferenceEquals(player, _mp)) return;
		Player = player;
		await Task.Delay(150);
		SurfaceNudge?.Invoke();
	}

	private void SwapPlayer(out MediaPlayer? oldPlayer, out Media? oldMedia)
	{
		oldPlayer = _mp;
		oldMedia = _media;
		oldPlayer?.SetPause(true);
		_mediaId++;

		var lib = VlcHost.Get(VlcHost.BuildOptions(_settings, _flip, _decoder == 2));
		var player = new MediaPlayer(lib);
		Player = null;
		_libVlc = lib;
		_mp = player;
		_media = null;
		_boostApplied = _decoder == 2;
		HookEvents(player);
		ApplyEq();
		Player = player;
		_nudgePending = true;
	}

	private static void DisposeLater(MediaPlayer? player, Media? media) => Task.Run(() =>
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
