namespace SurfPlayer.Services;

public enum AppThemeMode
{
	System = 0,
	Light = 1,
	Dark = 2
}

public class SettingsService
{
	public AppThemeMode Theme
	{
		get => (AppThemeMode)Preferences.Get(nameof(Theme), (int)AppThemeMode.System);
		set => Preferences.Set(nameof(Theme), (int)value);
	}

	public bool RememberPosition
	{
		get => Preferences.Get(nameof(RememberPosition), true);
		set => Preferences.Set(nameof(RememberPosition), value);
	}

	public bool GridLayout
	{
		get => Preferences.Get(nameof(GridLayout), false);
		set => Preferences.Set(nameof(GridLayout), value);
	}

	public int DecoderMode
	{
		get => Math.Clamp(Preferences.Get(nameof(DecoderMode), 1), 1, 3);
		set => Preferences.Set(nameof(DecoderMode), value);
	}

	public int SubtitleSize
	{
		get => Preferences.Get(nameof(SubtitleSize), 1);
		set => Preferences.Set(nameof(SubtitleSize), value);
	}

	public int SubtitleColor
	{
		get => Preferences.Get(nameof(SubtitleColor), 0);
		set => Preferences.Set(nameof(SubtitleColor), value);
	}

	public int SubtitlePosition
	{
		get => Preferences.Get(nameof(SubtitlePosition), 0);
		set => Preferences.Set(nameof(SubtitlePosition), value);
	}

	public int SubtitleBackground
	{
		get => Preferences.Get(nameof(SubtitleBackground), 0);
		set => Preferences.Set(nameof(SubtitleBackground), value);
	}

	public int GetVideoDecoder(string key) => Math.Clamp(Preferences.Get("dec_" + Hash(key), DecoderMode), 1, 3);

	public void SetVideoDecoder(string key, int mode) => Preferences.Set("dec_" + Hash(key), mode);

	public string ShortcutIds
	{
		get => Preferences.Get(nameof(ShortcutIds), "");
		set => Preferences.Set(nameof(ShortcutIds), value);
	}

	public bool ShortcutsVisible
	{
		get => Preferences.Get(nameof(ShortcutsVisible), true);
		set => Preferences.Set(nameof(ShortcutsVisible), value);
	}

	public static string Hash(string key)
	{
		var h = 2166136261u;
		foreach (var c in key) h = (h ^ c) * 16777619u;
		return h.ToString("x8");
	}

	public bool EvenVolume
	{
		get => Preferences.Get(nameof(EvenVolume), false);
		set => Preferences.Set(nameof(EvenVolume), value);
	}

	public bool AutoPip
	{
		get => Preferences.Get(nameof(AutoPip), true);
		set => Preferences.Set(nameof(AutoPip), value);
	}

	public int AccentIndex
	{
		get => Preferences.Get(nameof(AccentIndex), 0);
		set => Preferences.Set(nameof(AccentIndex), value);
	}

	public bool Amoled
	{
		get => Preferences.Get(nameof(Amoled), false);
		set => Preferences.Set(nameof(Amoled), value);
	}

	public bool ShowHiddenFolders
	{
		get => Preferences.Get(nameof(ShowHiddenFolders), false);
		set => Preferences.Set(nameof(ShowHiddenFolders), value);
	}

	public bool ShowSeekButtons
	{
		get => Preferences.Get(nameof(ShowSeekButtons), false);
		set => Preferences.Set(nameof(ShowSeekButtons), value);
	}

	public bool ShowPrevNextButtons
	{
		get => Preferences.Get(nameof(ShowPrevNextButtons), true);
		set => Preferences.Set(nameof(ShowPrevNextButtons), value);
	}

	public bool GestureBrightness
	{
		get => Preferences.Get(nameof(GestureBrightness), true);
		set => Preferences.Set(nameof(GestureBrightness), value);
	}

	public bool GestureVolume
	{
		get => Preferences.Get(nameof(GestureVolume), true);
		set => Preferences.Set(nameof(GestureVolume), value);
	}

	public bool GestureSeek
	{
		get => Preferences.Get(nameof(GestureSeek), true);
		set => Preferences.Set(nameof(GestureSeek), value);
	}

	public int DoubleTapSeconds
	{
		get => Preferences.Get(nameof(DoubleTapSeconds), 10);
		set => Preferences.Set(nameof(DoubleTapSeconds), value);
	}

	public int DefaultOrientation
	{
		get => Preferences.Get(nameof(DefaultOrientation), 0);
		set => Preferences.Set(nameof(DefaultOrientation), value);
	}

	public int ControlHideSeconds
	{
		get => Preferences.Get(nameof(ControlHideSeconds), 4);
		set => Preferences.Set(nameof(ControlHideSeconds), value);
	}

	public bool BackgroundPlay
	{
		get => Preferences.Get(nameof(BackgroundPlay), false);
		set => Preferences.Set(nameof(BackgroundPlay), value);
	}

	public int GetInt(string key, int defaultValue) => Preferences.Get(key, defaultValue);
	public void SetInt(string key, int value) => Preferences.Set(key, value);
	public bool GetBool(string key, bool defaultValue) => Preferences.Get(key, defaultValue);
	public void SetBool(string key, bool value) => Preferences.Set(key, value);

	public AppTheme GetAppTheme() => Theme switch
	{
		AppThemeMode.Light => AppTheme.Light,
		AppThemeMode.Dark => AppTheme.Dark,
		_ => AppTheme.Unspecified
	};
}
