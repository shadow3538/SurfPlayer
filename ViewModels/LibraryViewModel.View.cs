using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SurfPlayer.Models;
using SurfPlayer.Services;

namespace SurfPlayer.ViewModels;

public abstract partial class LibraryViewModel
{
	private static string StorageRoot(string path)
	{
		var p = path.Split('/');
		if (p.Length < 3 || p[1] != "storage") return "";
		if (p[2] == "emulated") return p.Length > 3 ? $"/storage/emulated/{p[3]}" : "";
		return $"/storage/{p[2]}";
	}

	private static bool Under(string path, string folder) =>
		path == folder || path.StartsWith(folder + "/", StringComparison.Ordinal);

	private static string? ParentFolder(string folder)
	{
		if (folder.StartsWith("bucket:")) return null;
		var dir = Path.GetDirectoryName(folder);
		return string.IsNullOrEmpty(dir) || dir == "/" || dir == StorageRoot(folder) ? null : dir;
	}

	private static string? ChildFolder(string? current, string folder)
	{
		string prefix;
		if (current is null)
		{
			if (folder.StartsWith("bucket:")) return folder;
			prefix = StorageRoot(folder);
			if (folder == prefix) return null;
		}
		else
		{
			if (folder == current) return null;
			prefix = current;
		}
		var rest = folder.Substring(prefix.Length).TrimStart('/');
		var slash = rest.IndexOf('/');
		return prefix + "/" + (slash < 0 ? rest : rest[..slash]);
	}

	private static string FolderTitle(string folder) =>
		folder.StartsWith("bucket:") ? folder[7..] : Path.GetFileName(folder);

	private bool IsHiddenFolder(string path)
	{
		for (string? p = path; !string.IsNullOrEmpty(p); p = ParentFolder(p))
			if (_folderPrefs.TryGetValue(p, out var pref) && pref.IsHidden) return true;
		return false;
	}

	private bool IsTree => Mode == LibraryMode.Tree;
	private bool IsFolderMode => Mode is LibraryMode.Tree or LibraryMode.Folders;

	private IEnumerable<GroupVm> AllGroups => Groups.Concat(SubFolders);

	private void GoUp()
	{
		var parent = IsTree && CurrentGroup is not null ? ParentFolder(CurrentGroup.Key) : null;
		CurrentGroup = parent is null
			? null
			: new GroupVm(parent, FolderTitle(parent), "", "folder_solid", 0, OpenGroup);
	}

	private void RebuildTree(IEnumerable<MediaItem> source)
	{
		var current = CurrentGroup?.Key;
		var files = new List<MediaItem>();
		var children = new Dictionary<string, List<MediaItem>>();

		foreach (var item in source)
		{
			if (current is not null && !Under(item.FolderPath, current)) continue;
			var child = ChildFolder(current, item.FolderPath);
			if (child is null) files.Add(item);
			else
			{
				if (!children.TryGetValue(child, out var list)) children[child] = list = new();
				list.Add(item);
			}
		}

		var folders = SortGroups(children.Select(c =>
		{
			var subs = c.Value.Select(i => ChildFolder(c.Key, i.FolderPath)).Where(x => x is not null).Distinct().Count();
			var sub = subs > 0 ? Loc.F("{0}টি ফোল্ডার", subs) : CountOf(c.Value.Count);
			return MakeFolder(c.Key, FolderTitle(c.Key), sub, c.Value);
		}));

		var vms = Sort(files).Select(GetVm).ToList();
		if (vms.Count == 0)
		{
			SubFolders = Array.Empty<GroupVm>();
			Items = Array.Empty<MediaItemVm>();
			Groups = folders;
		}
		else
		{
			Groups = Array.Empty<GroupVm>();
			SubFolders = folders;
			Items = vms;
		}

		CountText = folders.Count > 0 && vms.Count > 0
			? $"{Loc.F("{0}টি ফোল্ডার", folders.Count)} • {CountOf(vms.Count)}"
			: folders.Count > 0 ? Loc.F("{0}টি ফোল্ডার", folders.Count) : CountOf(vms.Count);
	}

	private sealed record FolderEntry(GroupVm Vm, long Date, long Size, long Duration, long Played);

