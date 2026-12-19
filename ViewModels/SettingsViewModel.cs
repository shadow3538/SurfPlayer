using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SurfPlayer.Models;
using SurfPlayer.Services;

namespace SurfPlayer.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
	private readonly SettingsService _settings;
	private readonly DatabaseService _db;
	private readonly PlayerStyles _styles;

	public IReadOnlyList<ChipVm> ThemeChips { get; }
	public IReadOnlyList<ChipVm> DecoderChips { get; }
	public IReadOnlyList<ChipVm> SubSizeChips { get; }
	public IReadOnlyList<ChipVm> SubColorChips { get; }
	public IReadOnlyList<ChipVm> CrossfadeChips { get; }
	public IReadOnlyList<ChipVm> SubPositionChips { get; }
	public IReadOnlyList<ChipVm> SubBackgroundChips { get; }
	public IReadOnlyList<ChipVm> DoubleTapChips { get; }
	public IReadOnlyList<StyleTileVm> StyleTiles { get; }
	public IReadOnlyList<ChipVm> OrientationChips { get; }
	public IReadOnlyList<ChipVm> HideChips { get; }

	[ObservableProperty] private int _category;

	public bool IsMenu => Category == 0;
	public bool IsCat1 => Category == 1;
	public bool IsCat2 => Category == 2;
	public bool IsCat3 => Category == 3;
	public bool IsCat4 => Category == 4;

	partial void OnCategoryChanged(int value)
	{
		OnPropertyChanged(nameof(IsMenu));
		OnPropertyChanged(nameof(IsCat1));
		OnPropertyChanged(nameof(IsCat2));
		OnPropertyChanged(nameof(IsCat3));
		OnPropertyChanged(nameof(IsCat4));
	}

	[RelayCommand] private void OpenCategory(string? n) => Category = int.TryParse(n, out var i) ? i : 0;
	[RelayCommand] private void CloseCategory() => Category = 0;

	public bool HandleBack()
	{
		if (Category == 0) return false;
		Category = 0;
		return true;
	}

	[ObservableProperty] private int _themeIndex;
	[ObservableProperty] private bool _amoled;
	[ObservableProperty] private bool _gridLayout;
	[ObservableProperty] private bool _showHiddenFolders;
	[ObservableProperty] private bool _rememberPosition;
	[ObservableProperty] private bool _autoPip;
	[ObservableProperty] private bool _backgroundPlay;
	[ObservableProperty] private bool _showSeekButtons;
	[ObservableProperty] private bool _showPrevNext;
	[ObservableProperty] private bool _gestureBrightness;
	[ObservableProperty] private bool _gestureVolume;
	[ObservableProperty] private bool _gestureSeek;
	[ObservableProperty] private string _decoderHint = "";
	[ObservableProperty] private string _dbInfo = Loc.T("পরীক্ষা চলছে...");

	public string DeviceText { get; }
	public string VersionText { get; }

	public SettingsViewModel(SettingsService settings, DatabaseService db, PlayerStyles styles)
	{
		_settings = settings;
		_db = db;
		_styles = styles;

		_themeIndex = (int)settings.Theme;
		_amoled = settings.Amoled;
		_gridLayout = settings.GridLayout;
		_showHiddenFolders = settings.ShowHiddenFolders;
		_rememberPosition = settings.RememberPosition;
		_autoPip = settings.AutoPip;
		_backgroundPlay = settings.BackgroundPlay;
		_showSeekButtons = settings.ShowSeekButtons;
		_showPrevNext = settings.ShowPrevNextButtons;
		_gestureBrightness = settings.GestureBrightness;
		_gestureVolume = settings.GestureVolume;
		_gestureSeek = settings.GestureSeek;

		ThemeChips = MakeGroup(new[] { Loc.T("সিস্টেম"), Loc.T("লাইট"), Loc.T("ডার্ক") }, (int)settings.Theme, v => ThemeIndex = v);

		DecoderChips = MakeGroup(new[] { "HW", "HW+", "SW" }, settings.DecoderMode - 1, v =>
		{
			_settings.DecoderMode = v + 1;
			UpdateDecoderHint(v + 1);
		});
		UpdateDecoderHint(settings.DecoderMode);

		SubSizeChips = MakeGroup(new[] { Loc.T("ছোট"), Loc.T("মাঝারি"), Loc.T("বড়") }, settings.SubtitleSize, v => _settings.SubtitleSize = v);
		SubColorChips = MakeGroup(new[] { Loc.T("সাদা"), Loc.T("হলুদ") }, settings.SubtitleColor, v => _settings.SubtitleColor = v);
		CrossfadeChips = MakeGroup(new[] { "Off", "3 s", "6 s", "9 s" }, Preferences.Get("CrossfadeLevel", 0), v => Preferences.Set("CrossfadeLevel", v));
		SubPositionChips = MakeGroup(new[] { "Bottom", "Raised", "High" }, settings.SubtitlePosition, v => _settings.SubtitlePosition = v);
		SubBackgroundChips = MakeGroup(new[] { "None", "Shaded", "Black" }, settings.SubtitleBackground, v => _settings.SubtitleBackground = v);

		var seconds = new[] { 5, 10, 15, 30 };
		DoubleTapChips = MakeGroup(seconds.Select(s => $"{s} s").ToArray(),
			Math.Max(0, Array.IndexOf(seconds, settings.DoubleTapSeconds)), v => _settings.DoubleTapSeconds = seconds[v]);

		OrientationChips = MakeGroup(new[] { Loc.T("ভিডিও অনুযায়ী"), Loc.T("ল্যান্ডস্কেপ"), Loc.T("পোর্ট্রেট") },
			settings.DefaultOrientation, v => _settings.DefaultOrientation = v);

		var hide = new[] { 2, 4, 7, 10 };
		HideChips = MakeGroup(hide.Select(h => $"{h} s").ToArray(),
			Math.Max(0, Array.IndexOf(hide, settings.ControlHideSeconds)), v => _settings.ControlHideSeconds = hide[v]);

		StyleTiles = PlayerStyles.All.Select(st => new StyleTileVm(st, SelectStyle) { IsSelected = st.Id == _styles.CurrentId }).ToList();

		DeviceText =
			$"Android {Android.OS.Build.VERSION.Release} (API {(int)Android.OS.Build.VERSION.SdkInt})\n" +
			$"{DeviceInfo.Manufacturer} {DeviceInfo.Model}";
		VersionText = Loc.F("সংস্করণ {0} ({1})", AppInfo.VersionString, AppInfo.BuildString);
	}

	private void UpdateDecoderHint(int mode) => DecoderHint = mode switch
	{
		1 => Loc.T("HW: ফোনের হার্ডওয়্যার ডিকোডার। ব্যাটারি কম খায়, বেশিরভাগ ভিডিওতে ভালো।"),
		2 => "HW+: hardware decoder with automatic audio boost. The volume can go up to 200%.",
		_ => Loc.T("SW: সফটওয়্যার ডিকোডার। সবচেয়ে সামঞ্জস্যপূর্ণ, কিন্তু ভারী ভিডিওতে ধীর ও বেশি ব্যাটারি খায়।")
	};

	private static IReadOnlyList<ChipVm> MakeGroup(string[] labels, int selected, Action<int> save)
	{
		var list = new List<ChipVm>();
		for (var i = 0; i < labels.Length; i++)
		{
			list.Add(new ChipVm(labels[i], i, v =>
			{
				save(v);
				foreach (var c in list) c.IsSelected = c.Value == v;
			}));
		}
		foreach (var c in list) c.IsSelected = c.Value == selected;
		return list;
	}

	private void SelectStyle(int id)
	{
		_styles.CurrentId = id;
		foreach (var tile in StyleTiles) tile.IsSelected = tile.Id == id;
	}

	partial void OnThemeIndexChanged(int value)
	{
		_settings.Theme = (AppThemeMode)value;
		if (Application.Current is not null)
			Application.Current.UserAppTheme = _settings.GetAppTheme();
		Appearance.ApplyPageBackground(_settings);
		SystemBars.Apply();
	}

	partial void OnAmoledChanged(bool value)
	{
		_settings.Amoled = value;
		Appearance.ApplyPageBackground(_settings);
	}

	partial void OnGridLayoutChanged(bool value) => _settings.GridLayout = value;
	partial void OnShowHiddenFoldersChanged(bool value) => _settings.ShowHiddenFolders = value;
	partial void OnRememberPositionChanged(bool value) => _settings.RememberPosition = value;
	partial void OnAutoPipChanged(bool value) => _settings.AutoPip = value;
	partial void OnBackgroundPlayChanged(bool value) => _settings.BackgroundPlay = value;
	partial void OnShowSeekButtonsChanged(bool value) => _settings.ShowSeekButtons = value;
	partial void OnShowPrevNextChanged(bool value) => _settings.ShowPrevNextButtons = value;
	partial void OnGestureBrightnessChanged(bool value) => _settings.GestureBrightness = value;
	partial void OnGestureVolumeChanged(bool value) => _settings.GestureVolume = value;
	partial void OnGestureSeekChanged(bool value) => _settings.GestureSeek = value;

	private static BackupService? Backups =>
		IPlatformApplication.Current?.Services.GetService(typeof(BackupService)) as BackupService;

	[RelayCommand]
	private async Task OpenCleanerAsync()
	{
		try { await Shell.Current.GoToAsync("cleaner"); } catch { }
	}

	[RelayCommand]
	private async Task BackUpAsync()
	{
		try
		{
			if (Backups is { } backups) Toaster.Show("Saved to Downloads: " + await backups.ExportAsync());
		}
		catch (Exception ex)
		{
			Toaster.Show("Backup failed: " + ex.Message);
		}
	}

	[RelayCommand]
	private async Task RestoreBackupAsync()
	{
		try
		{
			var picked = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Choose a Surf Player backup" });
			if (picked is null || Backups is not { } backups) return;
			using var stream = await picked.OpenReadAsync();
			var summary = await backups.ImportAsync(stream);
			await Dialogs.InfoAsync("Backup restored", summary + " Close and reopen the app to apply all settings.", "OK");
		}
		catch (Exception ex)
		{
			Toaster.Show("Restore failed: " + ex.Message);
		}
	}

	[RelayCommand]
	private async Task OpenLinkAsync(string url)
	{
		try { await Launcher.Default.OpenAsync(new Uri(url)); } catch { }
	}

	public bool AutoUpdateCheck
	{
		get => UpdateChecker.Enabled;
		set
		{
			UpdateChecker.Enabled = value;
			OnPropertyChanged();
		}
	}

	public bool EvenVolume
	{
		get => _settings.EvenVolume;
		set
		{
			_settings.EvenVolume = value;
			OnPropertyChanged();
		}
	}

	[RelayCommand]
	private Task CheckUpdateAsync() => UpdateChecker.CheckAsync(manual: true);

	[RelayCommand]
	private async Task OpenEqualizerAsync()
	{
		try { await Shell.Current.GoToAsync("equalizer"); } catch { }
	}

	[RelayCommand]
	private async Task OpenBinAsync()
	{
		try { await Shell.Current.GoToAsync("bin"); } catch { }
	}

	[RelayCommand]
	private async Task LoadInfoAsync()
	{
		foreach (var tile in StyleTiles) tile.IsSelected = tile.Id == _styles.CurrentId;
		foreach (var c in SubPositionChips) c.IsSelected = c.Value == _settings.SubtitlePosition;
		foreach (var c in SubBackgroundChips) c.IsSelected = c.Value == _settings.SubtitleBackground;
		ShowHiddenFolders = _settings.ShowHiddenFolders;
		DbInfo = await _db.GetSummaryAsync();
	}
}
