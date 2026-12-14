using Microsoft.Maui.Handlers;
using LibVLCSharp.Platforms.Android;

namespace SurfPlayer.Controls;

public class VlcVideoSurfaceHandler : ViewHandler<VlcVideoSurface, VideoView>
{
	public static IPropertyMapper<VlcVideoSurface, VlcVideoSurfaceHandler> PropertyMapper =
		new PropertyMapper<VlcVideoSurface, VlcVideoSurfaceHandler>(ViewMapper)
		{
			[nameof(VlcVideoSurface.MediaPlayer)] = MapMediaPlayer
		};

	public VlcVideoSurfaceHandler() : base(PropertyMapper)
	{
	}

	protected override VideoView CreatePlatformView() => new VideoView(Context);

	private static void MapMediaPlayer(VlcVideoSurfaceHandler handler, VlcVideoSurface view)
	{
		handler.PlatformView.MediaPlayer = view.MediaPlayer;
	}

	protected override void DisconnectHandler(VideoView platformView)
	{
		platformView.MediaPlayer = null;
		base.DisconnectHandler(platformView);
	}
}
