namespace SurfPlayer.Services;

public static class Toaster
{
	public static event Action<string>? Requested;

	public static void Show(string message) =>
		MainThread.BeginInvokeOnMainThread(() => Requested?.Invoke(message));
}
