namespace SurfPlayer.Services;

public static class AppNav
{
	public static event Action<int>? TabRequested;

	public static void GoToTab(int index) =>
		MainThread.BeginInvokeOnMainThread(() => TabRequested?.Invoke(index));
}
