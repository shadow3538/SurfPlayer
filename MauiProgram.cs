using Microsoft.Extensions.Logging;
using SurfPlayer.Controls;
using SurfPlayer.Services;
using SurfPlayer.ViewModels;
using SurfPlayer.Views;

namespace SurfPlayer;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler(typeof(VlcVideoSurface), typeof(VlcVideoSurfaceHandler));
				handlers.AddHandler(typeof(GestureSurface), typeof(GestureSurfaceHandler));
			})
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("Inter-Regular.otf", "InterRegular");
				fonts.AddFont("Inter-Medium.otf", "InterMedium");
				fonts.AddFont("Inter-SemiBold.otf", "InterSemiBold");
				fonts.AddFont("Inter-Bold.otf", "InterBold");
			});

		Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("NoUnderline", (handler, view) =>
		{
			handler.PlatformView.BackgroundTintList =
				Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent);
		});

		LongPressGrid.RegisterHandler();

#if DEBUG
		builder.Logging.AddDebug();
#endif

		builder.Services.AddSingleton<SettingsService>();
		builder.Services.AddSingleton<DatabaseService>();
		builder.Services.AddSingleton<PermissionService>();
		builder.Services.AddSingleton<ThumbnailService>();
		builder.Services.AddSingleton<LibraryService>();
		builder.Services.AddSingleton<PlayerSession>();
		builder.Services.AddSingleton<AudioEngine>();
		builder.Services.AddSingleton<PlaylistService>();
		builder.Services.AddSingleton<VaultLockService>();
		builder.Services.AddSingleton<VaultService>();
		builder.Services.AddSingleton<ConverterEngine>();
		builder.Services.AddSingleton<MediaOpsService>();
		builder.Services.AddSingleton<RecycleBinService>();
		builder.Services.AddSingleton<BusyService>();
		builder.Services.AddSingleton<EqualizerStore>();
		builder.Services.AddSingleton<PlayerStyles>();

		builder.Services.AddSingleton<VideoLibraryViewModel>();
		builder.Services.AddSingleton<AudioLibraryViewModel>();
		builder.Services.AddSingleton<SettingsViewModel>();
		builder.Services.AddSingleton<VaultViewModel>();
		builder.Services.AddSingleton<ConverterViewModel>();
		builder.Services.AddTransient<PlayerViewModel>();
		builder.Services.AddTransient<RecycleBinViewModel>();

		builder.Services.AddTransient<ConverterView>();
		builder.Services.AddTransient<VaultView>();
		builder.Services.AddTransient<SettingsView>();
		builder.Services.AddTransient<MainPage>();
		builder.Services.AddTransient<PlayerPage>();
		builder.Services.AddTransient<NowPlayingPage>();
		builder.Services.AddTransient<EqualizerPage>();
		builder.Services.AddTransient<CarModePage>();
		builder.Services.AddSingleton<BackupService>();
		builder.Services.AddTransient<RingtoneCutPage>();
		builder.Services.AddTransient<StorageCleanerPage>();
		builder.Services.AddTransient<VaultPage>();
		builder.Services.AddTransient<RecycleBinPage>();
		builder.Services.AddTransient<MiniPlayerView>();

		return builder.Build();
	}
}
