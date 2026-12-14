using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SurfPlayer.Models;

public partial class ChipVm : ObservableObject
{
	private readonly Action<int> _onTap;

	public ChipVm(string label, int value, Action<int> onTap)
	{
		Label = label;
		Value = value;
		_onTap = onTap;
	}

	public string Label { get; }
	public string? Glyph { get; set; }
	public int Value { get; }

	[ObservableProperty]
	private bool _isSelected;

	[RelayCommand]
	private void Tap() => _onTap(Value);
}
