using Android.Content;
using Android.Provider;
using SurfPlayer.Models;

namespace SurfPlayer.Services;

public record VaultProgress(int Index, int Total, string Name, double FileFraction);
public record MoveResult(int Moved, bool? OriginalsDeleted, string? Error);

public class VaultService
{
	private readonly DatabaseService _db;
	private readonly ThumbnailService _thumbs;

	public VaultService(DatabaseService db, ThumbnailService thumbs)
	{
		_db = db;
		_thumbs = thumbs;
	}

	private static string VaultDir => Path.Combine(FileSystem.AppDataDirectory, "vault");
	private static string ThumbDir => Path.Combine(VaultDir, "thumbs");

	public static string PathOf(VaultItem v) => Path.Combine(VaultDir, v.StoredName);
	public static string ThumbOf(VaultItem v) => Path.Combine(ThumbDir, v.StoredName + ".jpg");

	public static MediaItem ToMediaItem(VaultItem v) => new()
	{
		MediaStoreId = -v.Id,
		Kind = v.Kind,
		Title = Path.GetFileNameWithoutExtension(v.OriginalName),
		Path = PathOf(v),
		FolderName = Loc.T("ভল্ট"),
		FolderPath = "vault",
		SizeBytes = v.SizeBytes,
		DurationMs = v.DurationMs,
		Width = v.Width,
		Height = v.Height,
		LastPositionMs = v.LastPositionMs,
		DateAddedUnix = v.AddedUnix
	};

	public async Task<List<VaultItem>> GetAllAsync()
	{
		var c = await _db.GetConnectionAsync();
		return await c.Table<VaultItem>().OrderByDescending(v => v.AddedUnix).ToListAsync();
	}

	public async Task SavePositionAsync(int id, long positionMs)
	{
		try
		{
			var c = await _db.GetConnectionAsync();
			await c.ExecuteAsync("UPDATE VaultItems SET LastPositionMs = ? WHERE Id = ?", positionMs, id);
		}
		catch { }
	}

