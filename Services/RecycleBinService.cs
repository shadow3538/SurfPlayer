using Android.Content;
using SurfPlayer.Models;

namespace SurfPlayer.Services;

public enum DeleteOutcome { Cancelled, Done, Failed }

public class RecycleBinService
{
	public const int AllFilesRequestCode = 7003;
	public const int KeepDays = 30;
	private const string BinName = ".SurfBin";

	private static TaskCompletionSource<bool>? _pendingAccess;
	public static void CompleteAccess() { _pendingAccess?.TrySetResult(true); _pendingAccess = null; }

	private readonly DatabaseService _db;
	private readonly MediaOpsService _ops;
	private readonly LibraryService _library;
	private readonly SemaphoreSlim _lock = new(1, 1);

	public RecycleBinService(DatabaseService db, MediaOpsService ops, LibraryService library)
	{
		_db = db;
		_ops = ops;
		_library = library;
	}

	public async Task<bool> HasAccessAsync()
	{
		if (OperatingSystem.IsAndroidVersionAtLeast(30))
			return Android.OS.Environment.IsExternalStorageManager;
		return await Permissions.CheckStatusAsync<Permissions.StorageWrite>() == PermissionStatus.Granted;
	}

	public async Task<bool> EnsureAccessAsync()
	{
		if (await HasAccessAsync()) return true;

		if (!OperatingSystem.IsAndroidVersionAtLeast(30))
			return await Permissions.RequestAsync<Permissions.StorageWrite>() == PermissionStatus.Granted;

		var go = await Dialogs.ConfirmAsync(Loc.T("অনুমতি দরকার"),
			Loc.T("রিসাইকেল বিনের জন্য “সব ফাইলে অ্যাক্সেস” অনুমতি একবার চালু করতে হবে। চালু করে ব্যাক চাপুন।"),
			Loc.T("সেটিংস খুলুন"), Loc.T("না"), DialogTone.Primary, "shield");
		var activity = Platform.CurrentActivity;
		if (!go || activity is null) return false;

		var tcs = new TaskCompletionSource<bool>();
		_pendingAccess = tcs;
		try
		{
			var intent = new Intent(Android.Provider.Settings.ActionManageAppAllFilesAccessPermission,
				Android.Net.Uri.Parse("package:" + activity.PackageName));
			activity.StartActivityForResult(intent, AllFilesRequestCode);
		}
		catch
		{
			try
			{
				activity.StartActivityForResult(
					new Intent(Android.Provider.Settings.ActionManageAllFilesAccessPermission), AllFilesRequestCode);
			}
			catch
			{
				_pendingAccess = null;
				return false;
			}
		}
		await tcs.Task;
		return Android.OS.Environment.IsExternalStorageManager;
	}

	public async Task<DeleteOutcome> AskAndDeleteAsync(IReadOnlyList<MediaItem> items, string subject,
		IReadOnlyList<(string Path, string Name)>? folders = null)
	{
		var toBin = Loc.T("রিসাইকেল বিনে রাখুন");
		var forever = Loc.T("স্থায়ীভাবে মুছুন");

		var picked = await Dialogs.ChoiceAsync(
			Loc.F("{0} মুছবেন?", subject),
			Loc.T("কীভাবে মুছতে চান?"),
			new[]
			{
				new DialogOption(toBin, Loc.T("পরে রিসাইকেল বিন থেকে ফেরত আনা যাবে"), "restore", DialogTone.Primary),
				new DialogOption(forever, Loc.T("এখনই মুছে যাবে। এটা আর ফেরানো যাবে না"), "delete", DialogTone.Danger)
			},
			Loc.T("বাতিল"), "delete", DialogTone.Danger);
		var choice = picked == 0 ? toBin : picked == 1 ? forever : null;

		if (choice == forever)
		{
			var ok = await _ops.DeleteMediaAsync(items);
			Toaster.Show(ok ? Loc.F("{0}টি ফাইল মোছা হয়েছে", items.Count) : Loc.T("মোছা যায়নি"));
			return ok ? DeleteOutcome.Done : DeleteOutcome.Failed;
		}

		if (choice != toBin) return DeleteOutcome.Cancelled;
		if (!await EnsureAccessAsync())
		{
			Toaster.Show(Loc.T("অনুমতি না থাকায় বিনে সরানো যায়নি"));
			return DeleteOutcome.Cancelled;
		}

		var moved = await MoveToBinAsync(items, folders);
		Toaster.Show(moved == items.Count ? Loc.F("{0}টি ফাইল বিনে রাখা হয়েছে", moved)
			: moved > 0 ? Loc.F("{0}টি বিনে গেছে, {1}টি যায়নি", moved, items.Count - moved)
			: Loc.T("বিনে সরানো যায়নি"));
		return moved > 0 ? DeleteOutcome.Done : DeleteOutcome.Failed;
	}