	private FolderEntry MakeFolder(string key, string title, string subtitle, IReadOnlyCollection<MediaItem> files)
	{
		var pinned = IsPinnedFolder(key);
		var hidden = IsHiddenFolder(key);
		var monthAgo = DateTimeOffset.UtcNow.AddDays(-30).ToUnixTimeSeconds();
		var lastPlayed = _all.Where(i => i.LastPlayedUnix > 0).MaxBy(i => i.LastPlayedUnix);

		var vm = new GroupVm(key, title, subtitle + (pinned ? Loc.T(" • পিন করা") : "") + (hidden ? Loc.T(" • লুকানো") : ""),
			pinned ? "pin" : "folder_solid", files.Count, OpenGroup, OpenGroupMenu, pinned, hidden, OnGroupLongPress)
		{
			NewCount = Kind == MediaKind.Video
				? files.Count(i => i.PlayCount == 0 && i.LastPositionMs < 5000 && i.DateAddedUnix >= monthAgo)
				: 0,
			IsLast = lastPlayed is not null && files.Contains(lastPlayed)
		};

		return new FolderEntry(vm,
			files.Max(i => i.DateAddedUnix), files.Sum(i => i.SizeBytes),
			files.Sum(i => i.DurationMs), files.Max(i => i.LastPlayedUnix));
	}

	private List<GroupVm> SortGroups(IEnumerable<FolderEntry> entries)
	{
		var cmp = StringComparer.CurrentCultureIgnoreCase;
		var pinned = entries.OrderByDescending(e => e.Vm.IsPinned);
		var d = SortDescending;
		Func<FolderEntry, long>? number = SortField switch
		{
			SortField.Date => e => e.Date,
			SortField.Size => e => e.Size,
			SortField.Duration => e => e.Duration,
			SortField.Played => e => e.Played,
			_ => null
		};
		var sorted = number is not null
			? (d ? pinned.ThenByDescending(number) : pinned.ThenBy(number))
			: (d && SortField == SortField.Name ? pinned.ThenByDescending(e => e.Vm.Title, cmp) : pinned.ThenBy(e => e.Vm.Title, cmp));
		return sorted.Select(e => e.Vm).ToList();
	}

	public bool ShowModeButton => IsVideoKind && !IsSelecting;
	public string ViewModeGlyph => Mode switch
	{
		LibraryMode.Tree => "folder",
		LibraryMode.Folders => "folder_all",
		_ => "file"
	};

	[RelayCommand]
	private void CycleViewMode() => Mode = Mode switch
	{
		LibraryMode.Tree => LibraryMode.Folders,
		LibraryMode.Folders => LibraryMode.All,
		_ => LibraryMode.Tree
	};

	[ObservableProperty] private bool _isViewOpen;
	[ObservableProperty] private bool _fieldsOpen;
	[ObservableProperty] private bool _advancedOpen;
	[ObservableProperty] private bool _draftOverThumb;
	[ObservableProperty] private bool _draftShowHidden;
	[ObservableProperty] private IReadOnlyList<ChipVm> _viewModeTiles = Array.Empty<ChipVm>();
	[ObservableProperty] private IReadOnlyList<ChipVm> _layoutTiles = Array.Empty<ChipVm>();
	[ObservableProperty] private IReadOnlyList<ChipVm> _sortTiles = Array.Empty<ChipVm>();
	[ObservableProperty] private IReadOnlyList<ChipVm> _orderChips = Array.Empty<ChipVm>();
	[ObservableProperty] private IReadOnlyList<ChipVm> _fieldChips = Array.Empty<ChipVm>();
	[ObservableProperty] private IReadOnlyList<ChipVm> _filterChips = Array.Empty<ChipVm>();

	private static int Selected(IReadOnlyList<ChipVm> chips, int fallback) =>
		chips.FirstOrDefault(c => c.IsSelected)?.Value ?? fallback;

	private static IReadOnlyList<ChipVm> Radio(IEnumerable<(string Label, int Value, string? Glyph)> options, int selected,
		Action<int>? picked = null)
	{
		var list = new List<ChipVm>();
		foreach (var (label, value, glyph) in options)
			list.Add(new ChipVm(label, value, v =>
			{
				foreach (var c in list) c.IsSelected = c.Value == v;
				picked?.Invoke(v);
			}) { Glyph = glyph, IsSelected = value == selected });
		return list;
	}

