using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SurfPlayer.Models;
using SurfPlayer.Services;

namespace SurfPlayer.ViewModels;

public enum LibraryMode { All = 0, Folders = 1, Artists = 2, Albums = 3, Playlists = 4, Tree = 6 }
public enum SortField { Name = 0, Date = 1, Size = 2, Duration = 3, Resolution = 4, Played = 5, Status = 6, Path = 7, Type = 8 }

public abstract partial class LibraryViewModel : ObservableObject
{
	private static bool _askedNotifications;

	private readonly LibraryService _library;
	private readonly PermissionService _permissions;
	private readonly SettingsService _settings;
	private readonly ThumbnailService _thumbs;
	private readonly PlayerSession _session;
	private readonly AudioEngine _engine;
	private readonly PlaylistService _playlistService;
	private readonly MediaOpsService _ops;
	private readonly RecycleBinService _bin;
	private readonly VaultService _vault;
	private readonly BusyService _busy;
	private readonly ConverterViewModel _converter;
	private bool _destMove;
	private bool _navigating;

	private List<MediaItem> _all = new();
	private Dictionary<long, MediaItem> _byId = new();
	private List<Playlist> _playlists = new();
	private Dictionary<int, List<long>> _entries = new();
	private Dictionary<string, FolderPref> _folderPrefs = new();
	private List<MediaItem> _menuItems = new();
	private GroupVm? _menuGroup;
	private readonly Dictionary<long, MediaItemVm> _vmCache = new();
	private bool _loaded;
	private bool _suspendRebuild;
	private readonly string[] _filterLabels;

