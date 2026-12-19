using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SurfPlayer.ViewModels;

public partial class ShortcutVm : ObservableObject
{
	private static readonly Color Blue = Color.FromArgb("#6CB7FF");

	private readonly Action _action;

	public ShortcutVm(string id, string label, string glyph, Action action)
	{
		Id = id;
		Label = label;
		Glyph = glyph;
		_action = action;
	}

	public string Id { get; }
	public string Label { get; }
	public string Glyph { get; }
	public Action<ShortcutVm>? EnabledChanged { get; set; }

	public bool HasText => !string.IsNullOrEmpty(Text);
	public bool HasGlyph => !HasText;
	public Color IconColor => IsActive ? Blue : Colors.White;

	[ObservableProperty] [NotifyPropertyChangedFor(nameof(HasText), nameof(HasGlyph))] private string? _text;
	[ObservableProperty] [NotifyPropertyChangedFor(nameof(IconColor))] private bool _isActive;
	[ObservableProperty] private bool _isEnabled = true;

	partial void OnIsEnabledChanged(bool value) => EnabledChanged?.Invoke(this);

	[RelayCommand]
	private void Tap() => _action();
}
