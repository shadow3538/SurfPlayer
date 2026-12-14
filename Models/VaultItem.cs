using SQLite;

namespace SurfPlayer.Models;

[Table("VaultItems")]
public class VaultItem
{
	[PrimaryKey, AutoIncrement]
	public int Id { get; set; }
	public int Kind { get; set; }

	public string StoredName { get; set; } = "";
	public string OriginalName { get; set; } = "";
	public string OriginalPath { get; set; } = "";
	public long SizeBytes { get; set; }
	public long DurationMs { get; set; }
	public int Width { get; set; }
	public int Height { get; set; }
	public long AddedUnix { get; set; }
	public long LastPositionMs { get; set; }
}
