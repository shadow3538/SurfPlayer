using LibVLCSharp.Shared;

namespace SurfPlayer.Controls;

public class VlcVideoSurface : View
{
	public static readonly BindableProperty MediaPlayerProperty = BindableProperty.Create(
		nameof(MediaPlayer), typeof(MediaPlayer), typeof(VlcVideoSurface), null,
		propertyChanged: (b, _, _) => ((VlcVideoSurface)b).Handler?.UpdateValue(nameof(MediaPlayer)));

	public MediaPlayer? MediaPlayer
	{
		get => (MediaPlayer?)GetValue(MediaPlayerProperty);
		set => SetValue(MediaPlayerProperty, value);
	}
}
