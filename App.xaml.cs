using SurfPlayer.Services;

namespace SurfPlayer;

public partial class App : Application
{
	private readonly SettingsService _settings;

	public App(SettingsService settings)
	{
		InitializeComponent();
		_settings = settings;
		UserAppTheme = settings.GetAppTheme();
		Appearance.Apply(settings);
		RequestedThemeChanged += (_, _) => Appearance.ApplyPageBackground(_settings);
	}

	protected override Window CreateWindow(IActivationState? activationState) => new Window(new AppShell());
}
