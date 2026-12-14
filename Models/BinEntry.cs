using SQLite;

namespace SurfPlayer.Models;

[Table("BinEntries")]
public class BinEntry
{
	[PrimaryKey, AutoIncrement]
	public int Id { get; set; }

	public string BatchId { get; set; } = "";
	public string FolderName { get; set; } = "";
	public string FolderPath { get; set; } = "";
	public string Title { get; set; } = "";
	public string OriginalPath { get; set; } = "";
	public string BinPath { get; set; } = "";
	public int Kind { get; set; }
	public long SizeBytes { get; set; }
	public long DeletedUnix { get; set; }
}
