using Android.Content.PM;
using Android.Views;
using AndroidX.Core.View;

namespace SurfPlayer.Services;

public static class PlayerPlatform
{
	public static event Action<bool>? PipModeChanged;

	public static bool PipEnabled { get; set; }
	public static bool IsVideoPlaying { get; set; }
	public static double VideoAspect { get; set; } = 16.0 / 9;
	public static bool IsInPip { get; private set; }

	internal static void RaisePip(bool value)
	{
		IsInPip = value;
		PipModeChanged?.Invoke(value);
	}

	private static Android.App.Activity? Act => Platform.CurrentActivity;

	public static void EnterPlayerMode(int orientation)
	{
		var act = Act;
		var window = act?.Window;
		if (act is null || window is null) return;

		try
		{
			SetOrientation(orientation);
			window.AddFlags(WindowManagerFlags.KeepScreenOn);

			if (OperatingSystem.IsAndroidVersionAtLeast(28))
			{
				var lp = window.Attributes!;
				lp.LayoutInDisplayCutoutMode = LayoutInDisplayCutoutMode.ShortEdges;
				window.Attributes = lp;
			}

			var c = WindowCompat.GetInsetsController(window, window.DecorView);
			if (c is not null)
			{
				c.SystemBarsBehavior = WindowInsetsControllerCompat.BehaviorShowTransientBarsBySwipe;
				c.Hide(WindowInsetsCompat.Type.SystemBars());
			}
		}
		catch { }
	}

	public static void ExitPlayerMode()
	{
		var act = Act;
		var window = act?.Window;
		if (act is null || window is null) return;

		try
		{
			act.RequestedOrientation = ScreenOrientation.Unspecified;
			window.ClearFlags(WindowManagerFlags.KeepScreenOn);

			if (OperatingSystem.IsAndroidVersionAtLeast(28))
			{
				var lp = window.Attributes!;
				lp.LayoutInDisplayCutoutMode = LayoutInDisplayCutoutMode.Default;
				window.Attributes = lp;
			}

			var c = WindowCompat.GetInsetsController(window, window.DecorView);
			c?.Show(WindowInsetsCompat.Type.SystemBars());

			ResetBrightness();
			PipEnabled = false;
			IsVideoPlaying = false;
			UpdatePip(false);
		}
		catch { }

		SystemBars.Apply();
	}

	public static void SetOrientation(int mode)
	{
		var act = Act;
		if (act is null) return;
		act.RequestedOrientation = mode switch
		{
			1 => ScreenOrientation.SensorLandscape,
			2 => ScreenOrientation.SensorPortrait,
			_ => ScreenOrientation.Sensor
		};
	}

	public static void SetSecure(bool on)
	{
		var window = Act?.Window;
		if (window is null) return;
		try
		{
			if (on) window.SetFlags(WindowManagerFlags.Secure, WindowManagerFlags.Secure);
			else window.ClearFlags(WindowManagerFlags.Secure);
		}
		catch { }
	}

	public static float GetBrightness()
	{
		var window = Act?.Window;
		if (window is null) return 0.5f;

		var b = window.Attributes!.ScreenBrightness;
		if (b >= 0) return b;

		try
		{
			var resolver = Android.App.Application.Context.ContentResolver;
			return Android.Provider.Settings.System.GetInt(resolver, Android.Provider.Settings.System.ScreenBrightness) / 255f;
		}
		catch
		{
			return 0.5f;
		}
	}

	public static void SetBrightness(float value)
	{
		var window = Act?.Window;
		if (window is null) return;
		var lp = window.Attributes!;
		lp.ScreenBrightness = Math.Clamp(value, 0.02f, 1f);
		window.Attributes = lp;
	}

	private static void ResetBrightness()
	{
		var window = Act?.Window;
		if (window is null) return;
		var lp = window.Attributes!;
		lp.ScreenBrightness = -1f;
		window.Attributes = lp;
	}

	private static Android.Media.AudioManager? Audio =>
		Android.App.Application.Context.GetSystemService(Android.Content.Context.AudioService) as Android.Media.AudioManager;

	public static float GetVolume()
	{
		var a = Audio;
		if (a is null) return 0.5f;
		var max = a.GetStreamMaxVolume(Android.Media.Stream.Music);
		return max <= 0 ? 0 : a.GetStreamVolume(Android.Media.Stream.Music) / (float)max;
	}

	public static void SetVolume(float ratio)
	{
		var a = Audio;
		if (a is null) return;
		var max = a.GetStreamMaxVolume(Android.Media.Stream.Music);
		var v = (int)Math.Round(Math.Clamp(ratio, 0f, 1f) * max);
		a.SetStreamVolume(Android.Media.Stream.Music, v, (Android.Media.VolumeNotificationFlags)0);
	}

	private static Android.App.PictureInPictureParams BuildPipParams(bool autoEnter)
	{
		var ratio = Math.Clamp(VideoAspect, 0.45, 2.3);
		var builder = new Android.App.PictureInPictureParams.Builder();
		builder.SetAspectRatio(new Android.Util.Rational((int)(ratio * 1000), 1000));
		if (OperatingSystem.IsAndroidVersionAtLeast(31))
			builder.SetAutoEnterEnabled(autoEnter);
		return builder.Build()!;
	}

	public static bool EnterPip()
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return false;
		var act = Act;
		if (act is null) return false;
		try
		{
			return act.EnterPictureInPictureMode(BuildPipParams(false));
		}
		catch
		{
			return false;
		}
	}

	public static void UpdatePip(bool autoEnter)
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return;
		try
		{
			Act?.SetPictureInPictureParams(BuildPipParams(autoEnter));
		}
		catch { }
	}
}
