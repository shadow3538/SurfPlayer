using Android.Content;
using Android.Provider;
using SurfPlayer.Models;

namespace SurfPlayer.Services;

public class MediaOpsService
{
	public const int DeleteRequestCode = 7001;
	public const int WriteRequestCode = 7002;

	private static TaskCompletionSource<bool>? _pendingDelete;
	private static TaskCompletionSource<bool>? _pendingWrite;

	public static void CompleteDelete(bool ok) { _pendingDelete?.TrySetResult(ok); _pendingDelete = null; }
	public static void CompleteWrite(bool ok) { _pendingWrite?.TrySetResult(ok); _pendingWrite = null; }

	public static Android.Net.Uri UriOf(MediaItem item)
	{
		var baseUri = item.Kind == (int)MediaKind.Audio
			? MediaStore.Audio.Media.ExternalContentUri!
			: MediaStore.Video.Media.ExternalContentUri!;
		return ContentUris.WithAppendedId(baseUri, item.MediaStoreId)!;
	}

	public Task<bool> DeleteMediaAsync(IReadOnlyList<MediaItem> items) =>
		DeleteUrisAsync(items.Select(UriOf).ToList(), items);

	public static async Task<bool> DeleteUrisAsync(List<Android.Net.Uri> uris, IReadOnlyList<MediaItem> items)
	{
		var resolver = Android.App.Application.Context.ContentResolver!;

		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			var activity = Platform.CurrentActivity;
			if (activity is null) return false;
			try
			{
				var pending = MediaStore.CreateDeleteRequest(resolver, uris);
				var tcs = new TaskCompletionSource<bool>();
				_pendingDelete = tcs;
				activity.StartIntentSenderForResult(pending.IntentSender, DeleteRequestCode, null, 0, 0, 0);
				return await tcs.Task;
			}
			catch
			{
				return false;
			}
		}

