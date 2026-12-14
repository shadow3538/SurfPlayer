using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SurfPlayer.Models;

[INotifyPropertyChanged]
public partial class GroupVm
{
	private readonly Action<GroupVm>? _onLongPress;

	[ObservableProperty] private bool _isChecked;
	[ObservableProperty] private bool _inSelectMode;

	public string CheckGlyph => IsChecked ? "check" : "select";
	partial void OnIsCheckedChanged(bool value) => OnPropertyChanged(nameof(CheckGlyph));

	private readonly Action<GroupVm> _onOpen;
	private readonly Action<GroupVm>? _onMenu;

	public GroupVm(string key, string title, string subtitle, string glyph, int count, Action<GroupVm> onOpen,
		Action<GroupVm>? onMenu = null, bool isPinned = false, bool isHidden = false,
		Action<GroupVm>? onLongPress = null)
	{
		_onLongPress = onLongPress;
		Key = key;
		Title = title;
		Subtitle = subtitle;
		Glyph = glyph;
		Count = count;
		_onOpen = onOpen;
		_onMenu = onMenu;
		IsPinned = isPinned;
		IsHidden = isHidden;
	}

	public string Key { get; }
	public string Title { get; }
	public string Subtitle { get; }
	public string Glyph { get; }
	public int Count { get; }
	public bool IsPinned { get; }
	public bool IsHidden { get; }
	public bool HasMenu => _onMenu is not null;

	public int NewCount { get; init; }
	public bool HasNew => NewCount > 0;

	public bool IsLast { get; init; }

	[RelayCommand]
	private void Open() => _onOpen(this);

	[RelayCommand]
	private void LongPress() => _onLongPress?.Invoke(this);

	[RelayCommand]
	private void Menu() => _onMenu?.Invoke(this);
}
