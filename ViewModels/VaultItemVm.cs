using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SurfPlayer.Models;
using SurfPlayer.Services;

namespace SurfPlayer.ViewModels;

public partial class VaultItemVm : ObservableObject
{
	private readonly Action<VaultItemVm> _onPlay;
	private readonly Action<VaultItemVm> _onMenu;
	private readonly Action<VaultItemVm>? _onLongPress;

	public VaultItemVm(VaultItem model, Action<VaultItemVm> onPlay, Action<VaultItemVm> onMenu,
		Action<VaultItemVm>? onLongPress = null)
	{
		Model = model;
		_onPlay = onPlay;
		_onMenu = onMenu;
		_onLongPress = onLongPress;
	}

	[ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowMenuButton))]
	private bool _inSelectMode;

	[ObservableProperty] [NotifyPropertyChangedFor(nameof(CheckGlyph))]
	private bool _isChecked;

	public bool ShowMenuButton => !InSelectMode;
	public string CheckGlyph => IsChecked ? "box_check" : "box";

	public VaultItem Model { get; }
	public string Title => Path.GetFileNameWithoutExtension(Model.OriginalName);
	public string Glyph => Model.Kind == (int)MediaKind.Audio ? "audio" : "play";
	public string DurationText => MediaItemVm.FormatDuration(Model.DurationMs);

	public string Subtitle
	{
		get
		{
			var side = Math.Min(Model.Width, Model.Height);
			var res = side switch { >= 2160 => "4K", >= 1080 => "1080p", >= 720 => "720p", >= 480 => "480p", > 0 => $"{side}p", _ => "" };
			return res.Length > 0
				? $"{res} • {MediaItemVm.FormatSize(Model.SizeBytes)}"
				: MediaItemVm.FormatSize(Model.SizeBytes);
		}
	}

	public double Progress =>
		Model.DurationMs > 0 ? Math.Clamp((double)Model.LastPositionMs / Model.DurationMs, 0, 1) : 0;
	public bool HasProgress => Progress > 0.01;

	public ImageSource? Thumbnail
	{
		get
		{
			var path = VaultService.ThumbOf(Model);
			return File.Exists(path) ? ImageSource.FromFile(path) : null;
		}
	}

	[RelayCommand] private void Play() => _onPlay(this);
	[RelayCommand] private void Menu() => _onMenu(this);
	[RelayCommand] private void LongPress() => _onLongPress?.Invoke(this);
}

public partial class PickRowVm : MediaItemVm
{
	private readonly Action _onToggled;

	public PickRowVm(MediaItem model, ThumbnailService thumbs, Action onToggled)
		: base(model, thumbs, _ => { }, _ => { })
	{
		_onToggled = onToggled;
	}

	[ObservableProperty]
	private bool _isSelected;

	partial void OnIsSelectedChanged(bool value) => _onToggled();

	[RelayCommand]
	private void Toggle() => IsSelected = !IsSelected;
}
