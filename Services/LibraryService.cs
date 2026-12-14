using Android.Content;
using Android.Database;
using Android.Provider;
using SurfPlayer.Models;

namespace SurfPlayer.Services;

public class LibraryService
{
	private readonly DatabaseService _db;
	private readonly Dictionary<MediaKind, List<MediaItem>> _cache = new();
	private readonly Dictionary<MediaKind, CancellationTokenSource?> _debounce = new();
	private readonly SemaphoreSlim _lock = new(1, 1);
	private readonly List<MediaObserver> _observers = new();

	public event Action<MediaKind>? Changed;
	public event Action<MediaKind>? Refreshed;
	public event Action<MediaKind>? PositionsChanged;

	public async Task<Dictionary<string, FolderPref>> GetFolderPrefsAsync(MediaKind kind)
	{
		var c = await _db.GetConnectionAsync();
		var prefix = (int)kind + "|";
		var rows = await c.Table<FolderPref>().ToListAsync();
		return rows.Where(r => r.FolderPath.StartsWith(prefix))
			.ToDictionary(r => r.FolderPath.Substring(prefix.Length), r => r);
	}

	public async Task SetFolderPrefAsync(MediaKind kind, string path, bool hidden, bool pinned)
	{
		var c = await _db.GetConnectionAsync();
		var key = (int)kind + "|" + path;
		if (!hidden && !pinned)
			await c.ExecuteAsync("DELETE FROM FolderPrefs WHERE FolderPath = ?", key);
		else
			await c.InsertOrReplaceAsync(new FolderPref { FolderPath = key, Kind = (int)kind, IsHidden = hidden, IsPinned = pinned });
	}

	public async Task SavePositionAsync(MediaKind kind, long mediaStoreId, long positionMs, bool incrementPlay = false)
	{
		if (_cache.TryGetValue(kind, out var list))
		{
			var item = list.FirstOrDefault(i => i.MediaStoreId == mediaStoreId);
			if (item is not null)
			{
				item.LastPositionMs = positionMs;
				if (incrementPlay) { item.PlayCount++; item.LastPlayedUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds(); }
			}
		}

		try
		{
			var conn = await _db.GetConnectionAsync();
			await conn.ExecuteAsync(
				"UPDATE MediaItems SET LastPositionMs = ?, PlayCount = PlayCount + ?, LastPlayedUnix = CASE WHEN ? = 1 THEN ? ELSE LastPlayedUnix END WHERE Kind = ? AND MediaStoreId = ?",
				positionMs, incrementPlay ? 1 : 0, incrementPlay ? 1 : 0, DateTimeOffset.UtcNow.ToUnixTimeSeconds(), (int)kind, mediaStoreId);
		}
		catch
		{
		}

		MainThread.BeginInvokeOnMainThread(() => PositionsChanged?.Invoke(kind));
	}

	public LibraryService(DatabaseService db)
	{
		_db = db;
		RegisterObservers();
	}

	public async Task<List<MediaItem>> GetAsync(MediaKind kind, bool force = false)
	{
		await _lock.WaitAsync();
		try
		{
			if (!force && _cache.TryGetValue(kind, out var cached))
				return cached;

			if (!force)
			{
				var fast = await TryLoadFromDatabaseAsync(kind);
				if (fast is { Count: > 0 })
				{
					_cache[kind] = fast;
					_ = Task.Run(() => BackgroundRefreshAsync(kind));
					return fast;
				}
			}

			var scanned = await Task.Run(() => Query(kind));
			await MergeWithDatabaseAsync(kind, scanned);
			_cache[kind] = scanned;
			return scanned;
		}
		finally
		{
			_lock.Release();
		}
	}

	private async Task<List<MediaItem>?> TryLoadFromDatabaseAsync(MediaKind kind)
	{
		try
		{
			var conn = await _db.GetConnectionAsync();
			var kindInt = (int)kind;
			return await conn.Table<MediaItem>().Where(m => m.Kind == kindInt).ToListAsync();
		}
		catch
		{
			return null;
		}
	}

	private async Task BackgroundRefreshAsync(MediaKind kind)
	{
		try
		{
			var scanned = Query(kind);
			await _lock.WaitAsync();
			try
			{
				await MergeWithDatabaseAsync(kind, scanned);
				_cache[kind] = scanned;
			}
			finally
			{
				_lock.Release();
			}
			MainThread.BeginInvokeOnMainThread(() => Refreshed?.Invoke(kind));
		}
		catch
		{
		}
	}

