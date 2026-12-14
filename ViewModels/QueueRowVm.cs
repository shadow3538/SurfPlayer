using CommunityToolkit.Mvvm.Input;

namespace SurfPlayer.ViewModels;

public partial class QueueRowVm
{
	private readonly Action _onTap;

	public QueueRowVm(string title, string subtitle, bool isCurrent, Action onTap)
	{
		Title = title;
		Subtitle = subtitle;
		IsCurrent = isCurrent;
		_onTap = onTap;
	}

	public string Title { get; }
	public string Subtitle { get; }
	public bool IsCurrent { get; }

	[RelayCommand]
	private void Tap() => _onTap();
}
