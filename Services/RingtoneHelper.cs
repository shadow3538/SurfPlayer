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
			var choice = await Dialogs.ChoiceAsync(
				"Set as ringtone",
				item.Title,
				new[]
				{
					new DialogOption("Use the whole song", "Set the full track as your phone ringtone", "audio", DialogTone.Primary),
					new DialogOption("Cut a part", "Pick the start and end yourself, then save it", "cut", DialogTone.Neutral)
				},
				"Cancel", "bolt", DialogTone.Primary);
			if (choice < 0) return;
			if (!await EnsurePermissionAsync()) return;

			if (choice == 1)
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

		if (await Dialogs.ConfirmAsync("Permission needed",
			"Allow Surf Player to change system settings, then try again.", "Open settings", "Cancel", DialogTone.Primary, "settings"))
		{
			var intent = new Intent(Android.Provider.Settings.ActionManageWriteSettings,
				Android.Net.Uri.Parse("package:" + context.PackageName));
			intent.AddFlags(ActivityFlags.NewTask);
			context.StartActivity(intent);
		}
		return false;
	}
}