	[RelayCommand]
	private void OpenView()
	{
		IsSearchOpen = false;
		SearchText = "";

		ViewModeTiles = Radio(new (string, int, string?)[]
		{
			(Loc.T("সব ফোল্ডার"), (int)LibraryMode.Folders, "folder_all"),
			(Loc.T("ফাইল"), (int)LibraryMode.All, "file"),
			(Loc.T("ফোল্ডার"), (int)LibraryMode.Tree, "folder")
		}, (int)Mode);

		LayoutTiles = Radio(new (string, int, string?)[]
		{
			(Loc.T("লিস্ট"), 0, "list"),
			(Loc.T("গ্রিড"), 1, "grid")
		}, IsGrid ? 1 : 0);

		var sorts = new List<(string, int, string?)>
		{
			(Loc.T("নাম"), (int)SortField.Name, "s_title"),
			(Loc.T("তারিখ"), (int)SortField.Date, "s_date"),
			(Loc.T("চালানোর সময়"), (int)SortField.Played, "s_played")
		};
		if (IsVideoKind) sorts.Add((Loc.T("অবস্থা"), (int)SortField.Status, "s_status"));
		sorts.Add((Loc.T("দৈর্ঘ্য"), (int)SortField.Duration, "s_length"));
		sorts.Add((Loc.T("সাইজ"), (int)SortField.Size, "s_size"));
		if (IsVideoKind) sorts.Add((Loc.T("রেজুলেশন"), (int)SortField.Resolution, "s_resolution"));
		sorts.Add((Loc.T("পাথ"), (int)SortField.Path, "s_path"));
		sorts.Add((Loc.T("ধরন"), (int)SortField.Type, "s_type"));

		var descending = SortDescending;
		SortTiles = Radio(sorts, (int)SortField, v => BuildOrderChips((SortField)v, Selected(OrderChips, 0) == 1));
		BuildOrderChips(SortField, descending);

		var current = Fields;
		var fields = new List<ChipVm>();
		void Field(string label, ViewFields flag) => fields.Add(new ChipVm(label, (int)flag, v =>
		{
			var chip = fields.First(c => c.Value == v);
			chip.IsSelected = !chip.IsSelected;
		}) { IsSelected = current.HasFlag(flag) });
		Field(Loc.T("থাম্বনেইল"), ViewFields.Thumbnail);
		Field(Loc.T("দৈর্ঘ্য"), ViewFields.Length);
		Field(Loc.T("এক্সটেনশন"), ViewFields.Extension);
		Field(Loc.T("চালানোর সময়"), ViewFields.Played);
		Field(Loc.T("রেজুলেশন"), ViewFields.Resolution);
		Field(Loc.T("পাথ"), ViewFields.Path);
		Field(Loc.T("সাইজ"), ViewFields.Size);
		Field(Loc.T("তারিখ"), ViewFields.Date);
		FieldChips = fields;

		FilterChips = Radio(_filterLabels.Select((label, i) => (label, i, (string?)null)), FilterValue);

		DraftOverThumb = _settings.GetBool($"{Kind}.LengthOverThumb", true);
		DraftShowHidden = _settings.ShowHiddenFolders;
		FieldsOpen = false;
		AdvancedOpen = false;
		IsViewOpen = true;
	}

	private void BuildOrderChips(SortField field, bool descending)
	{
		var (up, down) = field switch
		{
			SortField.Date or SortField.Played => (Loc.T("পুরনো আগে"), Loc.T("নতুন আগে")),
			SortField.Size or SortField.Duration => (Loc.T("ছোট আগে"), Loc.T("বড় আগে")),
			SortField.Resolution => (Loc.T("কম আগে"), Loc.T("বেশি আগে")),
			SortField.Status => (Loc.T("না দেখা আগে"), Loc.T("দেখা আগে")),
			_ => ("A → Z", "Z → A")
		};
		OrderChips = Radio(new (string, int, string?)[] { (up, 0, null), (down, 1, null) }, descending ? 1 : 0);
	}

	[RelayCommand] private void ToggleFields() => FieldsOpen = !FieldsOpen;
	[RelayCommand] private void ToggleAdvanced() => AdvancedOpen = !AdvancedOpen;
	[RelayCommand] private void CancelView() => IsViewOpen = false;

	[RelayCommand]
	private void ApplyView()
	{
		IsViewOpen = false;
		_suspendRebuild = true;
		try
		{
			if (IsVideoKind)
			{
				Mode = (LibraryMode)Selected(ViewModeTiles, (int)Mode);

				var fields = FieldChips.Where(c => c.IsSelected).Aggregate(ViewFields.None, (a, c) => a | (ViewFields)c.Value);
				_settings.SetInt($"{Kind}.Fields", (int)fields);
				_settings.SetBool($"{Kind}.LengthOverThumb", DraftOverThumb);
				_vmCache.Clear();
			}

			IsGrid = Selected(LayoutTiles, IsGrid ? 1 : 0) == 1;
			SortField = (SortField)Selected(SortTiles, (int)SortField);
			SortDescending = Selected(OrderChips, 0) == 1;
			FilterValue = Selected(FilterChips, FilterValue);
			_settings.ShowHiddenFolders = DraftShowHidden;
		}
		finally
		{
			_suspendRebuild = false;
		}
		Rebuild();
		RaiseState();
	}

	private ViewFields Fields => (ViewFields)_settings.GetInt($"{Kind}.Fields", (int)ViewFields.Default);
}
