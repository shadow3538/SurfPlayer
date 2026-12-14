using SurfPlayer.ViewModels;

namespace SurfPlayer.Views;

public partial class ConverterView : ContentView
{
	public ConverterView(ConverterViewModel vm)
	{
		InitializeComponent();
		BindingContext = vm;
	}
}
