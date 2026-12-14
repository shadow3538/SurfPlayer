using SQLite;

namespace SurfPlayer.Models;

[Table("FolderPrefs")]
public class FolderPref
{
	[PrimaryKey]
	public string FolderPath { get; set; } = "";
	public int Kind { get; set; }
	public bool IsHidden { get; set; }
	public bool IsPinned { get; set; }
}
