using SurfPlayer.Views;

namespace SurfPlayer;

public partial class AppShell : Shell
{
	public AppShell()
	{
		InitializeComponent();
		Routing.RegisterRoute("player", typeof(PlayerPage));
		Routing.RegisterRoute("nowplaying", typeof(NowPlayingPage));
		Routing.RegisterRoute("equalizer", typeof(EqualizerPage));
		Routing.RegisterRoute("carmode", typeof(CarModePage));
		Routing.RegisterRoute("ringtonecut", typeof(RingtoneCutPage));
		Routing.RegisterRoute("cleaner", typeof(StorageCleanerPage));
		Routing.RegisterRoute("vault", typeof(VaultPage));
		Routing.RegisterRoute("bin", typeof(RecycleBinPage));
	}
}
