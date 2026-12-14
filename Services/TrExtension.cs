using Microsoft.Maui.Controls.Xaml;

namespace SurfPlayer.Services;

[ContentProperty(nameof(Text))]
[AcceptEmptyServiceProvider]
public class TrExtension : IMarkupExtension<string>
{
	public string Text { get; set; } = "";

	public string ProvideValue(IServiceProvider serviceProvider) => Loc.T(Text);

	object IMarkupExtension.ProvideValue(IServiceProvider serviceProvider) => ProvideValue(serviceProvider);
}