	private async Task<int> MoveToBinAsync(IReadOnlyList<MediaItem> items, IReadOnlyList<(string Path, string Name)>? folders)
	{
		var changed = new List<string>();
		var kinds = new HashSet<MediaKind>();

		await _lock.WaitAsync();
		try
		{
			await Task.Run(async () =>
			{
				var db = await _db.GetConnectionAsync();
				var batches = folders?.ToDictionary(f => f.Path, f => (Id: Guid.NewGuid().ToString("N"), f.Name));
				var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

				foreach (var item in items)
				{
					try
					{
						var root = RootOf(item.Path);
						if (root is null || !File.Exists(item.Path)) continue;

						var bin = Path.Combine(root, BinName);
						Directory.CreateDirectory(bin);
						var noMedia = Path.Combine(bin, ".nomedia");
						if (!File.Exists(noMedia)) File.Create(noMedia).Dispose();

						var dir = Path.Combine(bin, Guid.NewGuid().ToString("N"));
						Directory.CreateDirectory(dir);

						var entry = new BinEntry
						{
							Title = item.Title,
							OriginalPath = item.Path,
							BinPath = Path.Combine(dir, Path.GetFileName(item.Path)),
							Kind = item.Kind,
							SizeBytes = item.SizeBytes,
							DeletedUnix = now
						};
						var owner = batches?.Keys.Where(k => item.FolderPath == k || item.FolderPath.StartsWith(k + "/", StringComparison.Ordinal))
							.OrderBy(k => k.Length).FirstOrDefault();
						if (owner is not null)
						{
							var batch = batches![owner];
							entry.BatchId = batch.Id;
							entry.FolderName = batch.Name;
							entry.FolderPath = owner;
						}

						await db.InsertAsync(entry);
						try
						{
							File.Move(item.Path, entry.BinPath);
						}
						catch
						{
							await db.DeleteAsync(entry);
							TryRemoveEmptyDir(dir);
							continue;
						}

						changed.Add(item.Path);
						kinds.Add((MediaKind)item.Kind);
					}
					catch
					{
					}
				}

				if (folders is not null)
					foreach (var f in folders) TryRemoveEmptyTree(f.Path);
			});
		}
		finally
		{
			_lock.Release();
		}

		await ScanAsync(changed);
		foreach (var kind in kinds) _library.NotifyChanged(kind);
		return changed.Count;
	}

	public async Task<List<BinEntry>> GetAllAsync()
	{
		var db = await _db.GetConnectionAsync();
		var rows = await db.Table<BinEntry>().OrderByDescending(e => e.DeletedUnix).ToListAsync();
		if (!await HasAccessAsync()) return rows;

		var alive = new List<BinEntry>();
		foreach (var e in rows)
		{
			if (IsGone(e)) await db.DeleteAsync(e);
			else alive.Add(e);
		}
		return alive;
	}

	public async Task<int> RestoreAsync(IReadOnlyList<BinEntry> entries)
	{
		if (entries.Count == 0 || !await EnsureAccessAsync()) return 0;

		var changed = new List<string>();
		var kinds = new HashSet<MediaKind>();

		await _lock.WaitAsync();
		try
		{
			await Task.Run(async () =>
			{
				var db = await _db.GetConnectionAsync();

				string? folderTarget = null;
				var first = entries[0];
				if (first.BatchId.Length > 0)
				{
					var original = first.FolderPath;
					var clash = File.Exists(original) ||
						entries.Any(e => File.Exists(Path.Combine(original, Path.GetRelativePath(original, e.OriginalPath))));
					folderTarget = clash ? UniqueDirectory(original) : original;
				}

				foreach (var e in entries)
				{
					try
					{
						if (!File.Exists(e.BinPath)) continue;
						var dir = folderTarget is null
							? Path.GetDirectoryName(e.OriginalPath)!
							: Path.GetDirectoryName(Path.Combine(folderTarget, Path.GetRelativePath(e.FolderPath, e.OriginalPath)))!;
						Directory.CreateDirectory(dir);
						var dest = UniqueFile(Path.Combine(dir, Path.GetFileName(e.OriginalPath)));
						File.Move(e.BinPath, dest);
						TryRemoveEmptyDir(Path.GetDirectoryName(e.BinPath)!);
						await db.DeleteAsync(e);
						changed.Add(dest);
						kinds.Add((MediaKind)e.Kind);
					}
					catch
					{
					}
				}
			});
		}
		finally
		{
			_lock.Release();
		}

		await ScanAsync(changed);
		foreach (var kind in kinds) _library.NotifyChanged(kind);
		return changed.Count;
	}

