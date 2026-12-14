using Android.App;
using Android.Runtime;
using AndroidX.AppCompat.App;

namespace SurfPlayer;

[Application]
public class MainApplication : MauiApplication
{
	public MainApplication(IntPtr handle, JniHandleOwnership ownership) : base(handle, ownership)
	{
	}

	public override void OnCreate()
	{
		try
		{
			var theme = Preferences.Get("Theme", 0);
			AppCompatDelegate.DefaultNightMode = theme switch
			{
				1 => AppCompatDelegate.ModeNightNo,
				2 => AppCompatDelegate.ModeNightYes,
				_ => AppCompatDelegate.ModeNightFollowSystem
			};
		}
		catch { }

		base.OnCreate();
	}

	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
