using SQLite;

namespace SurfPlayer.Models;

[Table("MediaItems")]
public class MediaItem
{
	[PrimaryKey, AutoIncrement]
	public int Id { get; set; }

	[Indexed]
	public long MediaStoreId { get; set; }

	[Indexed]
	public int Kind { get; set; }

	public string Title { get; set; } = "";
	public string Path { get; set; } = "";
	public string FolderPath { get; set; } = "";
	public string FolderName { get; set; } = "";
	public long SizeBytes { get; set; }
	public long DurationMs { get; set; }
	public long DateAddedUnix { get; set; }
	public int Width { get; set; }
	public int Height { get; set; }
	public string Artist { get; set; } = "";
	public string Album { get; set; } = "";

	public long LastPositionMs { get; set; }
	public int PlayCount { get; set; }
	public bool IsHidden { get; set; }

	public long LastPlayedUnix { get; set; }

	[Ignore]
	public string ExternalUri { get; set; } = "";

	[Ignore]
	public bool IsExternal => !string.IsNullOrEmpty(ExternalUri);
}
