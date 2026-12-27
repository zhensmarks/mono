using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using BMachine.UI.Services;

namespace BMachine.UI.ViewModels;

public partial class DynamicIslandViewModel
{
    private readonly HashSet<string> _hiddenWidgets = new(StringComparer.OrdinalIgnoreCase);
    private bool _applyingWidgets;

    public ObservableCollection<IslandWidgetToggle> WidgetToggles { get; } = [];

    /// <summary>Daftar id widget tersembunyi setelah user mengubah toggle.</summary>
    public event Action<string>? WidgetVisibilityChanged;

    public IReadOnlyCollection<string> HiddenWidgets => _hiddenWidgets;

    private bool _applyingPageChoices;
    private string? _lastPinnedPageSetting;

    public ObservableCollection<IslandPageChoice> PageChoices { get; } = [];
    public IReadOnlyList<IslandPageChoice> PageChoiceList => PageChoices.OrderBy(page => page.IsPinned ? 0 : 1)
        .ThenBy(page => page.IsPinned ? page.Order : 0)
        .ThenBy(page => page.IsPinned ? string.Empty : page.Label, StringComparer.CurrentCulture).ToArray();
    public IReadOnlyList<IslandPageChoice> PinnedPages => PageChoices.Where(page => page.IsPinned)
        .OrderBy(page => page.Order).ToArray();
    public IReadOnlyList<IslandPageChoice> AvailablePages => PageChoices.Where(page => !page.IsPinned)
        .OrderBy(page => page.Label, StringComparer.CurrentCulture).ToArray();
    public bool HasAvailablePages => AvailablePages.Count > 0;
    public string? PageSettingsError { get; private set; }
    public event Action<string>? PageSelectionChanged;

    /// <summary>Muat pin/urutan tab tervalidasi. Setting kosong/rusak memakai semua halaman default.</summary>
    public void ApplyPinnedPages(string? stored)
    {
        _applyingPageChoices = true;
        try
        {
            PageChoices.Clear();
            var pinned = IslandPageCatalog.NormalizePinned(stored);
            var pinnedSet = pinned.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var order = pinned.Select((id, index) => (id, index))
                .ToDictionary(item => item.id, item => item.index, StringComparer.OrdinalIgnoreCase);
            foreach (var definition in IslandPageCatalog.All)
            {
                var choice = new IslandPageChoice(definition, pinnedSet.Contains(definition.Id),
                    order.TryGetValue(definition.Id, out var index) ? index : int.MaxValue);
                choice.Changed = OnPageChoiceChanged;
                PageChoices.Add(choice);
            }
            _lastPinnedPageSetting = IslandPageCatalog.SerializePinned(pinned);
            PageSettingsError = null;
        }
        finally { _applyingPageChoices = false; }
        NotifyPageChoiceProperties();
        KeepActivePageReachable();
    }

    public void MovePinnedPage(string id, int newIndex)
    {
        var ordered = PinnedPages.Select(page => page.Id).ToArray();
        var moved = IslandPageCatalog.MovePinned(ordered, id, newIndex);
        _applyingPageChoices = true;
        try
        {
            for (var i = 0; i < moved.Length; i++)
                PageChoices.First(page => page.Id == moved[i]).Order = i;
        }
        finally { _applyingPageChoices = false; }
        SavePageChoices();
    }

    public void ResetPinnedPages()
    {
        ApplyPinnedPages(null);
        PageSelectionChanged?.Invoke(IslandPageCatalog.SerializePinned(PinnedPages.Select(page => page.Id)));
    }

    private void OnPageChoiceChanged(IslandPageChoice changed)
    {
        if (_applyingPageChoices) return;
        if (!changed.IsPinned && PinnedPages.Count == 0)
        {
            _applyingPageChoices = true;
            changed.IsPinned = true;
            _applyingPageChoices = false;
            PageSettingsError = LocalizationRuntime.Current?.GetString("island.page.settingsError", "Keep at least one tab pinned.") ?? "Keep at least one tab pinned.";
            OnPropertyChanged(nameof(PageSettingsError));
            return;
        }

        if (changed.IsPinned)
        {
            var nextOrder = PinnedPages.Where(page => page.Id != changed.Id).Select(page => page.Order).DefaultIfEmpty(-1).Max() + 1;
            _applyingPageChoices = true;
            changed.Order = nextOrder;
            _applyingPageChoices = false;
        }
        else
        {
            _applyingPageChoices = true;
            var ordered = PinnedPages.Select(page => page.Id).ToArray();
            for (var i = 0; i < ordered.Length; i++) PageChoices.First(page => page.Id == ordered[i]).Order = i;
            _applyingPageChoices = false;
        }
        PageSettingsError = null;
        SavePageChoices();
    }

    private void SavePageChoices()
    {
        var normalized = IslandPageCatalog.SerializePinned(PinnedPages.Select(page => page.Id));
        if (normalized == _lastPinnedPageSetting) return;
        _lastPinnedPageSetting = normalized;
        NotifyPageChoiceProperties();
        KeepActivePageReachable();
        PageSelectionChanged?.Invoke(normalized);
    }

