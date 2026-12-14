using SurfPlayer.Models;

namespace SurfPlayer.Services;

public class PlayerSession
{
	public IReadOnlyList<MediaItem> Queue { get; private set; } = Array.Empty<MediaItem>();
	public int Index { get; private set; }
	public bool IsVault { get; private set; }

	public void Start(IReadOnlyList<MediaItem> queue, int index, bool isVault = false)
	{
		Queue = queue;
		Index = Math.Clamp(index, 0, Math.Max(0, queue.Count - 1));
		IsVault = isVault;
	}
}
