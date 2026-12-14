using Android.Content;
using Android.Provider;
using SurfPlayer.Models;

namespace SurfPlayer.Services;

public static class RingtoneHelper
{
	public static MediaItem? CutTarget { get; private set; }

	public static async Task SetAsync(MediaItem item)
	{
		if (item.Kind != (int)MediaKind.Audio || item.MediaStoreId <= 0)
		{
			Toaster.Show("Only songs on this phone can be a ringtone");
			return;
		}

		try
		{
			var choice = await Shell.Current.DisplayActionSheetAsync("Ringtone", "Cancel", null, "Use the whole song", "Cut a part");
			if (choice != "Use the whole song" && choice != "Cut a part") return;
			if (!await EnsurePermissionAsync()) return;

			if (choice == "Cut a part")
			{
				CutTarget = item;
				await Shell.Current.GoToAsync("ringtonecut");
				return;
			}
			Apply(ContentUris.WithAppendedId(MediaStore.Audio.Media.ExternalContentUri!, item.MediaStoreId));
		}
		catch (Exception ex)
		{
			Toaster.Show("Could not set the ringtone: " + ex.Message);
		}
	}

	public static void Apply(Android.Net.Uri uri)
	{
		Android.Media.RingtoneManager.SetActualDefaultRingtoneUri(Android.App.Application.Context, Android.Media.RingtoneType.Ringtone, uri);
		Toaster.Show("Ringtone changed");
	}

	private static async Task<bool> EnsurePermissionAsync()
	{
		var context = Android.App.Application.Context;
		if (!OperatingSystem.IsAndroidVersionAtLeast(23) || Android.Provider.Settings.System.CanWrite(context)) return true;

		if (await Shell.Current.DisplayAlertAsync("Permission needed",
			"Allow Surf Player to change system settings, then try again.", "Open settings", "Cancel"))
		{
			var intent = new Intent(Android.Provider.Settings.ActionManageWriteSettings,
				Android.Net.Uri.Parse("package:" + context.PackageName));
			intent.AddFlags(ActivityFlags.NewTask);
			context.StartActivity(intent);
		}
		return false;
	}
}
