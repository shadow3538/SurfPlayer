using SQLite;

namespace SurfPlayer.Models;

[Table("Playlists")]
public class Playlist
{
	[PrimaryKey, AutoIncrement]
	public int Id { get; set; }
	public string Name { get; set; } = "";
	public long CreatedUnix { get; set; }
}

[Table("PlaylistEntries")]
public class PlaylistEntry
{
	[PrimaryKey, AutoIncrement]
	public int Id { get; set; }

	[Indexed]
	public int PlaylistId { get; set; }
	public long MediaStoreId { get; set; }
	public int Position { get; set; }
}
