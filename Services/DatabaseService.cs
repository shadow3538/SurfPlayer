using SurfPlayer.Models;
using SQLite;

namespace SurfPlayer.Services;

public class DatabaseService
{
	private SQLiteAsyncConnection? _db;
	private readonly SemaphoreSlim _lock = new(1, 1);

	public async Task<SQLiteAsyncConnection> GetConnectionAsync()
	{
		if (_db is not null)
			return _db;

		await _lock.WaitAsync();
		try
		{
			if (_db is null)
			{
				var path = Path.Combine(FileSystem.AppDataDirectory, "surfplayer.db3");
				var conn = new SQLiteAsyncConnection(path,
					SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
				await conn.CreateTableAsync<MediaItem>();
				await conn.CreateTableAsync<FolderPref>();
				await conn.CreateTableAsync<Playlist>();
				await conn.CreateTableAsync<VaultItem>();
				await conn.CreateTableAsync<PlaylistEntry>();
				await conn.CreateTableAsync<BinEntry>();
				_db = conn;
			}
		}
		finally
		{
			_lock.Release();
		}
		return _db;
	}

	public async Task<string> GetSummaryAsync()
	{
		try
		{
			var db = await GetConnectionAsync();
			var items = await db.Table<MediaItem>().CountAsync();
			var folders = await db.Table<FolderPref>().CountAsync();
			return Loc.F("ডাটাবেস ঠিক আছে · ফাইল রেকর্ড: {0} · ফোল্ডার সেটিং: {1}", items, folders);
		}
		catch (Exception ex)
		{
			return Loc.T("ডাটাবেস সমস্যা: ") + ex.Message;
		}
	}
}
