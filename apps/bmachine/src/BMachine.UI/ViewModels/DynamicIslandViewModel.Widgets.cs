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
            nameof(ShowFilesClipboard), nameof(ShowFilesRecent), nameof(FilesColumns),
            nameof(ShowMediaPlayer), nameof(ShowMediaLyrics), nameof(MediaColumns),
            nameof(ShowMediaPlayerEffective), nameof(ShowMediaLyricsEffective), nameof(MediaColumnsEffective),
            nameof(ShowCalendarMonth), nameof(ShowCalendarToday), nameof(CalendarColumns)
        }) OnPropertyChanged(name);
    }
}
