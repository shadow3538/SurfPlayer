using AndroidX.Core.View;
using AColor = Android.Graphics.Color;

namespace SurfPlayer.Services;

public static class SystemBars
{
	public static void Apply()
	{
		try
		{
			var window = Platform.CurrentActivity?.Window;
			if (window is null)
				return;

			var dark = Application.Current?.RequestedTheme == AppTheme.Dark;
			var color = AColor.ParseColor(dark ? "#0E1326" : "#F8F9FD");

#pragma warning disable CA1422
			window.SetStatusBarColor(color);
			window.SetNavigationBarColor(AColor.ParseColor(dark ? "#07090F" : "#ECEFF8"));
#pragma warning restore CA1422

			var controller = WindowCompat.GetInsetsController(window, window.DecorView);
			if (controller is not null)
			{
				controller.AppearanceLightStatusBars = !dark;
				controller.AppearanceLightNavigationBars = !dark;
			}
		}
		catch
		{
		}
	}
}
