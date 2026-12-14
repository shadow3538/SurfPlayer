using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SurfPlayer.Models;
using SurfPlayer.Services;

namespace SurfPlayer.ViewModels;

public enum ConvertStage { Pick, Setup, Running, Done }

public partial class SourceRowVm : ObservableObject
{
	private readonly Action<SourceRowVm> _onRemove;

	public SourceRowVm(MediaItem model, Action<SourceRowVm> onRemove)
	{
		Model = model;
		_onRemove = onRemove;
	}

	public MediaItem Model { get; }
	public string Title => Model.Title;
	public string Subtitle => $"{MediaItemVm.FormatDuration(Model.DurationMs)} • {FormatSize(Model.SizeBytes)}";

	private static string FormatSize(long bytes)
	{
		var mb = bytes / 1_000_000.0;
		return mb >= 1000 ? $"{mb / 1000:0.0} GB" : mb >= 10 ? $"{mb:0} MB" : $"{mb:0.0} MB";
	}

	[RelayCommand] private void Remove() => _onRemove(this);
}

public partial class ConverterViewModel : ObservableObject
{
	private readonly ConverterEngine _engine;
	private readonly LibraryService _library;
	private readonly ThumbnailService _thumbs;
	private readonly PermissionService _permissions;

	private readonly List<MediaItem> _sources = new();
	private double _sourceFps = 30;
	private int _sourceAudioKbps = 128;
	private DateTime _startedAt;

	private int _resolution;
	private int _fps;
	private int _quality = 1;
	private int _audio = 128;
	private int _audioFormat;
	private int _audioKbps = 192;

	public ConverterViewModel(ConverterEngine engine, LibraryService library, ThumbnailService thumbs, PermissionService permissions)
	{
		_engine = engine;
		_library = library;
		_thumbs = thumbs;
		_permissions = permissions;

		ModeChips = Group(new[] { 0, 1, 2 }, v => v switch { 0 => Loc.T("Convert Video"), 1 => Loc.T("Audio Only"), _ => Loc.T("Quick Trim") }, 0, v => Mode = (ConvertMode)v);
		BatchModeChips = Group(new[] { 0, 1 }, v => v == 0 ? Loc.T("Convert Video") : Loc.T("Audio Only"), 0, v => Mode = (ConvertMode)v);
		ResolutionChips = Group(new[] { 0, 1080, 720, 480, 360, 240 }, v => v == 0 ? Loc.T("Original") : $"{v}p", 0, v => { _resolution = v; Recalc(); });
		FpsChips = Group(new[] { 0, 60, 30, 24, 15 }, v => v == 0 ? Loc.T("Original") : $"{v} fps", 0, v => { _fps = v; Recalc(); });
		QualityChips = Group(new[] { 0, 1, 2 }, v => v switch { 0 => Loc.T("Low"), 1 => Loc.T("Medium"), _ => Loc.T("High") }, 1, v => { _quality = v; Recalc(); });
		AudioChips = Group(new[] { 64, 128, 192, 320, 0, -1 }, v => v switch { 0 => Loc.T("Original"), -1 => Loc.T("Mute"), _ => $"{v} kbps" }, 128, v => { _audio = v; Recalc(); });
		AudioFormatChips = Group(new[] { 0, 1 }, v => v == 0 ? "MP3" : "M4A (AAC)", 0, v => { _audioFormat = v; });
		AudioKbpsChips = Group(new[] { 64, 128, 192, 320 }, v => $"{v} kbps", 192, v => { _audioKbps = v; Recalc(); });

		_engine.ProgressChanged += OnEngineProgress;
	}