	protected LibraryViewModel(MediaKind kind, LibraryService library, PermissionService permissions,
		SettingsService settings, ThumbnailService thumbs, PlayerSession session,
		AudioEngine engine, PlaylistService playlists, MediaOpsService ops, VaultService vault, BusyService busy,
		ConverterViewModel converter, RecycleBinService bin)
	{
		_bin = bin;
		_converter = converter;
		Kind = kind;
		_library = library;
		_permissions = permissions;
		_settings = settings;
		_thumbs = thumbs;
		_session = session;
		_engine = engine;
		_engine.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == nameof(AudioEngine.HasMedia)) OnPropertyChanged(nameof(ShowResumeFab));
		};
		_playlistService = playlists;
		_ops = ops;
		_vault = vault;
		_busy = busy;

		var isVideo = kind == MediaKind.Video;
		_sortField = (SortField)settings.GetInt($"{kind}.SortField", isVideo ? (int)SortField.Date : (int)SortField.Name);
		_sortDescending = settings.GetBool($"{kind}.SortDesc", isVideo);
		_isGrid = settings.GetBool($"{kind}.Grid", settings.GridLayout);
		_filterValue = settings.GetInt($"{kind}.Filter", 0);
		_mode = (LibraryMode)settings.GetInt(isVideo ? "Video.ViewMode" : "Audio.Mode", isVideo ? (int)LibraryMode.Tree : (int)LibraryMode.All);

		var modes = new List<ChipVm>();
		if (!isVideo)
		{
			modes.Add(new(Loc.T("সব গান"), (int)LibraryMode.All, v => Mode = (LibraryMode)v));
			modes.Add(new(Loc.T("ফোল্ডার"), (int)LibraryMode.Folders, v => Mode = (LibraryMode)v));
			modes.Add(new(Loc.T("শিল্পী"), (int)LibraryMode.Artists, v => Mode = (LibraryMode)v));
			modes.Add(new(Loc.T("অ্যালবাম"), (int)LibraryMode.Albums, v => Mode = (LibraryMode)v));
			modes.Add(new(Loc.T("প্লেলিস্ট"), (int)LibraryMode.Playlists, v => Mode = (LibraryMode)v));
		}
		ModeChips = modes;

		var filters = isVideo
			? new[] { Loc.T("সব"), Loc.T("দেখা বাকি"), Loc.T("আংশিক দেখা"), Loc.T("বড় (১ GB+)"), Loc.T("লম্বা (১ ঘণ্টা+)") }
			: new[] { Loc.T("সব"), Loc.T("সম্প্রতি (৩০ দিন)"), Loc.T("লম্বা (৫ মিনিট+)"), Loc.T("ছোট (২ মিনিটের কম)") };
		_filterLabels = filters;

		UpdateChips();

		_library.Changed += OnLibraryChanged;
		_library.Refreshed += k =>
		{
			if (k == Kind && _loaded) _ = LoadAsync(false);
		};
		_library.PositionsChanged += k =>
		{
			if (k != Kind) return;
			_stale = true;
			foreach (var v in _vmCache.Values) v.RefreshProgress();
		};
	}

	public MediaKind Kind { get; }
	public bool IsAudioKind => Kind == MediaKind.Audio;
	public bool IsVideoKind => Kind == MediaKind.Video;
	public string Title => Kind == MediaKind.Video ? Loc.T("ভিডিও") : Loc.T("অডিও");
	private string CountOf(int n) => Kind == MediaKind.Video ? Loc.F("{0}টি ভিডিও", n) : Loc.F("{0}টি গান", n);

	public IReadOnlyList<ChipVm> ModeChips { get; }

	[ObservableProperty] private IReadOnlyList<MediaItemVm> _items = Array.Empty<MediaItemVm>();
	[ObservableProperty] private IReadOnlyList<GroupVm> _groups = Array.Empty<GroupVm>();
	[ObservableProperty] private string _countText = "";
	[ObservableProperty] private bool _isGranted = true;
	[ObservableProperty] private bool _isLoading;
	[ObservableProperty] private bool _isSearchOpen;
	[ObservableProperty] private string _searchText = "";
	[ObservableProperty] private IReadOnlyList<GroupVm> _subFolders = Array.Empty<GroupVm>();
	[ObservableProperty] private bool _isGrid;
	[ObservableProperty] private LibraryMode _mode = LibraryMode.All;
	[ObservableProperty] private GroupVm? _currentGroup;
	[ObservableProperty] private SortField _sortField;
	[ObservableProperty] private bool _sortDescending;
	[ObservableProperty] private int _filterValue;

	[ObservableProperty] private bool _isSelecting;
	[ObservableProperty] private int _selectedCount;

	[ObservableProperty] private bool _isMenuOpen;
	[ObservableProperty] private string _menuTitle = "";
	[ObservableProperty] private IReadOnlyList<ChipVm> _menuOptions = Array.Empty<ChipVm>();
	[ObservableProperty] private bool _isNewPlaylistMode;
	[ObservableProperty] private bool _isRenameMode;
	[ObservableProperty] private string _newPlaylistName = "";
	[ObservableProperty] private string _renameText = "";
	[ObservableProperty] private bool _isNewFolderMode;
	[ObservableProperty] private string _newFolderName = "";

	public bool InGroup => CurrentGroup is not null;
	private bool IsFlatMode => Mode == LibraryMode.All;
	public string HeaderTitle => CurrentGroup?.Title ?? (IsVideoKind
		? Mode switch { LibraryMode.Folders => Loc.T("ফোল্ডার"), LibraryMode.All => Loc.T("ফাইল"), _ => Title }
		: Title);
	public string ViewGlyph => IsGrid ? "list" : "grid";
	public bool ShowPermission => !IsGranted;
	public bool ShowChips => IsAudioKind && IsGranted && !InGroup && !IsSelecting;
	public bool ShowLoading => IsGranted && IsLoading;
	public bool ShowGroups => IsGranted && !IsLoading && !IsFlatMode && (IsTree || CurrentGroup is null) && Groups.Count > 0;
	public bool ShowItems => IsGranted && !IsLoading && (IsFlatMode || IsTree || CurrentGroup is not null) && Items.Count > 0;
	public bool ShowEmpty => IsGranted && !IsLoading && !ShowGroups && !ShowItems;
	public bool ShowAddPlaylist => IsGranted && Mode == LibraryMode.Playlists && CurrentGroup is null;
	public bool ShowDeletePlaylist => Mode == LibraryMode.Playlists && CurrentGroup is not null;
	public bool ShowNormalHeader => !IsSelecting;

	public bool ShowResumeFab => Kind == MediaKind.Video && IsGranted && !IsLoading && !IsSelecting && !_engine.HasMedia;

	[RelayCommand]
	private async Task ResumeLastAsync()
	{
		if (_navigating) return;
		var pool = _all.Where(Passes);
		if (CurrentGroup is not null && !IsFlatMode)
			pool = pool.Where(i => IsTree ? Under(i.FolderPath, CurrentGroup.Key) : KeyOf(i) == CurrentGroup.Key);

		var last = pool.Where(i => i.LastPlayedUnix > 0).OrderByDescending(i => i.LastPlayedUnix).FirstOrDefault();
		if (last is null)
		{
			Toaster.Show(Loc.T("এখনও কোনো ভিডিও চালানো হয়নি"));
			return;
		}

		var queue = Sort(_all.Where(Passes).Where(i => i.FolderPath == last.FolderPath)).ToList();
		var index = Math.Max(0, queue.FindIndex(m => m.MediaStoreId == last.MediaStoreId));

		_navigating = true;
		try
		{
			_session.Start(queue, index);
			await Shell.Current.GoToAsync("player");
		}
		catch (Exception ex)
		{
			Toaster.Show(Loc.T("প্লেয়ার খোলা যায়নি: ") + ex.Message);
		}
		finally
		{
			_navigating = false;
		}
	}
	public bool ShowMenuOptions => !IsNewPlaylistMode && !IsRenameMode && !IsNewFolderMode;
	public bool CanRename => SelectedCount == 1;
	public string SelectionText => Loc.F("{0}টি নির্বাচিত", SelectedCount);
		public string EmptyText =>
		!string.IsNullOrWhiteSpace(SearchText) ? Loc.T("কিছু পাওয়া যায়নি")
		: FilterValue != 0 ? Loc.T("এই ফিল্টারে কিছু নেই")
		: Mode == LibraryMode.Playlists && CurrentGroup is null ? Loc.T("কোনো প্লেলিস্ট নেই — ওপরের + চাপ দিয়ে তৈরি করুন")
		: Mode == LibraryMode.Playlists ? Loc.T("প্লেলিস্ট খালি — গানের ⋮ মেনু থেকে যোগ করুন")
		: Kind == MediaKind.Video ? Loc.T("কোনো ভিডিও পাওয়া যায়নি") : Loc.T("কোনো অডিও পাওয়া যায়নি");

	private void RaiseState()
	{
		OnPropertyChanged(nameof(InGroup));
		OnPropertyChanged(nameof(HeaderTitle));
		OnPropertyChanged(nameof(ViewGlyph));
		OnPropertyChanged(nameof(ShowPermission));
		OnPropertyChanged(nameof(ShowChips));
		OnPropertyChanged(nameof(ShowLoading));
		OnPropertyChanged(nameof(ShowGroups));
		OnPropertyChanged(nameof(ShowItems));
		OnPropertyChanged(nameof(ShowEmpty));
		OnPropertyChanged(nameof(ShowAddPlaylist));
		OnPropertyChanged(nameof(ShowDeletePlaylist));
		OnPropertyChanged(nameof(ShowNormalHeader));
		OnPropertyChanged(nameof(ShowResumeFab));
		OnPropertyChanged(nameof(ShowModeButton));
		OnPropertyChanged(nameof(ViewModeGlyph));
		OnPropertyChanged(nameof(EmptyText));
	}

	partial void OnIsGrantedChanged(bool value) => RaiseState();
	partial void OnIsLoadingChanged(bool value) => RaiseState();
	partial void OnItemsChanged(IReadOnlyList<MediaItemVm> value) => RaiseState();
	partial void OnGroupsChanged(IReadOnlyList<GroupVm> value) => RaiseState();
	partial void OnCurrentGroupChanged(GroupVm? value) { ApplyFolderLayout(); Rebuild(); RaiseState(); }
	partial void OnIsSelectingChanged(bool value) => RaiseState();
	partial void OnIsNewPlaylistModeChanged(bool value) => OnPropertyChanged(nameof(ShowMenuOptions));
	partial void OnIsRenameModeChanged(bool value) => OnPropertyChanged(nameof(ShowMenuOptions));
	partial void OnIsNewFolderModeChanged(bool value) => OnPropertyChanged(nameof(ShowMenuOptions));

	partial void OnSelectedCountChanged(int value)
	{
		OnPropertyChanged(nameof(CanRename));
		OnPropertyChanged(nameof(SelectionText));
	}

	partial void OnModeChanged(LibraryMode value)
	{
		_settings.SetInt(IsVideoKind ? "Video.ViewMode" : "Audio.Mode", (int)value);
		CurrentGroup = null;
		UpdateChips();
		Rebuild();
		RaiseState();
	}

	partial void OnSearchTextChanged(string value) => Rebuild();

	private bool _applyingLayout;
	private string FolderLayoutKey(GroupVm g) => $"{Kind}.FolderLayout.{g.Key}";

	partial void OnIsGridChanged(bool value)
	{
		if (!_applyingLayout)
		{
			if (CurrentGroup is not null && IsFolderMode)
				_settings.SetInt(FolderLayoutKey(CurrentGroup), value ? 2 : 1);
			else
				_settings.SetBool($"{Kind}.Grid", value);
		}
		OnPropertyChanged(nameof(ViewGlyph));
	}

	private void ApplyFolderLayout()
	{
		var global = _settings.GetBool($"{Kind}.Grid", _settings.GridLayout);
		var want = global;
		if (CurrentGroup is not null && IsFolderMode)
		{
			var saved = _settings.GetInt(FolderLayoutKey(CurrentGroup), 0);
			if (saved != 0) want = saved == 2;
		}
		if (want == IsGrid) return;
		_applyingLayout = true;
		try { IsGrid = want; }
		finally { _applyingLayout = false; }
	}

	partial void OnSortFieldChanged(SortField value)
	{
		_settings.SetInt($"{Kind}.SortField", (int)value);
		Rebuild();
	}

	partial void OnSortDescendingChanged(bool value)
	{
		_settings.SetBool($"{Kind}.SortDesc", value);
		Rebuild();
	}

	partial void OnFilterValueChanged(int value)
	{
		_settings.SetInt($"{Kind}.Filter", value);
		Rebuild();
		RaiseState();
	}

	private void UpdateChips() { foreach (var c in ModeChips) c.IsSelected = c.Value == (int)Mode; }

	private bool _stale;
	private bool _builtWithHidden;

	public async Task ActivateAsync(bool force = false)
	{
		var granted = await _permissions.IsGrantedAsync(Kind);
		IsGranted = granted;
		if (!granted)
		{
			_loaded = false;
			return;
		}
		if (!_loaded)
			await LoadAsync(false);
		else if (force || _stale || _builtWithHidden != _settings.ShowHiddenFolders)
		{
			Rebuild();
		}
	}

	[RelayCommand]
	private async Task RequestPermissionAsync()
	{
		await _permissions.RequestAsync(Kind);
		await ActivateAsync();
	}

	[RelayCommand]
	private void OpenSettings() => _permissions.OpenAppSettings();

	private async Task LoadAsync(bool force)
	{
		if (!_loaded)
			IsLoading = true;
		try
		{
			_all = await _library.GetAsync(Kind, force);
			_byId = _all.GroupBy(i => i.MediaStoreId).ToDictionary(g => g.Key, g => g.First());
			_folderPrefs = await _library.GetFolderPrefsAsync(Kind);
			if (Kind == MediaKind.Audio)
			{
				_playlists = await _playlistService.GetAllAsync();
				_entries = await _playlistService.GetEntriesMapAsync();
			}
			_loaded = true;

			var alive = new HashSet<long>(_all.Select(i => i.MediaStoreId));
			foreach (var id in _vmCache.Keys.Where(k => !alive.Contains(k)).ToList())
				_vmCache.Remove(id);

			Rebuild();
		}
		catch (Exception ex)
		{
			Toaster.Show(Loc.T("লোড করা যায়নি: ") + ex.Message);
		}
		finally
		{
			IsLoading = false;
		}
	}

	private async Task ReloadPlaylistsAsync()
	{
		_playlists = await _playlistService.GetAllAsync();
		_entries = await _playlistService.GetEntriesMapAsync();
		Rebuild();
		RaiseState();
	}

	private void OnLibraryChanged(MediaKind kind)
	{
		if (kind != Kind) return;
		MainThread.BeginInvokeOnMainThread(async () =>
		{
			if (_loaded)
				await LoadAsync(true);
		});
	}

		private bool IsPinnedFolder(string path) => _folderPrefs.TryGetValue(path, out var p) && p.IsPinned;

	private bool Passes(MediaItem i)
	{
		if (!_settings.ShowHiddenFolders && IsHiddenFolder(i.FolderPath)) return false;

		if (Kind == MediaKind.Video)
		{
			return FilterValue switch
			{
				1 => i.LastPositionMs < 5000,
				2 => i.LastPositionMs >= 5000,
				3 => i.SizeBytes > 1_073_741_824L,
				4 => i.DurationMs > 3_600_000,
				_ => true
			};
		}

		var monthAgo = DateTimeOffset.UtcNow.AddDays(-30).ToUnixTimeSeconds();
		return FilterValue switch
		{
			1 => i.DateAddedUnix >= monthAgo,
			2 => i.DurationMs > 300_000,
			3 => i.DurationMs < 120_000,
			_ => true
		};
	}

	private void Rebuild()
	{
		if (!_loaded || _suspendRebuild) return;
		_stale = false;
		_builtWithHidden = _settings.ShowHiddenFolders;

		var query = SearchText.Trim();

		if (!IsTree) SubFolders = Array.Empty<GroupVm>();

		if (Mode == LibraryMode.Playlists)
		{
			SubFolders = Array.Empty<GroupVm>();
			RebuildPlaylists(query);
			return;
		}

		IEnumerable<MediaItem> source = _all.Where(Passes);

		if (IsTree)
		{
			if (query.Length == 0)
			{
				RebuildTree(source);
				return;
			}
			SubFolders = Array.Empty<GroupVm>();
			var found = Sort(source.Where(i => (CurrentGroup is null || Under(i.FolderPath, CurrentGroup.Key)) && Matches(i, query)))
				.Select(GetVm).ToList();
			Groups = Array.Empty<GroupVm>();
			Items = found;
			CountText = CountOf(found.Count);
			return;
		}

		if (!IsFlatMode && CurrentGroup is not null)
			source = source.Where(i => KeyOf(i) == CurrentGroup.Key);

		if (query.Length > 0)
			source = source.Where(i => Matches(i, query));

		if (IsFlatMode || CurrentGroup is not null)
		{
			var list = Sort(source).Select(GetVm).ToList();
			Items = list;
			Groups = Array.Empty<GroupVm>();
			CountText = CountOf(list.Count);
		}
		else
		{
			var glyph = Mode == LibraryMode.Artists ? "person" : "album";
			var isFolders = Mode == LibraryMode.Folders;
			var groups = isFolders
				? SortGroups(source.GroupBy(KeyOf).Select(g => MakeFolder(g.Key, TitleOf(g.First()),
					$"{CountOf(g.Count())} • {MediaItemVm.FormatSize(g.Sum(x => x.SizeBytes))}", g.ToList())))
				: source
					.GroupBy(KeyOf)
					.Select(g => new GroupVm(g.Key, TitleOf(g.First()),
						$"{CountOf(g.Count())} • {MediaItemVm.FormatSize(g.Sum(x => x.SizeBytes))}", glyph, g.Count(), OpenGroup))
					.OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase)
					.ToList();
			Items = Array.Empty<MediaItemVm>();
			Groups = groups;
			CountText = Mode switch
			{
				LibraryMode.Artists => Loc.F("{0}টি শিল্পী", groups.Count),
				LibraryMode.Albums => Loc.F("{0}টি অ্যালবাম", groups.Count),
				_ => Loc.F("{0}টি ফোল্ডার", groups.Count)
			};
		}
	}

	private void RebuildPlaylists(string query)
	{
		if (CurrentGroup is null)
		{
			var groups = _playlists
				.Where(p => query.Length == 0 || p.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase))
				.Select(p =>
				{
					var count = _entries.TryGetValue(p.Id, out var e) ? e.Count(id => _byId.ContainsKey(id)) : 0;
					return new GroupVm(p.Id.ToString(), p.Name, Loc.F("{0}টি গান", count), "queue", count, OpenGroup);
				})
				.ToList();
			Items = Array.Empty<MediaItemVm>();
			Groups = groups;
			CountText = Loc.F("{0}টি প্লেলিস্ট", groups.Count);
		}
		else
		{
			var id = int.TryParse(CurrentGroup.Key, out var parsed) ? parsed : -1;
			var ids = _entries.TryGetValue(id, out var e) ? e : new List<long>();
			var list = ids
				.Select(mid => _byId.TryGetValue(mid, out var m) ? m : null)
				.Where(m => m is not null && (query.Length == 0 || Matches(m, query)))
				.Select(m => GetVm(m!))
				.ToList();
			Items = list;
			Groups = Array.Empty<GroupVm>();
			CountText = CountOf(list.Count);
		}
	}

	private string KeyOf(MediaItem i) => Mode switch
	{
		LibraryMode.Artists => string.IsNullOrEmpty(i.Artist) ? Loc.T("অজানা শিল্পী") : i.Artist,
		LibraryMode.Albums => string.IsNullOrEmpty(i.Album) ? Loc.T("অজানা অ্যালবাম") : i.Album,
		_ => i.FolderPath
	};

	private string TitleOf(MediaItem i) => Mode switch
	{
		LibraryMode.Artists => KeyOf(i),
		LibraryMode.Albums => KeyOf(i),
		_ => i.FolderName
	};

	private static bool Matches(MediaItem i, string q) =>
		i.Title.Contains(q, StringComparison.CurrentCultureIgnoreCase)
		|| i.FolderName.Contains(q, StringComparison.CurrentCultureIgnoreCase)
		|| i.Artist.Contains(q, StringComparison.CurrentCultureIgnoreCase)
		|| i.Album.Contains(q, StringComparison.CurrentCultureIgnoreCase);

	private IEnumerable<MediaItem> Sort(IEnumerable<MediaItem> s)
	{
		var cmp = StringComparer.CurrentCultureIgnoreCase;
		var d = SortDescending;
		return SortField switch
		{
			SortField.Date => d ? s.OrderByDescending(i => i.DateAddedUnix) : s.OrderBy(i => i.DateAddedUnix),
			SortField.Size => d ? s.OrderByDescending(i => i.SizeBytes) : s.OrderBy(i => i.SizeBytes),
			SortField.Duration => d ? s.OrderByDescending(i => i.DurationMs) : s.OrderBy(i => i.DurationMs),
			SortField.Resolution => d
				? s.OrderByDescending(i => (long)i.Width * i.Height)
				: s.OrderBy(i => (long)i.Width * i.Height),
			SortField.Played => d ? s.OrderByDescending(i => i.LastPlayedUnix) : s.OrderBy(i => i.LastPlayedUnix),
			SortField.Status => d ? s.OrderByDescending(StatusRank) : s.OrderBy(StatusRank),
			SortField.Path => d ? s.OrderByDescending(i => i.Path, cmp) : s.OrderBy(i => i.Path, cmp),
			SortField.Type => d
				? s.OrderByDescending(i => Path.GetExtension(i.Path), cmp).ThenBy(i => i.Title, cmp)
				: s.OrderBy(i => Path.GetExtension(i.Path), cmp).ThenBy(i => i.Title, cmp),
			_ => d ? s.OrderByDescending(i => i.Title, cmp) : s.OrderBy(i => i.Title, cmp)
		};
	}

	private static int StatusRank(MediaItem i) => i.LastPositionMs >= 5000 ? 1 : i.PlayCount > 0 ? 2 : 0;

	private MediaItemVm GetVm(MediaItem model)
	{
		if (!_vmCache.TryGetValue(model.MediaStoreId, out var vm) || !ReferenceEquals(vm.Model, model))
		{
			vm = IsVideoKind
				? new MediaItemVm(model, _thumbs, OpenItem, OpenMenu, OnLongPress, Fields,
					_settings.GetBool($"{Kind}.LengthOverThumb", true))
				: new MediaItemVm(model, _thumbs, OpenItem, OpenMenu, OnLongPress);
			_vmCache[model.MediaStoreId] = vm;
		}
		vm.InSelectMode = IsSelecting;
		return vm;
	}

	private async void OpenItem(MediaItemVm item)
	{
		if (IsSelecting)
		{
			item.IsChecked = !item.IsChecked;
			UpdateSelectedCount();
			return;
		}

		var queue = Items.Select(i => i.Model).ToList();
		var index = Math.Max(0, queue.FindIndex(m => m.MediaStoreId == item.Model.MediaStoreId));

		if (Kind == MediaKind.Audio)
		{
			AskNotificationsOnce();
			_engine.PlayQueue(queue, index);
			_ = OpenNowPlayingAsync();
			return;
		}

		if (_navigating) return;
		_navigating = true;
		try
		{
			_session.Start(queue, index);
			await Shell.Current.GoToAsync("player");
		}
		catch (Exception ex)
		{
			Toaster.Show(Loc.T("প্লেয়ার খোলা যায়নি: ") + ex.Message);
		}
		finally
		{
			_navigating = false;
		}
	}

	private void AskNotificationsOnce()
	{
		if (_askedNotifications) return;
		_askedNotifications = true;
		_ = _permissions.RequestNotificationsAsync();
	}

	private void OnGroupLongPress(GroupVm group)
	{
		if (Kind != MediaKind.Video || !IsFolderMode || (!IsTree && CurrentGroup is not null)) return;
		if (!IsSelecting) SetSelectMode(true);
		group.IsChecked = true;
		UpdateSelectedCount();
	}

	private void OpenGroup(GroupVm group)
	{
		if (IsSelecting)
		{
			group.IsChecked = !group.IsChecked;
			UpdateSelectedCount();
			return;
		}
		SearchText = "";
		IsSearchOpen = false;
		CurrentGroup = group;
	}

	private void SetSelectMode(bool on)
	{
		IsSelecting = on;
		foreach (var gr in AllGroups)
		{
			gr.InSelectMode = on;
			if (!on) gr.IsChecked = false;
		}
		foreach (var v in _vmCache.Values)
		{
			v.InSelectMode = on;
			if (!on) v.IsChecked = false;
		}
		UpdateSelectedCount();
	}

	private bool HasGroupSelection => AllGroups.Any(gr => gr.IsChecked);

	private void UpdateSelectedCount() => SelectedCount = Items.Count(i => i.IsChecked) + AllGroups.Count(gr => gr.IsChecked);

	private List<MediaItem> SelectedModels()
	{
		var files = Items.Where(i => i.IsChecked).Select(i => i.Model);
		if (!HasGroupSelection) return files.ToList();

		var keys = AllGroups.Where(gr => gr.IsChecked).Select(gr => gr.Key).ToList();
		var inFolders = _all.Where(Passes)
			.Where(i => IsTree ? keys.Any(k => Under(i.FolderPath, k)) : keys.Contains(KeyOf(i)));
		return inFolders.Concat(files).Distinct().ToList();
	}

	[RelayCommand] private void ExitSelection() => SetSelectMode(false);

	[RelayCommand]
	private void SelectAll()
	{
		var all = AllGroups.All(gr => gr.IsChecked) && Items.All(i => i.IsChecked);
		foreach (var gr in AllGroups) gr.IsChecked = !all;
		foreach (var i in Items) i.IsChecked = !all;
		UpdateSelectedCount();
	}

	[RelayCommand]
	private async Task DeleteSelectedAsync()
	{
		var models = SelectedModels();
		if (models.Count == 0) return;

		var folders = IsFolderMode
			? AllGroups.Where(g => g.IsChecked).Select(g => (g.Key, g.Title)).ToList()
			: new List<(string, string)>();
		var subject = folders.Count > 0 ? Loc.F("{0}টি ফোল্ডার ({1}টি ফাইল)", folders.Count, models.Count) : Loc.F("{0}টি ফাইল", models.Count);

		if (await _bin.AskAndDeleteAsync(models, subject, folders) != DeleteOutcome.Cancelled)
			SetSelectMode(false);
	}

	[RelayCommand]
	private async Task VaultSelectedAsync()
	{
		var models = SelectedModels();
		if (models.Count == 0) return;

		var ok = await Dialogs.ConfirmAsync(Loc.T("ভল্টে সরাবেন?"),
			Loc.F("{0}টি ফাইল প্রাইভেট ভল্টে যাবে এবং গ্যালারি ও অন্য অ্যাপ থেকে লুকিয়ে যাবে।", models.Count), Loc.T("সরান"), Loc.T("না"), DialogTone.Primary, "vault");
		if (!ok) return;

		SetSelectMode(false);
		_busy.Begin(Loc.T("ভল্টে কপি হচ্ছে..."));
		var progress = new Progress<VaultProgress>(p =>
			_busy.Update($"{p.Index}/{p.Total} • {p.Name}", ((p.Index - 1) + p.FileFraction) / p.Total));

		var result = await _vault.MoveToVaultAsync(models, progress, _busy.Token);
		_busy.End();

		if (result.Error is not null) Toaster.Show(result.Error);
		else if (result.OriginalsDeleted == true) Toaster.Show(Loc.F("{0}টি ফাইল ভল্টে সরানো হয়েছে", result.Moved));
		else Toaster.Show(Loc.F("{0}টি ফাইল কপি হয়েছে, কিন্তু মূল ফাইল মোছা হয়নি", result.Moved));
	}

	[RelayCommand]
	private void RenameSelected()
	{
		var models = SelectedModels();
		if (models.Count != 1) return;
		_menuItems = models;
		MenuTitle = Loc.T("নাম বদল");
		RenameText = models[0].Title;
		IsRenameMode = true;
		IsNewPlaylistMode = false;
		IsMenuOpen = true;
	}

	[RelayCommand]
	private void PlaylistSelected()
	{
		var models = SelectedModels();
		if (models.Count == 0) return;
		_menuItems = models;
		IsRenameMode = false;
		IsNewPlaylistMode = false;
		ShowPlaylistPicker();
		IsMenuOpen = true;
	}

	[RelayCommand]
	private async Task SaveRenameAsync()
	{
		if (_menuItems.Count != 1) return;
		var item = _menuItems[0];
		var ok = await _ops.RenameAsync(item, RenameText);
		IsMenuOpen = false;
		IsRenameMode = false;
		Toaster.Show(ok ? Loc.T("নাম বদলানো হয়েছে") : Loc.T("নাম বদলানো যায়নি"));
		if (ok) SetSelectMode(false);
	}

	private void OpenMenu(MediaItemVm item)
	{
		_menuItems = new List<MediaItem> { item.Model };
		_menuGroup = null;
		MenuTitle = item.Title;
		IsNewPlaylistMode = false;
		IsRenameMode = false;
		BuildActionOptions(item);
		IsMenuOpen = true;
	}

	private void BuildActionOptions(MediaItemVm vm)
	{
		var item = vm.Model;
		var opts = new List<ChipVm>();
		var n = 0;
		void Add(string label, Action action) => opts.Add(new ChipVm(label, n++, _ => action()));

		if (Kind == MediaKind.Video)
			Add(Loc.T("অডিও হিসাবে চালান"), PlayAsAudio);

		Add(Loc.T("এরপর চালান"), () => { _engine.PlayNext(item); IsMenuOpen = false; });
		Add(Loc.T("কিউতে যোগ করুন"), () => { _engine.AddToQueue(item); IsMenuOpen = false; });

		if (Kind == MediaKind.Audio)
		{
			Add(Loc.T("প্লেলিস্টে যোগ করুন"), ShowPlaylistPicker);
			Add("Set as ringtone", () => { IsMenuOpen = false; _ = RingtoneHelper.SetAsync(item); });
		}

		Add(Loc.T("বাছাই করুন"), () =>
		{
			IsMenuOpen = false;
			SetSelectMode(true);
			vm.IsChecked = true;
			UpdateSelectedCount();
		});

		Add(Loc.T("নাম বদল"), () =>
		{
			MenuTitle = Loc.T("নাম বদল");
			RenameText = item.Title;
			IsRenameMode = true;
		});

		Add(Loc.T("প্রাইভেট ভল্টে নিন"), () =>
		{
			IsMenuOpen = false;
			vm.IsChecked = true;
			foreach (var other in Items.Where(i => !ReferenceEquals(i, vm))) other.IsChecked = false;
			_ = VaultSelectedFromMenuAsync(item);
		});

		Add(Loc.T("মুছে ফেলুন"), () =>
		{
			IsMenuOpen = false;
			_ = DeleteFromMenuAsync(item);
		});

		if (Mode == LibraryMode.Playlists && CurrentGroup is not null)
			Add(Loc.T("প্লেলিস্ট থেকে সরান"), () => _ = RemoveFromPlaylistAsync(item));

		MenuOptions = opts;
	}

	private async Task DeleteFromMenuAsync(MediaItem item)
	{
		await _bin.AskAndDeleteAsync(new[] { item }, $"“{item.Title}”");
	}

	private async Task VaultSelectedFromMenuAsync(MediaItem item)
	{
		var ok = await Dialogs.ConfirmAsync(Loc.T("ভল্টে সরাবেন?"), Loc.F("“{0}” প্রাইভেট ভল্টে যাবে।", item.Title), Loc.T("সরান"), Loc.T("না"), DialogTone.Primary, "vault");
		foreach (var i in Items) i.IsChecked = false;
		if (!ok) return;

		_busy.Begin(Loc.T("ভল্টে কপি হচ্ছে..."));
		var progress = new Progress<VaultProgress>(p => _busy.Update(p.Name, p.FileFraction));
		var result = await _vault.MoveToVaultAsync(new[] { item }, progress, _busy.Token);
		_busy.End();
		Toaster.Show(result.Error ?? (result.OriginalsDeleted == true ? Loc.T("ভল্টে সরানো হয়েছে") : Loc.T("কপি হয়েছে, মূল ফাইল মোছা হয়নি")));
	}

	private void PlayAsAudio()
	{
		var item = _menuItems.FirstOrDefault();
		IsMenuOpen = false;
		if (item is null) return;

		var queue = Items.Select(i => i.Model).ToList();
		var index = Math.Max(0, queue.FindIndex(m => m.MediaStoreId == item.MediaStoreId));
		AskNotificationsOnce();
		_engine.PlayQueue(queue, index);
		_ = OpenNowPlayingAsync();
	}

	private static async Task OpenNowPlayingAsync()
	{
		try { await Shell.Current.GoToAsync("nowplaying"); } catch { }
	}

	private void OpenGroupMenu(GroupVm group)
	{
		_menuGroup = group;
		_menuItems = new List<MediaItem>();
		MenuTitle = group.Title;
		IsNewPlaylistMode = false;
		IsRenameMode = false;

		var opts = new List<ChipVm>
		{
			new(group.IsPinned ? Loc.T("পিন সরান") : Loc.T("ওপরে পিন করুন"), 0, value => { _ = ToggleFolderAsync(group, pin: true); }),
			new(group.IsHidden ? Loc.T("আবার দেখান") : Loc.T("ফোল্ডার লুকান"), 1, value => { _ = ToggleFolderAsync(group, pin: false); })
		};
		MenuOptions = opts;
		IsMenuOpen = true;
	}

	private async Task ToggleFolderAsync(GroupVm group, bool pin)
	{
		IsMenuOpen = false;
		var hidden = group.IsHidden;
		var pinned = group.IsPinned;
		if (pin) pinned = !pinned; else hidden = !hidden;

		await _library.SetFolderPrefAsync(Kind, group.Key, hidden, pinned);
		_folderPrefs = await _library.GetFolderPrefsAsync(Kind);
		Rebuild();
		RaiseState();

		if (!pin && hidden && !_settings.ShowHiddenFolders)
			Toaster.Show(Loc.T("ফোল্ডার লুকানো হয়েছে। সেটিংস থেকে আবার দেখানো যাবে"));
	}

	private void ShowPlaylistPicker()
	{
		MenuTitle = Loc.T("প্লেলিস্ট বেছে নিন");
		var opts = new List<ChipVm>();
		var n = 0;
		foreach (var p in _playlists)
		{
			var id = p.Id;
			var name = p.Name;
			opts.Add(new ChipVm(name, n++, x => { _ = AddToPlaylistAsync(id, name); }));
		}
		opts.Add(new ChipVm(Loc.T("+ নতুন প্লেলিস্ট"), n, _ =>
		{
			NewPlaylistName = "";
			IsNewPlaylistMode = true;
		}));
		MenuOptions = opts;
	}

	private async Task AddToPlaylistAsync(int playlistId, string name)
	{
		var added = 0;
		foreach (var m in _menuItems)
			if (await _playlistService.AddAsync(playlistId, m.MediaStoreId)) added++;

		IsMenuOpen = false;
		Toaster.Show(added > 0 ? Loc.F("“{0}”-এ {1}টি যোগ হয়েছে", name, added) : Loc.T("এগুলো আগেই প্লেলিস্টে আছে"));
		if (IsSelecting) SetSelectMode(false);
		await ReloadPlaylistsAsync();
	}

	private async Task RemoveFromPlaylistAsync(MediaItem item)
	{
		IsMenuOpen = false;
		if (CurrentGroup is null || !int.TryParse(CurrentGroup.Key, out var id)) return;
		await _playlistService.RemoveAsync(id, item.MediaStoreId);
		await ReloadPlaylistsAsync();
	}

	[RelayCommand]
	private void NewPlaylist()
	{
		_menuItems = new List<MediaItem>();
		MenuTitle = Loc.T("নতুন প্লেলিস্ট");
		NewPlaylistName = "";
		IsRenameMode = false;
		IsNewPlaylistMode = true;
		IsMenuOpen = true;
	}

	[RelayCommand]
	private async Task SavePlaylistAsync()
	{
		var name = NewPlaylistName.Trim();
		if (name.Length == 0)
		{
			Toaster.Show(Loc.T("প্লেলিস্টের নাম লিখুন"));
			return;
		}

		var id = await _playlistService.CreateAsync(name);
		foreach (var m in _menuItems)
			await _playlistService.AddAsync(id, m.MediaStoreId);

		IsMenuOpen = false;
		IsNewPlaylistMode = false;
		Toaster.Show(Loc.F("“{0}” তৈরি হয়েছে", name));
		if (IsSelecting) SetSelectMode(false);
		await ReloadPlaylistsAsync();
	}

	[RelayCommand]
	private async Task DeletePlaylistAsync()
	{
		if (CurrentGroup is null || !int.TryParse(CurrentGroup.Key, out var id)) return;

		var ok = await Dialogs.ConfirmAsync(Loc.T("প্লেলিস্ট মুছবেন?"), Loc.F("“{0}” মুছে যাবে। গানগুলো ফোন থেকে মুছবে না।", CurrentGroup.Title), Loc.T("মুছুন"), Loc.T("না"), DialogTone.Danger);
		if (!ok) return;

		await _playlistService.DeleteAsync(id);
		CurrentGroup = null;
		await ReloadPlaylistsAsync();
	}

	[RelayCommand] private void CloseMenu() { IsMenuOpen = false; IsNewPlaylistMode = false; IsRenameMode = false; IsNewFolderMode = false; }

	private void OnLongPress(MediaItemVm item)
	{
		if (!IsSelecting)
		{
			SetSelectMode(true);
			item.IsChecked = true;
		}
		else
		{
			item.IsChecked = !item.IsChecked;
		}
		UpdateSelectedCount();
	}

	[RelayCommand]
	private async Task OpenVaultAsync()
	{
		try { await Shell.Current.GoToAsync("vault"); } catch { }
	}

	[RelayCommand]
	private void ShareSelected() => MediaOpsService.Share(SelectedModels());

	[RelayCommand]
	private async Task PropertiesSelectedAsync()
	{
		var models = SelectedModels();
		if (models.Count == 0) return;
		await Dialogs.InfoAsync(Loc.T("প্রপার্টি"), MediaOpsService.Describe(models), Loc.T("ঠিক আছে"));
	}

	[RelayCommand]
	private void ConvertSelected()
	{
		var videos = SelectedModels().Where(m => m.Kind == (int)MediaKind.Video).ToList();
		if (videos.Count == 0)
		{
			Toaster.Show(Loc.T("কনভার্টের জন্য ভিডিও বেছে নিন"));
			return;
		}
		_converter.AddSources(videos);
		SetSelectMode(false);
		Toaster.Show(Loc.F("{0}টি ভিডিও কনভার্টারে রাখা হয়েছে", videos.Count));
		AppNav.GoToTab(2);
	}

	[RelayCommand] private void CopySelected() => OpenDestination(false);
	[RelayCommand] private void MoveSelected() => OpenDestination(true);

	private static readonly string[] VideoRoots = { "Movies", "DCIM", "Pictures" };
	private static readonly string[] AudioRoots = { "Music", "Recordings", "Podcasts", "Audiobooks" };

	private void OpenDestination(bool move)
	{
		if (SelectedModels().Count == 0) return;
		_destMove = move;
		_menuItems = SelectedModels();
		MenuTitle = move ? Loc.T("কোথায় সরাবেন?") : Loc.T("কোথায় কপি করবেন?");
		IsRenameMode = false;
		IsNewPlaylistMode = false;
		IsNewFolderMode = false;

		const string root = "/storage/emulated/0/";
		var allowed = Kind == MediaKind.Video ? VideoRoots : AudioRoots;
		var dirs = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (var m in _all)
		{
			if (string.IsNullOrEmpty(m.FolderPath) || !m.FolderPath.StartsWith(root)) continue;
			var rel = m.FolderPath.Substring(root.Length).Trim('/');
			if (allowed.Any(a => rel.StartsWith(a, StringComparison.OrdinalIgnoreCase)))
				dirs.Add(rel);
		}
		foreach (var a in allowed.Take(1)) dirs.Add(a);

		var opts = new List<ChipVm>();
		var n = 0;
		foreach (var d in dirs)
		{
			var rel = d + "/";
			opts.Add(new ChipVm(d, n++, x => { _ = TransferAsync(rel); }) { Glyph = "folder_open" });
		}
		opts.Add(new ChipVm(Loc.T("+ নতুন ফোল্ডার"), n, _ => { NewFolderName = ""; IsNewFolderMode = true; }));
		MenuOptions = opts;
		IsMenuOpen = true;
	}

	[RelayCommand]
	private async Task SaveFolderAsync()
	{
		var name = NewFolderName.Trim();
		foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
		if (name.Length == 0)
		{
			Toaster.Show(Loc.T("ফোল্ডারের নাম লিখুন"));
			return;
		}
		var root = Kind == MediaKind.Video ? "Movies" : "Music";
		await TransferAsync($"{root}/{name}/");
	}

	private async Task TransferAsync(string relativeDir)
	{
		var models = _menuItems.ToList();
		IsMenuOpen = false;
		IsNewFolderMode = false;
		SetSelectMode(false);
		if (models.Count == 0) return;

		if (_destMove)
		{
			var ok = await _ops.MoveAsync(models, relativeDir);
			Toaster.Show(ok ? Loc.F("{0}টি ফাইল সরানো হয়েছে", models.Count) : Loc.T("সরানো যায়নি"));
			return;
		}

		_busy.Begin(Loc.T("কপি হচ্ছে..."));
		try
		{
			var progress = new Progress<VaultProgress>(p =>
				_busy.Update($"{p.Index}/{p.Total} • {p.Name}", ((p.Index - 1) + p.FileFraction) / p.Total));
			var count = await _ops.CopyAsync(models, relativeDir, progress, _busy.Token);
			Toaster.Show(Loc.F("{0}টি ফাইল কপি হয়েছে", count));
		}
		catch (OperationCanceledException)
		{
			Toaster.Show(Loc.T("কপি বাতিল করা হয়েছে"));
		}
		finally
		{
			_busy.End();
		}
	}

	[RelayCommand]
	private void SelectionMenu()
	{
		var models = SelectedModels();
		if (models.Count == 0) return;
		_menuItems = models;
		MenuTitle = Loc.F("{0}টি নির্বাচিত", models.Count);
		IsRenameMode = false;
		IsNewPlaylistMode = false;
		IsNewFolderMode = false;

		var opts = new List<ChipVm>();
		var n = 0;
		void Add(string label, string glyph, Action action) => opts.Add(new ChipVm(label, n++, _ => action()) { Glyph = glyph });

		if (models.Count == 1 && !HasGroupSelection) Add(Loc.T("নাম বদল"), "edit", () => { IsMenuOpen = false; RenameSelected(); });
		if (Kind == MediaKind.Audio) Add(Loc.T("প্লেলিস্টে যোগ করুন"), "playlist_add", () => { IsMenuOpen = false; PlaylistSelected(); });
		if (Kind == MediaKind.Video)
		{
			Add(Loc.T("কনভার্টে পাঠান"), "convert", () => { IsMenuOpen = false; ConvertSelected(); });
			Add(Loc.T("অডিও হিসাবে চালান"), "headphones", () =>
			{
				IsMenuOpen = false;
				AskNotificationsOnce();
				_engine.PlayQueue(models, 0);
				SetSelectMode(false);
			});
		}
		Add(Loc.T("প্রাইভেট ভল্টে নিন"), "vault", () => { IsMenuOpen = false; _ = VaultSelectedAsync(); });
		MenuOptions = opts;
		IsMenuOpen = true;
	}

	[RelayCommand] private void CloseGroup() => GoUp();

	[RelayCommand]
	private void ToggleSearch()
	{
		IsSearchOpen = !IsSearchOpen;
		if (!IsSearchOpen) SearchText = "";
	}

	[RelayCommand] private void ClearSearch() => SearchText = "";
	public bool HandleBack()
	{
		if (IsMenuOpen) { CloseMenu(); return true; }
		if (IsViewOpen) { IsViewOpen = false; return true; }
		if (IsSelecting) { SetSelectMode(false); return true; }
		if (CurrentGroup is not null) { GoUp(); return true; }
		if (IsSearchOpen) { ToggleSearch(); return true; }
		return false;
	}
}

public class VideoLibraryViewModel : LibraryViewModel
{
	public VideoLibraryViewModel(LibraryService library, PermissionService permissions,
		SettingsService settings, ThumbnailService thumbs, PlayerSession session,
		AudioEngine engine, PlaylistService playlists, MediaOpsService ops, VaultService vault, BusyService busy,
		ConverterViewModel converter, RecycleBinService bin)
		: base(MediaKind.Video, library, permissions, settings, thumbs, session, engine, playlists, ops, vault, busy, converter, bin) { }
}

public class AudioLibraryViewModel : LibraryViewModel
{
	public AudioLibraryViewModel(LibraryService library, PermissionService permissions,
		SettingsService settings, ThumbnailService thumbs, PlayerSession session,
		AudioEngine engine, PlaylistService playlists, MediaOpsService ops, VaultService vault, BusyService busy,
		ConverterViewModel converter, RecycleBinService bin)
		: base(MediaKind.Audio, library, permissions, settings, thumbs, session, engine, playlists, ops, vault, busy, converter, bin) { }
}
