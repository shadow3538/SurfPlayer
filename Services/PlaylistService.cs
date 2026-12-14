using SurfPlayer.Models;

namespace SurfPlayer.Services;

public class PlaylistService
{
	private readonly DatabaseService _db;

	public PlaylistService(DatabaseService db)
	{
		_db = db;
	}

	public async Task<List<Playlist>> GetAllAsync()
	{
		var c = await _db.GetConnectionAsync();
		return await c.Table<Playlist>().OrderBy(p => p.Name).ToListAsync();
	}

	public async Task<Dictionary<int, List<long>>> GetEntriesMapAsync()
	{
		var c = await _db.GetConnectionAsync();
		var rows = await c.Table<PlaylistEntry>().OrderBy(e => e.Position).ToListAsync();
		return rows.GroupBy(r => r.PlaylistId)
			.ToDictionary(g => g.Key, g => g.Select(r => r.MediaStoreId).ToList());
	}

	public async Task<int> CreateAsync(string name)
	{
		var c = await _db.GetConnectionAsync();
		var p = new Playlist { Name = name, CreatedUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds() };
		await c.InsertAsync(p);
		return p.Id;
	}

	public async Task<bool> AddAsync(int playlistId, long mediaStoreId)
	{
		var c = await _db.GetConnectionAsync();
		var exists = await c.Table<PlaylistEntry>()
			.Where(e => e.PlaylistId == playlistId && e.MediaStoreId == mediaStoreId).CountAsync();
		if (exists > 0) return false;

		var count = await c.Table<PlaylistEntry>().Where(e => e.PlaylistId == playlistId).CountAsync();
		await c.InsertAsync(new PlaylistEntry { PlaylistId = playlistId, MediaStoreId = mediaStoreId, Position = count });
		return true;
	}

	public async Task RemoveAsync(int playlistId, long mediaStoreId)
	{
		var c = await _db.GetConnectionAsync();
		await c.ExecuteAsync("DELETE FROM PlaylistEntries WHERE PlaylistId = ? AND MediaStoreId = ?", playlistId, mediaStoreId);
	}

	public async Task DeleteAsync(int playlistId)
	{
		var c = await _db.GetConnectionAsync();
		await c.ExecuteAsync("DELETE FROM PlaylistEntries WHERE PlaylistId = ?", playlistId);
		await c.ExecuteAsync("DELETE FROM Playlists WHERE Id = ?", playlistId);
	}
}
