using SurfPlayer.Models;

namespace SurfPlayer.Services;

public class VideoReadPermission : Permissions.BasePlatformPermission
{
	public override (string androidPermission, bool isRuntime)[] RequiredPermissions =>
		OperatingSystem.IsAndroidVersionAtLeast(33)
			? new[] { ("android.permission.READ_MEDIA_VIDEO", true) }
			: new[] { ("android.permission.READ_EXTERNAL_STORAGE", true) };
}

public class AudioReadPermission : Permissions.BasePlatformPermission
{
	public override (string androidPermission, bool isRuntime)[] RequiredPermissions =>
		OperatingSystem.IsAndroidVersionAtLeast(33)
			? new[] { ("android.permission.READ_MEDIA_AUDIO", true) }
			: new[] { ("android.permission.READ_EXTERNAL_STORAGE", true) };
}

public class PermissionService
{
	public async Task<bool> IsGrantedAsync(MediaKind kind)
	{
		var status = kind == MediaKind.Video
			? await Permissions.CheckStatusAsync<VideoReadPermission>()
			: await Permissions.CheckStatusAsync<AudioReadPermission>();
		return status == PermissionStatus.Granted;
	}

	public async Task<bool> RequestAsync(MediaKind kind)
	{
		var status = kind == MediaKind.Video
			? await Permissions.RequestAsync<VideoReadPermission>()
			: await Permissions.RequestAsync<AudioReadPermission>();
		return status == PermissionStatus.Granted;
	}

	public async Task<bool> RequestNotificationsAsync()
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(33))
			return true;
		var status = await Permissions.RequestAsync<Permissions.PostNotifications>();
		return status == PermissionStatus.Granted;
	}

	public void OpenAppSettings() => AppInfo.ShowSettingsUI();
}