	private async Task MergeWithDatabaseAsync(MediaKind kind, List<MediaItem> scanned)
	{
		try
		{
			var conn = await _db.GetConnectionAsync();
			var kindInt = (int)kind;
			var old = await conn.Table<MediaItem>().Where(m => m.Kind == kindInt).ToListAsync();
			var map = old.GroupBy(o => o.MediaStoreId).ToDictionary(g => g.Key, g => g.First());

			foreach (var n in scanned)
			{
				if (map.TryGetValue(n.MediaStoreId, out var o))
				{
					n.LastPositionMs = o.LastPositionMs;
					n.PlayCount = o.PlayCount;
					n.IsHidden = o.IsHidden;
					n.LastPlayedUnix = o.LastPlayedUnix;
				}
			}

			await conn.RunInTransactionAsync(c =>
			{
				c.Execute("DELETE FROM MediaItems WHERE Kind = ?", kindInt);
				c.InsertAll(scanned);
			});
		}
		catch
		{
		}
	}

	private static List<MediaItem> Query(MediaKind kind)
	{
		var list = new List<MediaItem>();
		var resolver = Android.App.Application.Context.ContentResolver!;
		var isVideo = kind == MediaKind.Video;

		var uri = isVideo
			? MediaStore.Video.Media.ExternalContentUri!
			: MediaStore.Audio.Media.ExternalContentUri!;

		var projection = isVideo
			? new[] { "_id", "_display_name", "title", "_size", "duration", "date_added", "_data", "width", "height", "bucket_display_name" }
			: new[] { "_id", "_display_name", "title", "_size", "duration", "date_added", "_data", "artist", "album" };

		var selection = isVideo ? null : "is_ringtone = 0 AND is_notification = 0 AND is_alarm = 0";

		using var c = resolver.Query(uri, projection, selection, null, null);
		if (c is null)
			return list;

		string S(string name)
		{
			var i = c.GetColumnIndex(name);
			return i >= 0 && !c.IsNull(i) ? c.GetString(i) ?? "" : "";
		}

		long L(string name)
		{
			var i = c.GetColumnIndex(name);
			return i >= 0 && !c.IsNull(i) ? c.GetLong(i) : 0;
		}

		static string Clean(string v) => v == "<unknown>" ? "" : v;

		while (c.MoveToNext())
		{
			var path = S("_data");
			var display = S("_display_name");
			var title = isVideo ? "" : S("title");
			if (string.IsNullOrWhiteSpace(title))
				title = System.IO.Path.GetFileNameWithoutExtension(display);
			if (string.IsNullOrWhiteSpace(title))
				title = display;

			var folderPath = "";
			var folderName = "";
			if (!string.IsNullOrEmpty(path))
			{
				folderPath = System.IO.Path.GetDirectoryName(path) ?? "";
				folderName = System.IO.Path.GetFileName(folderPath);
			}
			if (string.IsNullOrEmpty(folderName))
			{
				folderName = isVideo ? S("bucket_display_name") : "";
				if (string.IsNullOrEmpty(folderPath))
					folderPath = "bucket:" + folderName;
			}
			if (string.IsNullOrEmpty(folderName))
				folderName = Loc.T("অন্যান্য");

			list.Add(new MediaItem
			{
				MediaStoreId = L("_id"),
				Kind = (int)kind,
				Title = title,
				Path = path,
				FolderPath = folderPath,
				FolderName = folderName,
				SizeBytes = L("_size"),
				DurationMs = L("duration"),
				DateAddedUnix = L("date_added"),
				Width = (int)L("width"),
				Height = (int)L("height"),
				Artist = isVideo ? "" : Clean(S("artist")),
				Album = isVideo ? "" : Clean(S("album"))
			});
		}

		return list;
	}


	private void RegisterObservers()
	{
		try
		{
			var resolver = Android.App.Application.Context.ContentResolver!;
			var handler = new Android.OS.Handler(Android.OS.Looper.MainLooper!);

			var video = new MediaObserver(handler, () => OnMediaChanged(MediaKind.Video));
			var audio = new MediaObserver(handler, () => OnMediaChanged(MediaKind.Audio));
			_observers.Add(video);
			_observers.Add(audio);

			resolver.RegisterContentObserver(MediaStore.Video.Media.ExternalContentUri!, true, video);
			resolver.RegisterContentObserver(MediaStore.Audio.Media.ExternalContentUri!, true, audio);
		}
		catch
		{
		}
	}

	public void NotifyChanged(MediaKind kind) => MainThread.BeginInvokeOnMainThread(() => OnMediaChanged(kind));

	private void OnMediaChanged(MediaKind kind)
	{
		_debounce.TryGetValue(kind, out var previous);
		previous?.Cancel();

		var cts = new CancellationTokenSource();
		_debounce[kind] = cts;

		_ = Task.Run(async () =>
		{
			try
			{
				await Task.Delay(1500, cts.Token);
				Changed?.Invoke(kind);
			}
			catch (OperationCanceledException)
			{
			}
		});
	}

	private sealed class MediaObserver : ContentObserver
	{
		private readonly Action _callback;

		public MediaObserver(Android.OS.Handler handler, Action callback) : base(handler)
		{
			_callback = callback;
		}

		public override void OnChange(bool selfChange) => _callback();
	}
}
