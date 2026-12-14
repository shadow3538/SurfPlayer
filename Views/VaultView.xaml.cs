using SurfPlayer.ViewModels;

namespace SurfPlayer.Views;

public partial class VaultView : ContentView
{
	public event EventHandler? BackRequested;

	public VaultView(VaultViewModel vm)
	{
		InitializeComponent();
		BindingContext = vm;
	}

	private void OnBackClicked(object? sender, EventArgs e) => BackRequested?.Invoke(this, EventArgs.Empty);
}
