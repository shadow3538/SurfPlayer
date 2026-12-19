using System.Text.Json;
using SurfPlayer.Models;

namespace SurfPlayer.Services;

public partial class AudioEngine
{
	private const string QueueKey = "audio_queue";
	private const string PositionKey = "audio_position";

	private bool _restored;
	private long _lastSessionSave;

	public MediaItem? CurrentItem => Current;

	private sealed record SavedQueue(List<long[]> Items, List<int> Order);
	private sealed record SavedPosition(int QueueIndex, long PositionMs, bool Shuffle, int Repeat);

	private void SaveQueue()
	{
		try
		{
			var items = _queue.Select(i => new long[] { i.Kind, i.MediaStoreId }).ToList();
			Preferences.Set(QueueKey, JsonSerializer.Serialize(new SavedQueue(items, _order)));
		}
		catch { }
		SavePosition();
	}

	private static void ForgetSession()
	{
		Preferences.Remove(QueueKey);
		Preferences.Remove(PositionKey);
	}

	private void SavePosition()
	{
		if (_cursor < 0 || _cursor >= _order.Count) return;
		try
		{
			_lastSessionSave = Environment.TickCount64;
			Preferences.Set(PositionKey, JsonSerializer.Serialize(
				new SavedPosition(_order[_cursor], PositionMs, Shuffle, (int)Repeat)));
		}
		catch { }
	}

	public async Task RestoreAsync(LibraryService library)
	{
		if (HasMedia) return;
		try
		{
			var queue = JsonSerializer.Deserialize<SavedQueue>(Preferences.Get(QueueKey, "null"));
			var position = JsonSerializer.Deserialize<SavedPosition>(Preferences.Get(PositionKey, "null"));
			if (queue is null || position is null || queue.Items.Count == 0) return;

			var found = new Dictionary<(long, long), MediaItem>();
			foreach (var kind in queue.Items.Select(i => i[0]).Distinct())
				foreach (var item in await library.GetAsync((MediaKind)kind))
					found[(kind, item.MediaStoreId)] = item;

			if (HasMedia) return;

			var newIndex = new Dictionary<int, int>();
			var items = new List<MediaItem>();
			for (var i = 0; i < queue.Items.Count; i++)
			{
				if (!found.TryGetValue((queue.Items[i][0], queue.Items[i][1]), out var item)) continue;
				newIndex[i] = items.Count;
				items.Add(item);
			}
			var order = queue.Order.Where(newIndex.ContainsKey).Select(i => newIndex[i]).ToList();
			if (order.Count == 0) return;

			Shuffle = position.Shuffle;
			Repeat = (AudioRepeat)Math.Clamp(position.Repeat, 0, 2);

			_queue.Clear();
			_queue.AddRange(items);
			_order = order;
			var same = newIndex.TryGetValue(position.QueueIndex, out var current);
			_cursor = same ? Math.Max(0, order.IndexOf(current)) : 0;

			var track = Current!;
			_restored = true;
			Title = track.Title;
			Subtitle = track.Kind == (int)MediaKind.Video || string.IsNullOrEmpty(track.Artist) ? track.FolderName : track.Artist;
			LengthMs = track.DurationMs;
			PositionMs = same ? position.PositionMs : 0;
			Progress = LengthMs > 0 ? Math.Clamp((double)PositionMs / LengthMs, 0, 1) : 0;
			PositionText = ViewModels.PlayerViewModel.FormatTime(PositionMs);
			LengthText = ViewModels.PlayerViewModel.FormatTime(LengthMs);
			HasMedia = true;
			RaiseState();
			_ = LoadArtAsync(track);
		}
		catch (Exception ex)
		{
			System.Diagnostics.Debug.WriteLine(ex);
		}
	}
}
