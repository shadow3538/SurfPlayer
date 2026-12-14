namespace SurfPlayer.Models;

[Flags]
public enum ViewFields
{
	None = 0,
	Thumbnail = 1,
	Length = 2,
	Extension = 4,
	Played = 8,
	Resolution = 16,
	Path = 32,
	Size = 64,
	Date = 128,
	Default = Thumbnail | Length | Resolution | Size | Date
}