	public async Task<MoveResult> MoveToVaultAsync(IReadOnlyList<MediaItem> items,
		IProgress<VaultProgress>? progress, CancellationToken ct)
	{
		var created = new List<VaultItem>();
		var uris = new List<Android.Net.Uri>();
		var resolver = Android.App.Application.Context.ContentResolver!;

		try
		{
			Directory.CreateDirectory(ThumbDir);

			var totalBytes = items.Sum(i => i.SizeBytes);
			var free = new Android.OS.StatFs(VaultDir).AvailableBytes;
			if (free < totalBytes + 64L * 1024 * 1024)
				return new MoveResult(0, null, Loc.T("ফোনে পর্যাপ্ত খালি জায়গা নেই"));

			var db = await _db.GetConnectionAsync();

			for (var i = 0; i < items.Count; i++)
			{
				ct.ThrowIfCancellationRequested();
				var item = items[i];
				var uri = MediaOpsService.UriOf(item);

				var isAudio = item.Kind == (int)MediaKind.Audio;
				var originalName = !string.IsNullOrEmpty(item.Path) ? Path.GetFileName(item.Path) : item.Title + (isAudio ? ".mp3" : ".mp4");
				var ext = Path.GetExtension(originalName);
				if (string.IsNullOrEmpty(ext)) ext = isAudio ? ".mp3" : ".mp4";
				var stored = Guid.NewGuid().ToString("N") + ext;
				var dest = Path.Combine(VaultDir, stored);

				var thumbSource = await _thumbs.GetAsync(item);

				try
				{
					using var input = resolver.OpenInputStream(uri) ?? throw new IOException(Loc.T("ফাইল খোলা যায়নি"));
					using var output = File.Create(dest);
					var buffer = new byte[1 << 20];
					long done = 0;
					int read;
					while ((read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
					{
						await output.WriteAsync(buffer.AsMemory(0, read), ct);
						done += read;
						var fraction = item.SizeBytes > 0 ? Math.Min(1.0, (double)done / item.SizeBytes) : 0;
						progress?.Report(new VaultProgress(i + 1, items.Count, item.Title, fraction));
					}
				}
				catch
				{
					TryDelete(dest);
					throw;
				}

				var vault = new VaultItem
				{
					Kind = item.Kind,
					StoredName = stored,
					OriginalName = originalName,
					OriginalPath = item.Path,
					SizeBytes = item.SizeBytes,
					DurationMs = item.DurationMs,
					Width = item.Width,
					Height = item.Height,
					AddedUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
				};

				if (thumbSource is not null && File.Exists(thumbSource))
				{
					try
					{
						File.Copy(thumbSource, Path.Combine(ThumbDir, stored + ".jpg"), true);
						File.Delete(thumbSource);
					}
					catch { }
				}

				await db.InsertAsync(vault);
				created.Add(vault);
				uris.Add(uri);
			}
		}
		catch (OperationCanceledException)
		{
			await RollbackAsync(created);
			return new MoveResult(0, null, Loc.T("বাতিল করা হয়েছে"));
		}
		catch (Exception ex)
		{
			await RollbackAsync(created);
			return new MoveResult(0, null, ex.Message);
		}

		var deleted = await MediaOpsService.DeleteUrisAsync(uris, items);
		return new MoveResult(created.Count, deleted, null);
	}

	private async Task RollbackAsync(List<VaultItem> created)
	{
		foreach (var v in created)
			await DeleteAsync(v);
	}

	public async Task<bool> RestoreAsync(VaultItem v)
	{
		var source = PathOf(v);
		if (!File.Exists(source)) return false;

		try
		{
			var resolver = Android.App.Application.Context.ContentResolver!;
			var mime = MimeFor(v.OriginalName);

			if (OperatingSystem.IsAndroidVersionAtLeast(29))
			{
				var values = new ContentValues();
				values.Put("_display_name", v.OriginalName);
				values.Put("mime_type", mime);
				values.Put("relative_path", RelativeDirFor(v.OriginalPath, v.Kind));
				var collection = v.Kind == (int)MediaKind.Audio
					? MediaStore.Audio.Media.ExternalContentUri!
					: MediaStore.Video.Media.ExternalContentUri!;
				var uri = resolver.Insert(collection, values);
				if (uri is null) return false;

				using var output = resolver.OpenOutputStream(uri) ?? throw new IOException(Loc.T("লেখা যায়নি"));
				using var input = File.OpenRead(source);
				await input.CopyToAsync(output);
			}
			else
			{
				var dir = v.Kind == (int)MediaKind.Audio ? "/storage/emulated/0/Music/Restored" : "/storage/emulated/0/Movies/Restored";
				Directory.CreateDirectory(dir);
				var dest = Path.Combine(dir, v.OriginalName);
				File.Copy(source, dest, true);
				Android.Media.MediaScannerConnection.ScanFile(Android.App.Application.Context, new[] { dest }, new[] { mime }, null);
			}

			await DeleteAsync(v);
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static string RelativeDirFor(string originalPath, int kind)
	{
		const string root = "/storage/emulated/0/";
		var audio = kind == (int)MediaKind.Audio;
		var fallback = audio ? "Music/Restored/" : "Movies/Restored/";
		if (string.IsNullOrEmpty(originalPath) || !originalPath.StartsWith(root)) return fallback;

		var dir = Path.GetDirectoryName(originalPath) ?? "";
		if (dir.Length <= root.Length - 1) return fallback;
		var rel = dir.Substring(root.Length).Trim('/');
		var ok = audio
			? rel.StartsWith("Music") || rel.StartsWith("Recordings") || rel.StartsWith("Podcasts") || rel.StartsWith("Audiobooks")
			: rel.StartsWith("Movies") || rel.StartsWith("DCIM") || rel.StartsWith("Pictures");
		if (ok) return rel + "/";
		return fallback;
	}

	private static string MimeFor(string name) => Path.GetExtension(name).ToLowerInvariant() switch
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

	public async Task DeleteAsync(VaultItem v)
	{
		TryDelete(PathOf(v));
		TryDelete(ThumbOf(v));
		try
		{
			var c = await _db.GetConnectionAsync();
			await c.ExecuteAsync("DELETE FROM VaultItems WHERE Id = ?", v.Id);
		}
		catch { }
	}

	private static void TryDelete(string path)
	{
		try { if (File.Exists(path)) File.Delete(path); } catch { }
	}
}
