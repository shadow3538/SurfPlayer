using Android.App;
using Android.Content.PM;
using Android.Content.Res;
using SurfPlayer.Services;

namespace SurfPlayer;

[Activity(
	Theme = "@style/SurfSplash",
	MainLauncher = true,
	LaunchMode = LaunchMode.SingleTop,
	SupportsPictureInPicture = true,
	ResizeableActivity = true,
	ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode |
		ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter(new[] { Android.Content.Intent.ActionView },
	Categories = new[] { Android.Content.Intent.CategoryDefault, Android.Content.Intent.CategoryBrowsable },
	DataSchemes = new[] { "content", "file" },
	DataMimeTypes = new[] { "video/*", "audio/*", "application/x-mpegURL", "application/vnd.apple.mpegurl" })]
[IntentFilter(new[] { Android.Content.Intent.ActionView },
	Categories = new[] { Android.Content.Intent.CategoryDefault, Android.Content.Intent.CategoryBrowsable },
	DataSchemes = new[] { "http", "https" },
	DataMimeTypes = new[] { "video/*", "audio/*" })]
public class MainActivity : MauiAppCompatActivity
{
	protected override void OnCreate(Android.OS.Bundle? savedInstanceState)
	{
		base.OnCreate(savedInstanceState);

		if (OperatingSystem.IsAndroidVersionAtLeast(26) && Window is { } win && win.Attributes is { } attrs)
		{
			attrs.RotationAnimation = Android.Views.WindowRotationAnimation.Jumpcut;
			win.Attributes = attrs;
		}

		ExternalOpen.Handle(Intent);
	}

	protected override void OnNewIntent(Android.Content.Intent? intent)
	{
		base.OnNewIntent(intent);
		ExternalOpen.Handle(intent);
	}

	protected override void OnActivityResult(int requestCode, Result resultCode, Android.Content.Intent? data)
	{
		base.OnActivityResult(requestCode, resultCode, data);
		if (requestCode == MediaOpsService.DeleteRequestCode)
			MediaOpsService.CompleteDelete(resultCode == Result.Ok);
		else if (requestCode == MediaOpsService.WriteRequestCode)
			MediaOpsService.CompleteWrite(resultCode == Result.Ok);
		else if (requestCode == RecycleBinService.AllFilesRequestCode)
			RecycleBinService.CompleteAccess();
	}

	protected override void OnUserLeaveHint()
	{
		base.OnUserLeaveHint();
		if (PlayerPlatform.PipEnabled && PlayerPlatform.IsVideoPlaying && !IsInPictureInPictureMode)
			PlayerPlatform.EnterPip();
	}

	public override void OnPictureInPictureModeChanged(bool isInPictureInPictureMode, Configuration? newConfig)
	{
		base.OnPictureInPictureModeChanged(isInPictureInPictureMode, newConfig);
		PlayerPlatform.RaisePip(isInPictureInPictureMode);
	}
}
