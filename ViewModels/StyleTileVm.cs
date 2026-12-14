using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SurfPlayer.Controls;
using SurfPlayer.Services;

namespace SurfPlayer.ViewModels;

public partial class StyleTileVm : ObservableObject
{
	private readonly Action<int> _onTap;

	public StyleTileVm(PlayerStyle style, Action<int> onTap)
	{
		Id = style.Id;
		Name = style.Name;
		Background = Color.FromArgb(style.Top);
		Preview = new PlayerStyleDrawable { Style = style.Id };
		_onTap = onTap;
	}

	public int Id { get; }
	public string Name { get; }
	public Color Background { get; }
	public PlayerStyleDrawable Preview { get; }

	[ObservableProperty] private bool _isSelected;

	[RelayCommand] private void Tap() => _onTap(Id);
}