		var all = true;
		for (var i = 0; i < uris.Count; i++)
		{
			try
			{
				var n = resolver.Delete(uris[i], null, null);
				var path = items[i].Path;
				if (n == 0 && !string.IsNullOrEmpty(path) && File.Exists(path))
					File.Delete(path);
			}
			catch
			{
				all = false;
			}
		}
		return all;
	}

	public async Task<bool> RenameAsync(MediaItem item, string newTitle)
	{
		newTitle = newTitle.Trim();
		if (newTitle.Length == 0) return false;
		foreach (var c in Path.GetInvalidFileNameChars()) newTitle = newTitle.Replace(c, '_');

		try
		{
			var resolver = Android.App.Application.Context.ContentResolver!;
			var uri = UriOf(item);

			if (OperatingSystem.IsAndroidVersionAtLeast(30))
			{
				var activity = Platform.CurrentActivity;
				if (activity is null) return false;
				var pending = MediaStore.CreateWriteRequest(resolver, new List<Android.Net.Uri> { uri });
				var tcs = new TaskCompletionSource<bool>();
				_pendingWrite = tcs;
				activity.StartIntentSenderForResult(pending.IntentSender, WriteRequestCode, null, 0, 0, 0);
				if (!await tcs.Task) return false;
			}

			var ext = Path.GetExtension(item.Path);
			var values = new ContentValues();
			values.Put("_display_name", newTitle + ext);
			if (item.Kind == (int)MediaKind.Audio) values.Put("title", newTitle);
			return resolver.Update(uri, values, null, null) > 0;
		}
		catch
		{
			return false;
		}
	}

	public Task<int> CopyAsync(IReadOnlyList<MediaItem> items, string relativeDir,
		IProgress<VaultProgress>? progress, CancellationToken ct)
	{
		return Task.Run(async () =>
		{
			var resolver = Android.App.Application.Context.ContentResolver!;
			var count = 0;
			for (var i = 0; i < items.Count; i++)
			{
				ct.ThrowIfCancellationRequested();
				var item = items[i];
				try
				{
					var name = !string.IsNullOrEmpty(item.Path) ? Path.GetFileName(item.Path) : item.Title;
					var values = new ContentValues();
					values.Put("_display_name", name);
					values.Put("mime_type", MimeOf(name));
					values.Put("relative_path", relativeDir);

					var collection = item.Kind == (int)MediaKind.Audio
						? MediaStore.Audio.Media.ExternalContentUri!
						: MediaStore.Video.Media.ExternalContentUri!;
					var dest = resolver.Insert(collection, values);
					if (dest is null) continue;

					using var input = resolver.OpenInputStream(UriOf(item)) ?? throw new IOException();
					using var output = resolver.OpenOutputStream(dest) ?? throw new IOException();
					var buffer = new byte[1 << 20];
					long done = 0;
					int read;
					while ((read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
					{
						await output.WriteAsync(buffer.AsMemory(0, read), ct);
						done += read;
						progress?.Report(new VaultProgress(i + 1, items.Count, item.Title,
							item.SizeBytes > 0 ? Math.Min(1.0, (double)done / item.SizeBytes) : 0));
					}
					count++;
				}
				catch (OperationCanceledException)
				{
					throw;
				}
				catch
				{
				}
			}
			return count;
		}, ct);
	}

	public async Task<bool> MoveAsync(IReadOnlyList<MediaItem> items, string relativeDir)
	{
		try
		{
			var resolver = Android.App.Application.Context.ContentResolver!;
			var uris = items.Select(UriOf).ToList();

			if (OperatingSystem.IsAndroidVersionAtLeast(30))
			{
				var activity = Platform.CurrentActivity;
				if (activity is null) return false;
				var pending = MediaStore.CreateWriteRequest(resolver, uris);
				var tcs = new TaskCompletionSource<bool>();
				_pendingWrite = tcs;
				activity.StartIntentSenderForResult(pending.IntentSender, WriteRequestCode, null, 0, 0, 0);
				if (!await tcs.Task) return false;
			}

			var ok = true;
			foreach (var uri in uris)
			{
				var values = new ContentValues();
				values.Put("relative_path", relativeDir);
				if (resolver.Update(uri, values, null, null) <= 0) ok = false;
			}
			return ok;
		}
		catch
		{
			return false;
		}
	}

	public static void Share(IReadOnlyList<MediaItem> items)
	{
		try
		{
			if (items.Count == 0) return;
			var audio = items[0].Kind == (int)MediaKind.Audio;
			var intent = new Intent(items.Count == 1 ? Intent.ActionSend : Intent.ActionSendMultiple);
			intent.SetType(audio ? "audio/*" : "video/*");

			if (items.Count == 1)
				intent.PutExtra(Intent.ExtraStream, UriOf(items[0]));
			else
				intent.PutParcelableArrayListExtra(Intent.ExtraStream,
					items.Select(i => (Android.OS.IParcelable)UriOf(i)).ToList());

			intent.AddFlags(ActivityFlags.GrantReadUriPermission);
			var chooser = Intent.CreateChooser(intent, Loc.T("শেয়ার করুন"));
			Platform.CurrentActivity?.StartActivity(chooser);
		}
		catch (Exception ex)
		{
			Toaster.Show(Loc.T("শেয়ার করা যায়নি: ") + ex.Message);
		}
	}

	public static string Describe(IReadOnlyList<MediaItem> items)
	{
		if (items.Count != 1)
			return Loc.F("{0}টি ফাইল\nমোট সাইজ: {1}", items.Count, MediaItemVmFormat.Size(items.Sum(i => i.SizeBytes)));

		var i1 = items[0];
		var date = DateTimeOffset.FromUnixTimeSeconds(i1.DateAddedUnix).LocalDateTime.ToString("dd MMM yyyy, hh:mm tt");
		var text = Loc.F("নাম: {0}\nফোল্ডার: {1}\nসাইজ: {2}\nসময়কাল: {3}", Path.GetFileName(i1.Path), i1.FolderPath, MediaItemVmFormat.Size(i1.SizeBytes), MediaItemVmFormat.Time(i1.DurationMs));
		if (i1.Kind == (int)MediaKind.Video && i1.Width > 0)
			text += Loc.F("\nরেজুলেশন: {0}x{1}", i1.Width, i1.Height);
		if (!string.IsNullOrEmpty(i1.Artist)) text += Loc.F("\nশিল্পী: {0}", i1.Artist);
		if (!string.IsNullOrEmpty(i1.Album)) text += Loc.F("\nঅ্যালবাম: {0}", i1.Album);
		return text + Loc.F("\nযোগ হয়েছে: {0}", date);
	}

	public static string MimeOf(string name) => Path.GetExtension(name).ToLowerInvariant() switch
	{
		".mkv" => "video/x-matroska",
		".avi" => "video/x-msvideo",
		".webm" => "video/webm",
		".3gp" => "video/3gpp",
		".mov" => "video/quicktime",
		".flv" => "video/x-flv",
		".mp3" => "audio/mpeg",
		".m4a" => "audio/mp4",
		".aac" => "audio/aac",
		".flac" => "audio/flac",
		".wav" => "audio/x-wav",
		".ogg" or ".opus" => "audio/ogg",
		_ => "video/mp4"
	};
}

internal static class MediaItemVmFormat
{
	public static string Size(long bytes)
	{
		const double kb = 1024, mb = kb * 1024, gb = mb * 1024;
		if (bytes >= gb) return $"{bytes / gb:0.0} GB";
		if (bytes >= mb) return $"{bytes / mb:0} MB";
		if (bytes >= kb) return $"{bytes / kb:0} KB";
		return $"{bytes} B";
	}

	public static string Time(long ms)
	{
		var t = TimeSpan.FromMilliseconds(Math.Max(0, ms));
		return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
	}
}