	public IReadOnlyList<ChipVm> ModeChips { get; }
	public IReadOnlyList<ChipVm> BatchModeChips { get; }
	public IReadOnlyList<ChipVm> ResolutionChips { get; }
	public IReadOnlyList<ChipVm> FpsChips { get; }
	public IReadOnlyList<ChipVm> QualityChips { get; }
	public IReadOnlyList<ChipVm> AudioChips { get; }
	public IReadOnlyList<ChipVm> AudioFormatChips { get; }
	public IReadOnlyList<ChipVm> AudioKbpsChips { get; }

	[ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowPick), nameof(ShowSetup), nameof(ShowRunning), nameof(ShowDone))]
	private ConvertStage _stage = ConvertStage.Pick;

	[ObservableProperty] [NotifyPropertyChangedFor(nameof(IsVideoMode), nameof(IsAudioMode), nameof(IsCopyMode))]
	private ConvertMode _mode = ConvertMode.Video;

	[ObservableProperty] private IReadOnlyList<SourceRowVm> _sourceRows = Array.Empty<SourceRowVm>();
	[ObservableProperty] private string _sourceSummary = "";
	[ObservableProperty] private bool _isPicking;
	[ObservableProperty] private IReadOnlyList<PickRowVm> _pickRows = Array.Empty<PickRowVm>();
	[ObservableProperty] private string _pickSummary = "";
	[ObservableProperty] private bool _canConfirmPick;
	[ObservableProperty] private double _startFraction;
	[ObservableProperty] private double _endFraction = 1;
	[ObservableProperty] private string _startText = "0:00";
	[ObservableProperty] private string _endText = "0:00";
	[ObservableProperty] private string _trimText = "";
	[ObservableProperty] private string _estimateText = "";
	[ObservableProperty] private string _savingText = "";
	[ObservableProperty] private string _warningText = "";
	[ObservableProperty] private string _detailText = "";
	[ObservableProperty] private double _progress;
	[ObservableProperty] private string _progressText = "";
	[ObservableProperty] private string _runningName = "";
	[ObservableProperty] private string _etaText = "";
	[ObservableProperty] private string _resultTitle = "";
	[ObservableProperty] private string _resultDetail = "";
	[ObservableProperty] private bool _resultOk;

	public bool HasWarning => !string.IsNullOrEmpty(WarningText);
	partial void OnWarningTextChanged(string value) => OnPropertyChanged(nameof(HasWarning));

	public bool IsSingle => _sources.Count == 1;
	public bool IsBatch => _sources.Count > 1;
	public bool ShowPick => Stage == ConvertStage.Pick;
	public bool ShowSetup => Stage == ConvertStage.Setup;
	public bool ShowRunning => Stage == ConvertStage.Running;
	public bool ShowDone => Stage == ConvertStage.Done;
	public bool IsVideoMode => Mode == ConvertMode.Video;
	public bool IsAudioMode => Mode == ConvertMode.Audio;
	public bool IsCopyMode => Mode == ConvertMode.TrimCopy;

	partial void OnModeChanged(ConvertMode value) => Recalc();

	partial void OnStartFractionChanged(double value)
	{
		if (value > EndFraction - 0.002) EndFraction = Math.Min(1, value + 0.002);
		Recalc();
	}

	partial void OnEndFractionChanged(double value)
	{
		if (value < StartFraction + 0.002) StartFraction = Math.Max(0, value - 0.002);
		Recalc();
	}

	public void AddSources(IEnumerable<MediaItem> items)
	{
		foreach (var item in items)
			if (_sources.All(s => s.MediaStoreId != item.MediaStoreId))
				_sources.Add(item);

		if (_sources.Count == 0) return;

		if (_sources.Count > 1 && Mode == ConvertMode.TrimCopy) Mode = ConvertMode.Video;

		StartFraction = 0;
		EndFraction = 1;
		_sourceFps = 30;
		_sourceAudioKbps = 128;
		RefreshSources();
		if (Stage == ConvertStage.Pick || Stage == ConvertStage.Done) Stage = ConvertStage.Setup;
		Recalc();

		if (_sources.Count == 1) _ = DetectFpsAsync(_sources[0]);
	}

	private void RefreshSources()
	{
		SourceRows = _sources.Select(s => new SourceRowVm(s, RemoveSource)).ToList();
		var total = _sources.Sum(s => s.SizeBytes);
		SourceSummary = _sources.Count == 1
			? $"{_sources[0].Title}\n{MediaItemVm.FormatDuration(_sources[0].DurationMs)} • {FormatMb(total / 1_000_000.0)}"
			: Loc.F("{0} videos • Total {1}", _sources.Count, FormatMb(total / 1_000_000.0));
		OnPropertyChanged(nameof(IsSingle));
		OnPropertyChanged(nameof(IsBatch));
	}

	private void RemoveSource(SourceRowVm row)
	{
		_sources.RemoveAll(s => s.MediaStoreId == row.Model.MediaStoreId);
		if (_sources.Count == 0)
		{
			Stage = ConvertStage.Pick;
			RefreshSources();
			return;
		}
		if (_sources.Count > 1 && Mode == ConvertMode.TrimCopy) Mode = ConvertMode.Video;
		RefreshSources();
		Recalc();
		if (_sources.Count == 1) _ = DetectFpsAsync(_sources[0]);
	}

	[RelayCommand]
	private async Task OpenPickAsync()
	{
		if (!await _permissions.IsGrantedAsync(MediaKind.Video))
			await _permissions.RequestAsync(MediaKind.Video);

		try
		{
			var videos = await _library.GetAsync(MediaKind.Video);
			PickRows = videos
				.Where(v => _sources.All(s => s.MediaStoreId != v.MediaStoreId))
				.OrderByDescending(v => v.DateAddedUnix)
				.Select(v => new PickRowVm(v, _thumbs, UpdatePickSummary))
				.ToList();
			UpdatePickSummary();
		}
		catch (Exception ex)
		{
			Toaster.Show(Loc.T("Could not load the list: ") + ex.Message);
			return;
		}
		IsPicking = true;
	}

	private void UpdatePickSummary()
	{
		var selected = PickRows.Where(r => r.IsSelected).ToList();
		CanConfirmPick = selected.Count > 0;
		PickSummary = selected.Count == 0
			? Loc.T("Select one or more videos")
			: Loc.F("{0} selected • {1}", selected.Count, FormatMb(selected.Sum(r => r.Model.SizeBytes) / 1_000_000.0));
	}

	[RelayCommand] private void ClosePick() => IsPicking = false;

	[RelayCommand]
	private void ConfirmPick()
	{
		var chosen = PickRows.Where(r => r.IsSelected).Select(r => r.Model).ToList();
		IsPicking = false;
		AddSources(chosen);
	}

	private async Task DetectFpsAsync(MediaItem item)
	{
		var detected = await Task.Run(() =>
		{
			var fps = 30.0;
			var audioKbps = 128;
			var foundAudio = false;
			var inspected = false;
			var extractor = new Android.Media.MediaExtractor();
			try
			{
				if (!string.IsNullOrWhiteSpace(item.Path) && File.Exists(item.Path))
					extractor.SetDataSource(item.Path);
				else
				{
					var uri = Android.Content.ContentUris.WithAppendedId(
						Android.Provider.MediaStore.Video.Media.ExternalContentUri!, item.MediaStoreId);
					extractor.SetDataSource(Android.App.Application.Context, uri, null);
				}
				inspected = true;

				for (var i = 0; i < extractor.TrackCount; i++)
				{
					var format = extractor.GetTrackFormat(i);
					var mime = format.GetString("mime") ?? "";
					if (mime.StartsWith("video", StringComparison.OrdinalIgnoreCase))
					{
						try
						{
							if (format.ContainsKey("frame-rate"))
								fps = format.GetInteger("frame-rate");
						}
						catch { }
					}
					else if (mime.StartsWith("audio", StringComparison.OrdinalIgnoreCase))
					{
						foundAudio = true;
						try
						{
							if (format.ContainsKey("bitrate"))
								audioKbps = Math.Clamp(format.GetInteger("bitrate") / 1000, 32, 1536);
						}
						catch { }
					}
				}
			}
			catch { }
			finally
			{
				try { extractor.Release(); } catch { }
			}
			if (inspected && !foundAudio) audioKbps = 0;
			return (fps, audioKbps);
		});

		if (_sources.Count == 1 && ReferenceEquals(_sources[0], item))
		{
			if (detected.fps >= 5 && detected.fps <= 240) _sourceFps = detected.fps;
			_sourceAudioKbps = detected.audioKbps;
			MainThread.BeginInvokeOnMainThread(Recalc);
		}
	}

	private double TotalSec => _sources.Count == 1 ? Math.Max(1, _sources[0].DurationMs / 1000.0) : 1;
	private double TrimStartSec => IsSingle ? TotalSec * StartFraction : 0;
	private double TrimSec => IsSingle ? Math.Max(0.1, TotalSec * (EndFraction - StartFraction)) : 1;

	private static int BaseKbps(int shortSide) => shortSide switch
	{
		<= 240 => 400,
		<= 360 => 700,
		<= 480 => 1000,
		<= 720 => 2500,
		<= 1080 => 5000,
		<= 1440 => 9000,
		_ => 18000
	};

	private static double FpsFactor(double fps) => fps switch
	{
		>= 50 => 1.5,
		>= 40 => 1.3,
		>= 27 => 1.0,
		>= 22 => 0.85,
		>= 14 => 0.6,
		_ => 0.5
	};

	private static int ShortOf(MediaItem it) => Math.Min(it.Width, it.Height) <= 0 ? 720 : Math.Min(it.Width, it.Height);

	private double FpsFor(MediaItem it)
	{
		var src = IsSingle ? _sourceFps : 30;
		return _fps == 0 ? src : Math.Min(_fps, src);
	}

	private (int videoKbps, int audioKbps) RatesFor(MediaItem it, double durSec)
	{
		if (Mode == ConvertMode.Audio) return (0, _audioKbps);

		var audio = _audio switch
		{
			-1 => 0,
			0 => _sourceAudioKbps,
			var a => a
		};
		var srcShort = ShortOf(it);
		var effShort = _resolution == 0 ? srcShort : Math.Min(_resolution, srcShort);

		var baseKbps = BaseKbps(effShort) * FpsFactor(FpsFor(it));
		baseKbps *= _quality switch { 0 => 0.6, 2 => 1.5, _ => 1.0 };
		var video = (int)Math.Round(baseKbps);

		return (video, audio);
	}

	private double DurationOf(MediaItem it) => IsSingle ? TrimSec : Math.Max(1, it.DurationMs / 1000.0);

	private void Recalc()
	{
		if (_sources.Count == 0) return;

		if (IsSingle)
		{
			StartText = Fmt(TrimStartSec);
			EndText = Fmt(TotalSec * EndFraction);
			TrimText = Loc.F("Selected duration: {0}", Fmt(TrimSec));
		}

		double estMb = 0, origMb = 0;
		var warning = "";
		var detail = "";

		foreach (var it in _sources)
		{
			var dur = DurationOf(it);
			origMb += it.SizeBytes / 1_000_000.0 * (IsSingle ? TrimSec / TotalSec : 1);

			if (Mode == ConvertMode.TrimCopy)
			{
				estMb += it.SizeBytes / 1_000_000.0 * (TrimSec / TotalSec);
			}
			else
			{
				var (v, a) = RatesFor(it, dur);
				estMb += (v + a) * dur / 8000 * 1.015;
			}
		}

		var first = _sources[0];
		if (Mode == ConvertMode.TrimCopy)
		{
			detail = Loc.T("The video will be trimmed without re-encoding, so quality is preserved. Cuts are keyframe-based and may be slightly off.");
		}
		else
		{
			var (v, a) = RatesFor(first, DurationOf(first));
			if (Mode == ConvertMode.Audio)
				detail = Loc.F("Audio {0} kbps", a);
			else
			{
				var effShort = _resolution == 0 ? ShortOf(first) : Math.Min(_resolution, ShortOf(first));
				var audioLabel = _audio == -1 ? Loc.T("Mute") : _audio == 0 ? Loc.T("Original") : a + " kbps";
				detail = Loc.F("Video ≈ {0} kbps • Audio {1} • {2}p • {3:0} fps", v, audioLabel, effShort, FpsFor(first));
				if (IsBatch) detail += Loc.T(" (per video)");

				if (estMb > origMb * 1.05)
					warning = Loc.T("The output may be larger than the source. Lower the resolution or quality.");
			}
		}

		EstimateText = IsBatch ? Loc.F("Total ≈ {0}", FormatMb(estMb)) : $"≈ {FormatMb(estMb)}";
		if (origMb > 0)
		{
			var saving = (1 - estMb / origMb) * 100;
			SavingText = saving >= 0
				? Loc.F("About {1:0}% smaller than the original {0}", FormatMb(origMb), saving)
				: Loc.F("About {1:0}% larger than the original {0}", FormatMb(origMb), -saving);
		}
		DetailText = detail;
		WarningText = warning;
	}

	[RelayCommand]
	private async Task StartAsync()
	{
		if (_sources.Count == 0 || _engine.IsRunning) return;

		_ = _permissions.RequestNotificationsAsync();

		var jobs = new List<ConvertJob>();
		foreach (var it in _sources)
		{
			var dur = DurationOf(it);
			var (v, a) = RatesFor(it, dur);
			var portrait = it.Height > it.Width;
			var srcShort = ShortOf(it);
			var shortSide = Mode == ConvertMode.Video && _resolution > 0 && _resolution < srcShort ? _resolution : 0;
			var srcFps = IsSingle ? _sourceFps : 30;
			var fps = Mode == ConvertMode.Video && _fps > 0 && _fps < srcFps ? _fps : 0;

			var tag = Mode switch
			{
				ConvertMode.Audio => "audio",
				ConvertMode.TrimCopy => "trim",
				_ => shortSide > 0 ? $"{shortSide}p" : "converted"
			};

			var outputAudioKbps = Mode == ConvertMode.Audio ? _audioKbps : _audio;
			jobs.Add(new ConvertJob(it, Mode, TrimStartSec, dur, shortSide, portrait, fps,
				v, outputAudioKbps,
				_audioFormat == 0, tag));
		}

		Progress = 0;
		ProgressText = Loc.T("Starting...");
		RunningName = "";
		EtaText = "";
		_startedAt = DateTime.UtcNow;
		Stage = ConvertStage.Running;

		_engine.BeginBatch(jobs.Count);
		List<(MediaItem item, ConvertOutcome outcome)> results;
		try
		{
			results = await Task.Run(async () =>
			{
				var list = new List<(MediaItem item, ConvertOutcome outcome)>();
				for (var i = 0; i < jobs.Count; i++)
				{
					if (_engine.CancelRequested) break;
					var outcome = await _engine.RunAsync(jobs[i], i);
					list.Add((jobs[i].Source, outcome));
				}
				return list;
			});
		}
		catch (Exception ex)
		{
			Toaster.Show(Loc.T("Could not start conversion: ") + ex.Message);
			Stage = ConvertStage.Setup;
			return;
		}
		finally
		{
			_engine.EndBatch();
		}

		var done = results.Where(r => r.outcome.Success).ToList();
		var failed = results.Where(r => !r.outcome.Success && !r.outcome.Cancelled).ToList();
		var cancelled = _engine.CancelRequested;

		if (done.Count == 0 && cancelled)
		{
			Toaster.Show(Loc.T("Conversion cancelled"));
			Stage = ConvertStage.Setup;
			return;
		}

		var origMb = done.Sum(r => r.item.SizeBytes *
			(Mode == ConvertMode.TrimCopy && IsSingle ? TrimSec / TotalSec : 1.0)) / 1_000_000.0;
		var newMb = done.Sum(r => r.outcome.OutputBytes) / 1_000_000.0;
		var where = Mode == ConvertMode.Audio ? "Music/SurfPlayer" : "Movies/SurfPlayer";

		ResultOk = done.Count > 0;
		ResultTitle = failed.Count == 0 && !cancelled
			? Loc.T("Conversion complete")
			: Loc.F("{0} completed", done.Count) + (failed.Count > 0 ? Loc.F(", {0} failed", failed.Count) : "") + (cancelled ? Loc.T(" (cancelled)") : "");

		var detail = done.Count == 1
			? Loc.F("{0}\n{1} → {2}\nSaved to: {3}", done[0].outcome.DisplayName, FormatMb(origMb), FormatMb(newMb), where)
			: Loc.F("{0} → {1}\nSaved to: {2}", FormatMb(origMb), FormatMb(newMb), where);
		if (failed.Count > 0)
			detail += Loc.T("\nFailed: ") + string.Join(", ", failed.Take(3).Select(f => f.item.Title)) + (failed.Count > 3 ? "..." : "") +
			          (failed[0].outcome.Error is { } err ? $"\n{err}" : "");
		ResultDetail = detail;
		Stage = ConvertStage.Done;
	}

	[RelayCommand] private void Cancel() => _engine.Cancel();

	[RelayCommand] private void GoHome() => AppNav.GoToTab(0);
	[RelayCommand] private void Again() => Stage = ConvertStage.Setup;

	[RelayCommand]
	private void NewFile()
	{
		_sources.Clear();
		RefreshSources();
		Stage = ConvertStage.Pick;
	}

	private void OnEngineProgress()
	{
		if (!_engine.IsRunning) return;
		Progress = _engine.Progress;
		ProgressText = $"{(int)Math.Round(_engine.Progress * 100)}%";
		RunningName = _engine.CurrentName;
		if (_engine.Progress > 0.03)
		{
			var elapsed = DateTime.UtcNow - _startedAt;
			var remaining = TimeSpan.FromSeconds(elapsed.TotalSeconds * (1 - _engine.Progress) / _engine.Progress);
			EtaText = Loc.F("About {0} remaining", Fmt(remaining.TotalSeconds));
		}
	}

	public bool HandleBack()
	{
		if (IsPicking) { IsPicking = false; return true; }
		if (Stage == ConvertStage.Running) return true;
		if (Stage == ConvertStage.Done) { Stage = ConvertStage.Setup; return true; }
		if (Stage == ConvertStage.Setup) { Stage = ConvertStage.Pick; return true; }
		return false;
	}

	private static string Fmt(double seconds)
	{
		var t = TimeSpan.FromSeconds(Math.Max(0, seconds));
		return t.TotalHours >= 1
			? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}"
			: $"{t.Minutes}:{t.Seconds:00}";
	}

	private static string FormatMb(double mb) =>
		mb >= 1000 ? $"{mb / 1000:0.0} GB" : mb >= 10 ? $"{mb:0} MB" : $"{mb:0.0} MB";

	private static IReadOnlyList<ChipVm> Group(int[] values, Func<int, string> label, int selected, Action<int> onTap)
	{
		var list = new List<ChipVm>();
		foreach (var value in values)
		{
			list.Add(new ChipVm(label(value), value, x =>
			{
				onTap(x);
				foreach (var c in list) c.IsSelected = c.Value == x;
			}));
		}
		foreach (var c in list) c.IsSelected = c.Value == selected;
		return list;
	}
}
