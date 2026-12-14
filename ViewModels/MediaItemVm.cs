using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SurfPlayer.Models;
using SurfPlayer.Services;

namespace SurfPlayer.ViewModels;

public partial class MediaItemVm : ObservableObject
{
	private readonly ThumbnailService _thumbs;
	private readonly Action<MediaItemVm> _onOpen;
	private readonly Action<MediaItemVm> _onMenu;
	private readonly Action<MediaItemVm>? _onLongPress;
	private bool _thumbRequested;
	private ImageSource? _thumbnail;
	private readonly ViewFields _fields;
	private readonly bool _lengthOverThumb;

	public MediaItemVm(MediaItem model, ThumbnailService thumbs, Action<MediaItemVm> onOpen, Action<MediaItemVm> onMenu,
		Action<MediaItemVm>? onLongPress = null, ViewFields fields = ViewFields.Default, bool lengthOverThumb = true)
	{
		_fields = fields;
		_lengthOverThumb = lengthOverThumb;
		_onMenu = onMenu;
		_onLongPress = onLongPress;
		Model = model;
		_thumbs = thumbs;
		_onOpen = onOpen;
	}

	public MediaItem Model { get; }

	[ObservableProperty]
	private bool _isChecked;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(ShowMenuButton))]
	private bool _inSelectMode;

	public bool ShowMenuButton => !InSelectMode;

	public bool IsVideo => Model.Kind == (int)MediaKind.Video;
	public string Title => IsVideo && _fields.HasFlag(ViewFields.Extension)
		? Model.Title + System.IO.Path.GetExtension(Model.Path)
		: Model.Title;
	public bool ShowDurationBadge => IsVideo && _lengthOverThumb && _fields.HasFlag(ViewFields.Length);
	public string PlaceholderGlyph => IsVideo ? "play" : "audio";
	public double ThumbWidth => IsVideo ? 116 : 68;

	public string DurationText => FormatDuration(Model.DurationMs);

	public string Subtitle
	{
		get
		{
			if (IsVideo)
			{
				var parts = new List<string>();
				if (!_lengthOverThumb && _fields.HasFlag(ViewFields.Length)) parts.Add(DurationText);
				var res = ResolutionText;
				if (res.Length > 0 && _fields.HasFlag(ViewFields.Resolution)) parts.Add(res);
				if (_fields.HasFlag(ViewFields.Size)) parts.Add(FormatSize(Model.SizeBytes));
				if (_fields.HasFlag(ViewFields.Date)) parts.Add(DateText);
				if (_fields.HasFlag(ViewFields.Played) && Model.LastPlayedUnix > 0)
					parts.Add("▶ " + DateTimeOffset.FromUnixTimeSeconds(Model.LastPlayedUnix).LocalDateTime
						.ToString("dd MMM", CultureInfo.InvariantCulture));
				if (_fields.HasFlag(ViewFields.Path)) parts.Add(Model.FolderPath);
				return string.Join(" • ", parts);
			}

			var who = string.IsNullOrEmpty(Model.Artist) ? Model.FolderName : Model.Artist;
			return $"{who} • {DurationText}";
		}
	}

	public double Progress =>
		Model.DurationMs > 0 ? Math.Clamp((double)Model.LastPositionMs / Model.DurationMs, 0, 1) : 0;

	public bool HasProgress => IsVideo && Progress > 0.01;

	public ImageSource? Thumbnail
	{
		get
		{
			if (!_thumbRequested && (!IsVideo || _fields.HasFlag(ViewFields.Thumbnail)))
			{
				_thumbRequested = true;
				_ = LoadThumbnailAsync();
			}
			return _thumbnail;
		}
	}

	private async Task LoadThumbnailAsync()
	{
		var path = await _thumbs.GetAsync(Model);
		if (path is null)
			return;

		MainThread.BeginInvokeOnMainThread(() =>
		{
			_thumbnail = ImageSource.FromFile(path);
			OnPropertyChanged(nameof(Thumbnail));
		});
	}

	public void RefreshProgress()
	{
		OnPropertyChanged(nameof(Progress));
		OnPropertyChanged(nameof(HasProgress));
	}

	[RelayCommand]
	private void Play() => _onOpen(this);

	[RelayCommand]
	private void Menu() => _onMenu(this);

	[RelayCommand]
	private void LongPress() => _onLongPress?.Invoke(this);

	public bool IsNew => IsVideo && Model.PlayCount == 0 && Model.LastPositionMs < 5000;

	private string DateText =>
		DateTimeOffset.FromUnixTimeSeconds(Model.DateAddedUnix).LocalDateTime
			.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);

	private string ResolutionText
	{
		get
		{
			var side = Math.Min(Model.Width, Model.Height);
			if (side <= 0) return "";
			return side switch
			{
				>= 2160 => "4K",
				>= 1440 => "2K",
				>= 1080 => "1080p",
				>= 720 => "720p",
				>= 480 => "480p",
				_ => $"{side}p"
			};
		}
	}

	public static string FormatDuration(long ms)
	{
		if (ms <= 0) return "0:00";
		var t = TimeSpan.FromMilliseconds(ms);
		return t.TotalHours >= 1
			? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}"
			: $"{t.Minutes}:{t.Seconds:00}";
	}

	public static string FormatSize(long bytes)
	{
		const double kb = 1024, mb = kb * 1024, gb = mb * 1024;
		if (bytes >= gb) return $"{bytes / gb:0.0} GB";
		if (bytes >= mb) return $"{bytes / mb:0} MB";
		if (bytes >= kb) return $"{bytes / kb:0} KB";
		return $"{bytes} B";
	}
}
