using SurfPlayer.Services;

namespace SurfPlayer.Views;

public partial class CarModePage : ContentPage
{
	public CarModePage(AudioEngine engine)
	{
		InitializeComponent();
		BindingContext = engine;
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		DeviceDisplay.Current.KeepScreenOn = true;
	}

	protected override void OnDisappearing()
	{
		base.OnDisappearing();
		DeviceDisplay.Current.KeepScreenOn = false;
	}

	private async void OnBack(object? sender, EventArgs e)
	{
		try { await Shell.Current.GoToAsync(".."); } catch { }
	}
}
