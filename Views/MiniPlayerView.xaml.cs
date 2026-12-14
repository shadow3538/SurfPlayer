namespace SurfPlayer.Views;

public partial class MiniPlayerView : ContentView
{
	public MiniPlayerView()
	{
		InitializeComponent();
	}

	private async void OnOpenTapped(object? sender, TappedEventArgs e)
	{
		try { await Shell.Current.GoToAsync("nowplaying"); }
		catch { }
	}
}