	public async Task<int> DeleteForeverAsync(IReadOnlyList<BinEntry> entries)
	{
		if (entries.Count == 0 || !await EnsureAccessAsync()) return 0;
		return await RemoveAsync(entries);
	}

	public async Task PurgeExpiredAsync()
	{
		try
		{
			await Task.Delay(4000);
			if (!await HasAccessAsync()) return;

			var db = await _db.GetConnectionAsync();
			var limit = DateTimeOffset.UtcNow.AddDays(-KeepDays).ToUnixTimeSeconds();
			var old = await db.Table<BinEntry>().Where(e => e.DeletedUnix <= limit).ToListAsync();
			if (old.Count > 0) await RemoveAsync(old);
		}
		catch
		{
		}
	}

	private async Task<int> RemoveAsync(IReadOnlyList<BinEntry> entries)
	{
		await _lock.WaitAsync();
		try
		{
			return await Task.Run(async () =>
			{
				var db = await _db.GetConnectionAsync();
				var count = 0;
				foreach (var e in entries)
				{
					try
					{
						var root = RootOf(e.BinPath);
						if (root is null || !Directory.Exists(root)) continue;
						if (File.Exists(e.BinPath)) File.Delete(e.BinPath);
						TryRemoveEmptyDir(Path.GetDirectoryName(e.BinPath)!);
						await db.DeleteAsync(e);
						count++;
					}
					catch
					{
					}
				}
				return count;
			});
		}
		finally
		{
			_lock.Release();
		}
	}

	private static bool IsGone(BinEntry e)
	{
		var root = RootOf(e.BinPath);
		return root is not null && Directory.Exists(Path.Combine(root, BinName)) && !File.Exists(e.BinPath);
	}

	private static string? RootOf(string path)
	{
		var p = path.Split('/');
		if (p.Length < 4 || p[1] != "storage") return null;
		if (p[2] == "emulated") return p.Length > 4 ? $"/storage/emulated/{p[3]}" : null;
		return $"/storage/{p[2]}";
	}

	private static string UniqueFile(string path)
	{
		var dir = Path.GetDirectoryName(path)!;
		var name = Path.GetFileNameWithoutExtension(path);
		var ext = Path.GetExtension(path);
		for (var n = 1; File.Exists(path) || Directory.Exists(path); n++)
			path = Path.Combine(dir, $"{name} ({n}){ext}");
		return path;
	}

	private static string UniqueDirectory(string path)
	{
		var result = path;
		for (var n = 1; File.Exists(result) || Directory.Exists(result); n++)
			result = $"{path} ({n})";
		return result;
	}

	private static void TryRemoveEmptyTree(string path)
	{
		try
		{
			if (!Directory.Exists(path)) return;
			foreach (var sub in Directory.GetDirectories(path)) TryRemoveEmptyTree(sub);
			TryRemoveEmptyDir(path);
		}
		catch
		{
		}
	}

	private static void TryRemoveEmptyDir(string path)
	{
		try
		{
			if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
				Directory.Delete(path);
		}
		catch
		{
		}
	}

	private static async Task ScanAsync(List<string> paths)
	{
		if (paths.Count == 0) return;
		try
		{
			var listener = new ScanListener(paths.Count);
			Android.Media.MediaScannerConnection.ScanFile(Android.App.Application.Context, paths.ToArray(), null, listener);
			await Task.WhenAny(listener.Done, Task.Delay(5000));
		}
		catch
		{
		}
	}

	private sealed class ScanListener : Java.Lang.Object, Android.Media.MediaScannerConnection.IOnScanCompletedListener
	{
		private readonly TaskCompletionSource<bool> _tcs = new();
		private int _left;

		public ScanListener(int count) => _left = count;

		public Task Done => _tcs.Task;

		public void OnScanCompleted(string? path, Android.Net.Uri? uri)
		{
			if (Interlocked.Decrement(ref _left) <= 0) _tcs.TrySetResult(true);
		}
	}
}