    private void KeepActivePageReachable()
    {
        var current = IslandPageCatalog.All.FirstOrDefault(page => page.Route == DailyPage)?.Id;
        var next = IslandPageCatalog.GetRoute(IslandPageCatalog.GetActiveAfterUnpin(current, PinnedPages.Select(page => page.Id).ToArray()));
        if (next is not null && next != DailyPage) DailyPage = next;
        UpdateActivePageChoices();
    }

    private void UpdateActivePageChoices()
    {
        var activeId = IslandPageCatalog.All.FirstOrDefault(page => page.Route == DailyPage)?.Id;
        foreach (var page in PageChoices) page.IsActive = page.Id == activeId;
    }

    private void NotifyPageChoiceProperties()
    {
        OnPropertyChanged(nameof(PageChoiceList));
        OnPropertyChanged(nameof(PinnedPages));
        OnPropertyChanged(nameof(AvailablePages));
        OnPropertyChanged(nameof(HasAvailablePages));
        OnPropertyChanged(nameof(PageSettingsError));
    }

    public void ApplyHiddenWidgets(string? stored)
    {
        _applyingWidgets = true;
        try
        {
            _hiddenWidgets.Clear();
            foreach (var id in IslandWidgets.Parse(stored)) _hiddenWidgets.Add(id);
            foreach (var toggle in WidgetToggles) toggle.IsVisible = !_hiddenWidgets.Contains(toggle.Id);
        }
        finally
        {
            _applyingWidgets = false;
        }
        NotifyWidgetProperties();
    }

    private void OnWidgetToggleChanged(IslandWidgetToggle toggle)
    {
        if (_applyingWidgets) return;
        var definition = IslandWidgets.All.First(w => w.Id == toggle.Id);
        var otherVisible = IslandWidgets.ForPage(definition.Page).Count(w => w.Id != toggle.Id && IsWidgetVisible(w.Id));
        if (!toggle.IsVisible && otherVisible == 0)
        {
            // Jangan biarkan satu halaman kosong total: kembalikan toggle terakhir.
            _applyingWidgets = true;
            toggle.IsVisible = true;
            _applyingWidgets = false;
            return;
        }
        if (toggle.IsVisible) _hiddenWidgets.Remove(toggle.Id);
        else _hiddenWidgets.Add(toggle.Id);
        NotifyWidgetProperties();
        WidgetVisibilityChanged?.Invoke(IslandWidgets.Serialize(_hiddenWidgets));
    }

    private bool IsWidgetVisible(string id) => !_hiddenWidgets.Contains(id);

    private int VisibleCount(string page) => IslandWidgets.ForPage(page).Count(w => IsWidgetVisible(w.Id));

    // Pilih jumlah kolom yang membagi rata jumlah widget supaya UniformGrid tidak menyisakan lubang.
    private static int ColumnsFor(int count) => count switch
    {
        <= 1 => 1,
        2 => 2,
        3 => 3,
        4 => 2,
        5 => 1,
        _ => count % 3 == 0 ? 3 : 2
    };

    public bool ShowHomeClock => IsWidgetVisible("home.clock");
    public bool ShowHomeMedia => IsWidgetVisible("home.media");
    public bool ShowHomeFocus => IsWidgetVisible("home.focus");
    public bool ShowHomeSchedule => IsWidgetVisible("home.schedule");
    public int HomeColumns => ColumnsFor(VisibleCount(IslandWidgets.Home));

    public bool ShowDeskFocus => IsWidgetVisible("desk.focus");
    public bool ShowDeskWater => IsWidgetVisible("desk.water");
    public int DeskColumns => ColumnsFor(VisibleCount(IslandWidgets.Desk));

    public bool ShowFilesClipboard => IsWidgetVisible("files.clipboard");
    public bool ShowFilesRecent => IsWidgetVisible("files.recent");
    public bool ShowFilesPhone => IsWidgetVisible("files.phone");
    public int FilesColumns => ColumnsFor(VisibleCount(IslandWidgets.Files));

    public bool ShowMediaPlayer => IsWidgetVisible("media.player");
    public bool ShowMediaLyrics => IsWidgetVisible("media.lyrics");
    public int MediaColumns => ColumnsFor(VisibleCount(IslandWidgets.Media));

    public bool ShowCalendarMonth => IsWidgetVisible("calendar.month");
    public bool ShowCalendarToday => IsWidgetVisible("calendar.today");
    public int CalendarColumns => ColumnsFor(VisibleCount(IslandWidgets.Calendar));

    private void NotifyWidgetProperties()
    {
        foreach (var name in new[]
        {
            nameof(ShowHomeClock), nameof(ShowHomeMedia), nameof(ShowHomeFocus), nameof(ShowHomeSchedule), nameof(HomeColumns),
            nameof(ShowDeskFocus), nameof(ShowDeskWater), nameof(DeskColumns),
            nameof(ShowFilesClipboard), nameof(ShowFilesRecent), nameof(ShowFilesPhone), nameof(FilesColumns),
            nameof(ShowMediaPlayer), nameof(ShowMediaLyrics), nameof(MediaColumns),
            nameof(ShowMediaPlayerEffective), nameof(ShowMediaLyricsEffective), nameof(MediaColumnsEffective),
            nameof(ShowCalendarMonth), nameof(ShowCalendarToday), nameof(CalendarColumns)
        }) OnPropertyChanged(name);
    }
}
