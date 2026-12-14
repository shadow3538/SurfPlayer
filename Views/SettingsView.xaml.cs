using SurfPlayer.ViewModels;

namespace SurfPlayer.Views;

public partial class SettingsView : ContentView
{
	private readonly HashSet<int> _built = new();

	public SettingsView(SettingsViewModel vm)
	{
		InitializeComponent();
		BindingContext = vm;
		vm.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == nameof(SettingsViewModel.Category)) BuildCategory(vm.Category);
		};
		BuildCategory(vm.Category);
		_ = vm.LoadInfoCommand.ExecuteAsync(null);
	}

	private void BuildCategory(int n)
	{
		if (n == 0 || !_built.Add(n)) return;
		if (Resources[$"Cat{n}"] is DataTemplate template && template.CreateContent() is View view)
			Host.Children.Add(view);
	}
}
