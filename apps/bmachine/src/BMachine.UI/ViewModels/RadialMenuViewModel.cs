using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using BMachine.SDK;
using BMachine.UI.Models;
using Avalonia;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Messaging;

namespace BMachine.UI.ViewModels;

public partial class RadialMenuViewModel : ObservableObject, CommunityToolkit.Mvvm.Messaging.IRecipient<BMachine.UI.Messages.ScriptOrderChangedMessage>, CommunityToolkit.Mvvm.Messaging.IRecipient<BMachine.UI.Messages.RadialSubmenuDisplayChangedMessage>
{
    private readonly IDatabase? _database;
    private readonly IMessenger _messenger;
    private readonly Services.IProcessLogService? _logService;
    private readonly BMachine.Core.Platform.IPlatformService _platformService;
    
    private const int MaxVisibleItems = RadialLayout.InnerCapacity;
    private const double CanvasSize = 200.0;
    private const double CenterX = 100.0;
    private const double CenterY = 100.0;
    private const double ItemRadius = RadialLayout.InnerRadius;    // Distance from center to item (Middle of 44 inward and 100 outward)
    private const double ButtonSize = 36.0;
    private const double LabelOffset = 30.0;   // Extra distance for label from item center
    
    [ObservableProperty]
    private bool _isVisible;

    partial void OnIsVisibleChanged(bool value)
    {
        if (value) return;
        StopSubmenuDwell();
        ClearSubmenu();
        HighlightItem(null);
    }

    [ObservableProperty]
    private Thickness _menuMargin; 

    public ObservableCollection<RadialMenuItem> MasterItems { get; } = new();
    public ObservableCollection<RadialMenuItem> ActionItems { get; } = new();
    
    /// <summary>
    /// Items currently visible on screen (subset based on current page)
    /// </summary>
    public ObservableCollection<RadialMenuItem> VisibleItems { get; } = new();

    /// <summary>
    /// Cincin luar: pilihan tab DOC yang muncul mengelilingi item SEND-TEXT /
    /// SEND-LOGO. Menu utama (VisibleItems) tidak pernah diganti.
    /// </summary>
    public ObservableCollection<RadialMenuItem> SubmenuItems { get; } = new();

    // Manual property — not using [ObservableProperty] because HighlightItem 
    // needs direct field access to avoid MVVMTK0034 warnings
    private RadialMenuItem? _currentHighlightedItem;
    public RadialMenuItem? HighlightedItem
    {
        get => _currentHighlightedItem;
        private set => SetProperty(ref _currentHighlightedItem, value);
    }

    [ObservableProperty] private string _customScriptsPath = "";
    
    /// <summary>
    /// Current page: 0 = main, 1 = more
    /// </summary>
    [ObservableProperty] private int _currentPage;
    private DateTime _lastPageSwitchTime = DateTime.MinValue;

    // --- Submenu tab DOC (SEND-TEXT / SEND-LOGO) -------------------------
    internal static bool IsDocActionScript(string fileName, string displayName)
    {
        var normFile = fileName.Replace("-", "").Replace("_", "").Replace(" ", "").ToLowerInvariant();
        if (normFile.StartsWith("sendtext") || normFile.StartsWith("sendlogo"))
            return true;
        var normName = displayName.Replace("-", "").Replace("_", "").Replace(" ", "").ToLowerInvariant();
        if (normName.Contains("sendtext") || normName.Contains("sendlogo"))
            return true;
        return false;
    }

    /// <summary>Script induk submenu; "" = tidak sedang di submenu.</summary>
        private string _submenuScriptPath = "";

        /// <summary>Item induk yang cincin luarnya sedang terbuka (null = tidak ada).</summary>
        private RadialMenuItem? _submenuOwner;

    /// <summary>Batas dalam band luar (px dari pusat jendela 320x320).</summary>
    private const double OuterBandMin = 102.0;
    /// <summary>Batas luar band luar (px dari pusat jendela 320x320).</summary>
    private const double OuterBandMax = 154.0;
    /// <summary>Tab hasil query terakhir (dipakai saat membangun item submenu).</summary>
    private List<Messages.DocTabSnapshot>? _submenuTabs;
    /// <summary>True kalau busur luar tab DOC sedang tampil.</summary>
    public bool HasOuterRing => SubmenuItems.Count > 0;

    /// <summary>Daerah TOOLBOX (nama display tanpa prefix _tb_) dipakai saat
    /// membangun cincin luar grup, supaya label yang tampil bersih. Urutannya
    /// sama dengan _toolboxGroupFiles.</summary>
    private List<string>? _toolboxGroupLabels;
    /// <summary>Daerah file _tb_*.jsx hasil pindai terakhir (folder Action).</summary>
    private List<string>? _toolboxGroupFiles;
    /// <summary>True kalau cincin luar saat ini berasal dari grup TOOLBOX
    /// (bukan submenu tab DOC). Dipakai ExecuteItem untuk lewati PrepareDocSend.</summary>
    private bool _outerIsToolboxGroup;

    /// <summary>Item yang sedang didwell untuk membuka submenu.</summary>
    private RadialMenuItem? _dwellCandidate;
    private Avalonia.Threading.DispatcherTimer? _submenuDwellTimer;

    /// <summary>Dwell hover (ms) sebelum submenu tab DOC muncul.</summary>
    private const int SubmenuDwellMs = 300;
    private const int SubmenuExitGraceMs = 225;
    private Avalonia.Threading.DispatcherTimer? _submenuExitTimer;
    private RadialMenuItem? _exitNavigationItem;
    
    /// <summary>
    /// Whether the total item count exceeds MaxVisibleItems
    /// </summary>
    [ObservableProperty] private bool _hasMoreItems;

    /// <summary>
    /// Start angle of the highlighted wedge (for PieWedge binding)
    /// </summary>
    [ObservableProperty] private double _wedgeStart;

    /// <summary>
    /// Sweep angle of the highlighted wedge (for PieWedge binding)
    /// </summary>
    [ObservableProperty] private double _wedgeSweep;

    /// <summary>
    /// Whether the pie wedge should be visible
    /// </summary>
    [ObservableProperty] private bool _isWedgeVisible;

    /// <summary>
    /// Label text for currently highlighted item
    /// </summary>
    [ObservableProperty] private string _highlightLabel = "";

    /// <summary>
    /// X position for the highlight label
    /// </summary>
    [ObservableProperty] private double _highlightLabelX;

    /// <summary>
    /// Y position for the highlight label
    /// </summary>
    [ObservableProperty] private double _highlightLabelY;

    /// <summary>
    /// Whether label is on left side (affects alignment)
    /// </summary>
    [ObservableProperty] private bool _isLabelOnLeft;

    // Center Dynamic Texts
    [ObservableProperty] private string _centerTextTitle = "";
    [ObservableProperty] private string _centerTextSubtitle = "";

    /// <summary>Mode tampilan cincin luar aktif; disebarkan ke tiap item submenu.</summary>
    [ObservableProperty] private string _submenuDisplayMode = RadialSubmenuDisplay.Auto;
    partial void OnSubmenuDisplayModeChanged(string value)
    {
        var mode = RadialSubmenuDisplay.Normalize(value);
        foreach (var item in SubmenuItems) item.SubmenuDisplayMode = mode;
    }

    public void Receive(BMachine.UI.Messages.RadialSubmenuDisplayChangedMessage message)
        => SubmenuDisplayMode = RadialSubmenuDisplay.Normalize(message.Value);

    public RadialMenuViewModel(IDatabase? database, Services.IProcessLogService? logService = null,
        BMachine.Core.Platform.IPlatformService? platformService = null, IMessenger? messenger = null)
    {
        _database = database;
        _logService = logService;
        _platformService = platformService ?? BMachine.Core.Platform.PlatformServiceFactory.Get();
        
        _messenger = messenger ?? WeakReferenceMessenger.Default;
        _messenger.RegisterAll(this);

        SubmenuItems.CollectionChanged += (_, e) =>
        {
            OnPropertyChanged(nameof(HasOuterRing));
            if (e.NewItems != null)
                foreach (var item in e.NewItems.OfType<RadialMenuItem>())
                    item.SubmenuDisplayMode = SubmenuDisplayMode;
        };
        SubmenuDisplayMode = RadialSubmenuDisplay.Current;

        LoadScripts();
    }
    
    public void Receive(BMachine.UI.Messages.ScriptOrderChangedMessage message)
    {
        LoadScripts();
    }

    public void ReloadScripts()
    {
        LoadScripts();
    }

    private void LoadScripts()
        {
            // Bersihkan cincin luar tab DOC kalau script dimuat ulang.
            ClearSubmenu();

            MasterItems.Clear();
        ActionItems.Clear();
        LoadMetadata();

        var baseDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts");
        
        // Action Scripts Only (.jsx and .pyw)
        var actionPath = Path.Combine(baseDir, "Action");
        var allActionJsx = new List<string>();
        if (Directory.Exists(actionPath))
            allActionJsx = Directory.GetFiles(actionPath, "*.jsx").ToList();

        var customGroups = LoadRadialGroups();
        var groupMemberNames = new HashSet<string>(
            customGroups.SelectMany(g => g.Members), StringComparer.OrdinalIgnoreCase);

        if (Directory.Exists(actionPath))
        {
            foreach (var f in Directory.GetFiles(actionPath, "*.jsx"))
            {
                var fn = Path.GetFileName(f);
                if (fn.StartsWith("_")) continue;                       // _tb_*: diliput grup TOOLBOX
                if (fn.Equals("TOOLBOX.jsx", StringComparison.OrdinalIgnoreCase)) continue; // grup radial menggantikan file toolbox
                if (groupMemberNames.Contains(fn)) continue;            // anggota grup diliput grup terkait
                AddItem(ActionItems, f, false);
            }
            foreach (var f in Directory.GetFiles(actionPath, "*.pyw"))
            {
                var fn = Path.GetFileName(f);
                if (groupMemberNames.Contains(fn)) continue;
                AddItem(ActionItems, f, false);
            }

            // Group by TOOLBOX: gather all "_tb_"-marked .jsx files into a
            // single group item on the inner ring; dwell-hover opens an
            // outer ring listing the _tb_ scripts (display names without
            // the prefix). Urutan grup ikut metadata (scripts.json, key
            // "__tb_group__") sehingga bisa di-pindah posisinya lewat
            // Settings; tidak lagi dipaksa paling atas (Order=-1).
            var tbFiles = OrderedGroupFiles(RadialLayout.ScriptToolboxKey, RadialLayout.ScriptToolboxFiles(allActionJsx));

            var tbConfig = _scriptAliases.TryGetValue("__tb_group__", out var c) ? c : new ScriptConfig();
            if (tbFiles.Count > 0 && tbConfig.Enabled)
            {
                var fullNames = tbFiles
                    .Select(MemberDisplay)
                    .Where(s => s.Length > 0)
                    .ToList();

                ActionItems.Add(new RadialMenuItem
                {
                    FullName = string.IsNullOrWhiteSpace(tbConfig.Name) ? "TOOLBOX" : tbConfig.Name,
                    ShortName = string.IsNullOrWhiteSpace(tbConfig.Code) ? "TB" : tbConfig.Code,
                    ScriptPath = string.Empty,
                    IsMaster = false,
                    Order = tbConfig.Order,
                    Icon = ResolveIcon(string.IsNullOrWhiteSpace(tbConfig.IconKey) ? "IconGrid" : tbConfig.IconKey),
                    HasSubmenu = false,
                    IsGroupSubmenu = true,
                    GroupSubmenuLabels = fullNames,
                    GroupMembers = tbFiles
                });

                // Kompabilitas jalur lama (submenu tab DOC masih pakai field ini).
                _toolboxGroupFiles = tbFiles;
                _toolboxGroupLabels = fullNames;
            }

            // Grup custom buatan user (file __groups__.json di AppData):
            // tiap grup jadi SATU item di cincin dalam, dwell membuka cincin
            // luar berisi file anggotanya. File anggota boleh sama dengan
            // file biasa (bukan wajib prefix) — tidak ada file yang hilang,
            // cuma dapat akses cepat kedua lewat grup.
            foreach (var group in customGroups)
            {
                var memberPaths = OrderedGroupFiles(group.Key, RadialLayout.GroupFiles(actionPath, group));
                if (memberPaths.Count == 0) continue;

                var labels = memberPaths
                    .Select(MemberDisplay)
                    .Where(s => s.Length > 0)
                    .ToList();

                int groupOrder = group.Order;
                string groupName = group.Name;
                string groupCode = group.Code;
                string groupIcon = group.IconKey;
                if (_scriptAliases.TryGetValue(group.Key, out var grpAlias))
                {
                    if (!grpAlias.Enabled) continue;
                    groupOrder = grpAlias.Order;
                    if (!string.IsNullOrWhiteSpace(grpAlias.Name)) groupName = grpAlias.Name;
                    if (!string.IsNullOrWhiteSpace(grpAlias.Code)) groupCode = grpAlias.Code;
                    if (!string.IsNullOrWhiteSpace(grpAlias.IconKey)) groupIcon = grpAlias.IconKey;
                }

                ActionItems.Add(new RadialMenuItem
                {
                    FullName = groupName,
                    ShortName = string.IsNullOrWhiteSpace(groupCode)
                        ? RadialMenuItem.GenerateShortName(groupName)
                        : groupCode,
                    ScriptPath = string.Empty,
                    IsMaster = false,
                    Order = groupOrder,
                    Icon = ResolveIcon(string.IsNullOrWhiteSpace(groupIcon) ? "IconGrid" : groupIcon),
                    HasSubmenu = false,
                    IsGroupSubmenu = true,
                    GroupSubmenuLabels = labels,
                    GroupMembers = memberPaths
                });
            }
        }
        if (Directory.Exists(baseDir))
        {
            foreach (var f in Directory.GetFiles(baseDir, "*.pyw"))
            {
                var fn = Path.GetFileName(f);
                if (groupMemberNames.Contains(fn)) continue;
                AddItem(ActionItems, f, false);
            }
        }

        // Sort ActionItems
        var sorted = ActionItems.OrderBy(x => x.Order).ThenBy(x => x.FullName).ToList();
        ActionItems.Clear();
        foreach (var item in sorted) ActionItems.Add(item);

        HasMoreItems = ActionItems.Count > MaxVisibleItems;
        CurrentPage = 0;
        BuildVisibleItems();
    }

    /// <summary>
    /// Baca daftar grup custom radial dari __groups__.json (folder AppData,
    /// bersebelahan dengan scripts.json). File tidak ada / rusak = daftar kosong,
    /// radial menu tetap jalan seperti biasa.
    /// </summary>
    private static List<BMachine.UI.Models.RadialGroupConfig> LoadRadialGroups()
    {
        try
        {
            var path = System.IO.Path.Combine(
                BMachine.Core.Platform.PlatformServiceFactory.Get().GetAppDataDirectory(),
                "__groups__.json");
            if (!System.IO.File.Exists(path)) return new List<BMachine.UI.Models.RadialGroupConfig>();
            var json = System.IO.File.ReadAllText(path);
            return System.Text.Json.JsonSerializer.Deserialize<List<BMachine.UI.Models.RadialGroupConfig>>(json)
                   ?? new List<BMachine.UI.Models.RadialGroupConfig>();
        }
        catch { return new List<BMachine.UI.Models.RadialGroupConfig>(); }
    }

    /// <summary>
    /// Rebuild VisibleItems based on CurrentPage
    /// </summary>
    private static Avalonia.Media.StreamGeometry? ResolveIcon(string key)
    {
        if (Application.Current?.TryGetResource(key, null, out var resource) == true)
            return resource as Avalonia.Media.StreamGeometry;

        return null;
    }

    private void BuildVisibleItems()
            {
                StopSubmenuDwell(); // dwell batal saat isi menu diganti
                ClearSubmenu();
                VisibleItems.Clear();
                HighlightItem(null);

            if (ActionItems.Count <= MaxVisibleItems)
        {
            // All items fit — no More button needed
            foreach (var item in ActionItems)
            {
                item.IsNavigation = false;
                item.NavigationType = "";
                VisibleItems.Add(item);
            }
        }
        else if (CurrentPage == 0)
        {
            // Page 1: first 7 items + More button
            for (int i = 0; i < Math.Min(MaxVisibleItems, ActionItems.Count); i++)
            {
                ActionItems[i].IsNavigation = false;
                ActionItems[i].NavigationType = "";
                VisibleItems.Add(ActionItems[i]);
            }
            
            // Add "More" navigation item
            VisibleItems.Add(new RadialMenuItem
            {
                FullName = "More",
                ShortName = "MORE",
                Icon = ResolveIcon("IconMoreHorizontal"),
                IsNavigation = true,
                NavigationType = "more"
            });
        }
        else
        {
            // Page 2: remaining items + Back button
            for (int i = MaxVisibleItems; i < ActionItems.Count; i++)
            {
                ActionItems[i].IsNavigation = false;
                ActionItems[i].NavigationType = "";
                VisibleItems.Add(ActionItems[i]);
            }
            
            // Add "Back" navigation item
            VisibleItems.Add(new RadialMenuItem
            {
                FullName = "Back",
                ShortName = "BACK",
                Icon = ResolveIcon("IconArrowLeft"),
                IsNavigation = true,
                NavigationType = "back"
            });
        }

        ArrangeItems();
    }

    /// <summary>
        /// Cincin luar: satu segmen per tab DOC (teks = nomor tab, hub = judul
        /// tab), digelar mengelilingi item induk pada grid 45°.
        /// </summary>
        private void BuildOuterSubmenu(double parentAngle)
        {
            SubmenuItems.Clear();
            var tabs = RadialLayout.Order(_submenuTabs ?? new(), tab => tab.Id, OuterOrder(Path.GetFileName(_submenuScriptPath)));
            int n = tabs.Length;
            if (n == 0) return;

            // Busur segmen luar simetris di sekitar sudut item induk:
            // n=2 -> Tab 1 di parent - 22.5°, Tab 2 di parent + 22.5°
            // Garis batas antar-tab tepat menunjuk keluar dari sudut parentAngle.
            for (int i = 0; i < n; i++)
            {
                var tab = tabs[i];
                var item = new RadialMenuItem
                {
                    FullName = string.IsNullOrWhiteSpace(tab.Title) ? $"Tab {tab.Number}" : tab.Title,
                    ShortName = tab.Number.ToString(),
                    ScriptPath = _submenuScriptPath,
                    TabId = tab.Id,
                    Angle = RadialLayout.OuterAngle(parentAngle, i, n)
                };
                PlaceOuterItem(item, RadialLayout.OuterRadius);
                SubmenuItems.Add(item);
            }
        }

        /// <summary>Hitung posisi X/Y dan sudut rotasi teks di kanvas 320x320 untuk segmen cincin luar.</summary>
        private static void PlaceOuterItem(RadialMenuItem item, double radius)
        {
            double trigAngleRad = (item.Angle - 90.0) * (Math.PI / 180.0);
            double itemCenterX = 160.0 + radius * Math.Cos(trigAngleRad);
            double itemCenterY = 160.0 + radius * Math.Sin(trigAngleRad);
            // Kotak konten 60x28 berpusat tepat di (itemCenterX, itemCenterY)
            item.X = itemCenterX - 30.0;
            item.Y = itemCenterY - 14.0;
            item.WedgeSweepAngle = 45.0;
            item.WedgeStartAngle = ((item.Angle - 22.5) % 360.0 + 360.0) % 360.0;

            // Sudut rotasi tangensial agar teks mengikuti lengkungan dan arah segmen
            double rot = item.Angle;
            if (rot > 180) rot -= 360;
            if (rot > 90) rot -= 180;
            else if (rot < -90) rot += 180;
            item.TextRotation = rot;
        }

        /// <summary>Tutup cincin luar (dipanggil saat menu dibuka ulang / reload).</summary>
        private void ClearSubmenu()
        {
            // Item yang sedang di-highlight bisa berasal dari cincin luar; setelah
            // cincinnya hilang, highlight-nya juga harus dilepas supaya wedge/label
            // tidak tertinggal menunjuk item yang sudah tidak ada.
            bool highlightedWasOuter = _currentHighlightedItem != null
                && SubmenuItems.Contains(_currentHighlightedItem);

            CancelSubmenuExit();
            _submenuScriptPath = "";
            _submenuTabs = null;
            _outerIsToolboxGroup = false;
            _submenuOwner = null;
            SubmenuItems.Clear();

            if (highlightedWasOuter) HighlightItem(null);

        }

        private void BeginSubmenuExit(RadialMenuItem? navigationItem = null)
        {
            if (_submenuOwner == null || !HasOuterRing) return;
            _exitNavigationItem = navigationItem;

            // Bound the crossing by the first miss; more move events do not extend it.
            if (_submenuExitTimer?.IsEnabled == true) return;
            if (_submenuExitTimer == null)
            {
                _submenuExitTimer = new Avalonia.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(SubmenuExitGraceMs)
                };
                _submenuExitTimer.Tick += OnSubmenuExitTick;
            }
            _submenuExitTimer.Start();
        }

        private void CancelSubmenuExit()
        {
            _submenuExitTimer?.Stop();
            _exitNavigationItem = null;
        }

        private void OnSubmenuExitTick(object? sender, EventArgs e)
        {
            var navigationItem = _exitNavigationItem;
            ClearSubmenu();
            if (IsVisible && navigationItem != null && VisibleItems.Contains(navigationItem))
                TryNavigate(navigationItem);
        }

        /// <summary>
        /// Arrange items in a full circle (360°), evenly spaced.
    /// The "More" / "Back" button is always placed at the bottom (270° in trig = South).
    /// </summary>
    private void ArrangeItems()
    {
        if (VisibleItems.Count == 0) return;

        // We use a fixed 8-slot grid corresponding to 0, 45, 90, 135, 180, 225, 270, 315.
        // Navigation item is ALWAYS at 180 (South).
        // Other items fill slots closest to 0 (North) first.
        var sortedNonNav = VisibleItems.Where(i => !i.IsNavigation).Take(RadialLayout.InnerCapacity).ToList();
        
        // Assign slots 
        for (int i = 0; i < sortedNonNav.Count; i++)
        {
            sortedNonNav[i].Angle = RadialLayout.InnerAngle(i);
        }

        foreach (var item in VisibleItems)
        {
            if (item.IsNavigation)
            {
                item.Angle = 180;
            }

            double angleDeg = item.Angle;
            
            // Convert "0=Top" system to standard trig
            double trigAngleDeg = angleDeg - 90;
            double trigAngleRad = trigAngleDeg * (Math.PI / 180.0);

            // Item position
            double itemCenterX = CenterX + ItemRadius * Math.Cos(trigAngleRad);
            double itemCenterY = CenterY + ItemRadius * Math.Sin(trigAngleRad);
            item.X = itemCenterX - ButtonSize / 2;
            item.Y = itemCenterY - ButtonSize / 2;

            // Label position (further out from center)
            double labelDist = ItemRadius + LabelOffset;
            double labelCenterX = CenterX + labelDist * Math.Cos(trigAngleRad);
            double labelCenterY = CenterY + labelDist * Math.Sin(trigAngleRad);
            item.LabelX = labelCenterX;
            item.LabelY = labelCenterY;

            // Determine label side based on angle
            item.LabelSide = (angleDeg > 180 && angleDeg < 360) ? "Left" : "Right";
            
            // Assign wedge size for the highlight
            item.WedgeSweepAngle = 45.0; // Fixed sweep for the 8-slice pie grid
            item.WedgeStartAngle = angleDeg - 22.5; 
        }
    }

    /// <summary>Cari item yang paling dekat sudutnya (hitungan 0 = Utara, searah jarum jam).</summary>
    private static RadialMenuItem? ClosestByAngle(IEnumerable<RadialMenuItem> items, double angle, out double minDiff)
    {
        RadialMenuItem? closest = null;
        minDiff = double.MaxValue;
        foreach (var item in items)
        {
            double diff = Math.Abs(angle - item.Angle);
            if (diff > 180) diff = 360 - diff;
            if (diff < minDiff)
            {
                minDiff = diff;
                closest = item;
            }
        }
        return closest;
    }

    public void UpdateHighlight(Point mousePos, Size windowSize) =>
        UpdateHighlight(mousePos, windowSize, isRelease: false);

    public void UpdateReleaseHighlight(Point mousePos, Size windowSize) =>
        UpdateHighlight(mousePos, windowSize, isRelease: true);

    public void PointerLeftWheel()
    {
        HighlightItem(null);
        StopSubmenuDwell();
        BeginSubmenuExit();
    }

    private void UpdateHighlight(Point mousePos, Size windowSize, bool isRelease)
    {
        if (isRelease) StopSubmenuDwell();
        double dx = mousePos.X - windowSize.Width / 2;
        double dy = mousePos.Y - windowSize.Height / 2;
        double dist = Math.Sqrt(dx * dx + dy * dy);

        if (dist < 40 || dist > OuterBandMax)
        {
            if (isRelease)
            {
                HighlightItem(null);
                ClearSubmenu();
            }
            else PointerLeftWheel();
            return;
        }

        // 0 = North, clockwise. The empty part of the outer band isn't an item.
        double angle = (Math.Atan2(dy, dx) * (180 / Math.PI) + 450) % 360;
        if (HasOuterRing && dist >= OuterBandMin)
        {
            var nearest = ClosestByAngle(SubmenuItems, angle, out var outerDiff);
            // Adjacent petals share a seam; a straight move along it isn't a miss.
            var outer = outerDiff <= RadialLayout.OuterStep(SubmenuItems.Count) / 2 ? nearest : null;
            HighlightItem(outer);
            StopSubmenuDwell();
            if (outer != null) CancelSubmenuExit();
            else if (isRelease) ClearSubmenu();
            else BeginSubmenuExit();
            return;
        }

        var nearestInner = ClosestByAngle(VisibleItems, angle, out var innerDiff);
        var inner = innerDiff < 22.5 ? nearestInner : null;
        bool overOwner = inner != null && ReferenceEquals(_submenuOwner, inner);
        if (overOwner) CancelSubmenuExit();
        else if (isRelease) ClearSubmenu();
        else BeginSubmenuExit(inner?.IsNavigation == true ? inner : null);

        if (inner?.IsNavigation == true)
        {
            // A chord to a petal can cross MORE/BACK. Only turn the page if
            // navigation outlasts the crossing, or there is no fan to cross.
            HighlightItem(null);
            StopSubmenuDwell();
            if (!HasOuterRing) TryNavigate(inner);
            return;
        }

        if ((DateTime.UtcNow - _lastPageSwitchTime).TotalMilliseconds < 250) return;
        HighlightItem(inner);
        if (!isRelease) UpdateSubmenuDwell(overOwner ? null : inner);
    }

    private void TryNavigate(RadialMenuItem item)
    {
        var now = DateTime.UtcNow;
        if ((now - _lastPageSwitchTime).TotalMilliseconds < 400) return;
        if (item.NavigationType is not ("more" or "back")) return;
        _lastPageSwitchTime = now;
        CurrentPage = item.NavigationType == "more" ? 1 : 0;
        BuildVisibleItems();
    }

    private void HighlightItem(RadialMenuItem? item)
    {
        if (_currentHighlightedItem != item)
        {
            if (_currentHighlightedItem != null) _currentHighlightedItem.IsHighlighted = false;
            _currentHighlightedItem = item;
            
            if (_currentHighlightedItem != null)
            {
                _currentHighlightedItem.IsHighlighted = true;

                // Update wedge — wedge cincin DALAM hanya untuk item roda utama.
                // Item submenu (tab DOC maupun anggota grup) sudah punya wedge sendiri di
                // cincin luar; kalau ini ikut tampil, dua sektor menyala sekaligus
                // ("2-2 nya nyala, harusnya yang di dalam tidak ikut menyala").
                WedgeStart = _currentHighlightedItem.WedgeStartAngle;
                WedgeSweep = _currentHighlightedItem.WedgeSweepAngle;
                IsWedgeVisible = VisibleItems.Contains(_currentHighlightedItem);

                
                // Update label
                HighlightLabel = _currentHighlightedItem.FullName;
                HighlightLabelX = _currentHighlightedItem.LabelX;
                HighlightLabelY = _currentHighlightedItem.LabelY;
                IsLabelOnLeft = _currentHighlightedItem.LabelSide == "Left";
                
                // Update Center Text
                CenterTextTitle = _currentHighlightedItem.FullName.ToUpper();
                CenterTextSubtitle = "Select";
            }
            else
            {
                IsWedgeVisible = false;

                HighlightLabel = "";
                CenterTextTitle = "";
                CenterTextSubtitle = "";
            }
            
            OnPropertyChanged(nameof(HighlightedItem)); 
        }
    }

    /// <summary>
        /// Reset to page 1 when menu is shown
        /// </summary>
        public void ResetPage()
        {
            _lastPageSwitchTime = DateTime.MinValue;
            CurrentPage = 0;
            BuildVisibleItems();
        }

        // ============================================================
        // Submenu tab DOC (SEND-TEXT / SEND-LOGO)
        // ============================================================

        /// <summary>
        /// Kelola timer dwell: hover item ber-HasSubmenu ATAU ber-IsGroupSubmenu
        /// (di luar submenu) selama SubmenuDwellMs membuka submenu (tab DOC atau
        /// grup TOOLBOX _tb_*.jsx).
        /// </summary>
        private void UpdateSubmenuDwell(RadialMenuItem? item)
        {
            bool canDwell = item != null
                && (item.HasSubmenu || item.IsGroupSubmenu)
                && !item.IsNavigation;

            if (!canDwell)
            {
                StopSubmenuDwell();
                return;
            }

            if (ReferenceEquals(_dwellCandidate, item)) return; // sudah berjalan

            _dwellCandidate = item;
            _submenuDwellTimer?.Stop();
            _submenuDwellTimer ??= new Avalonia.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(SubmenuDwellMs)
            };
            _submenuDwellTimer.Tick -= OnSubmenuDwellTick;
            _submenuDwellTimer.Tick += OnSubmenuDwellTick;
            _submenuDwellTimer.Start();
        }

        private void StopSubmenuDwell()
        {
            _submenuDwellTimer?.Stop();
            _dwellCandidate = null;
        }

        private void OnSubmenuDwellTick(object? sender, EventArgs e)
        {
            _submenuDwellTimer?.Stop();
            var candidate = _dwellCandidate;
            _dwellCandidate = null;
            if (!IsVisible || candidate == null || !VisibleItems.Contains(candidate)
                || !ReferenceEquals(candidate, HighlightedItem)) return;
            if (ReferenceEquals(candidate, _submenuOwner) && HasOuterRing) return;
            ClearSubmenu();
            TryEnterSubmenu(candidate);
        }

        /// <summary>
        /// Ambil daftar tab DOC lewat BatchViewModel (fresh dari memori).
        /// null = BatchViewModel belum ada / tidak membalas → submenu tidak muncul,
        /// perilaku lama (kirim pakai tab aktif) tetap berlaku.
        /// </summary>
        private List<Messages.DocTabSnapshot>? QueryDocTabs()
        {
            try
            {
                var msg = new Messages.GetDocTabsRequestMessage();
                _messenger.Send(msg);
                if (msg.HasReceivedResponse)
                    return msg.Response.ToList();
            }
            catch (Exception ex)
            {
                _logService?.AddLog($"[WARNING] Gagal mengambil daftar tab DOC: {ex.Message}");
            }
            return null;
        }

        private void TryEnterSubmenu(RadialMenuItem item)
        {
            if (item.IsNavigation) return;

            // GRUP TOOLBOX / grup custom: buka cincin luar berisi file anggota grup.
            if (item.IsGroupSubmenu)
            {
                var files = item.GroupMembers;
                if (files == null || files.Count == 0)
                {
                    ClearSubmenu();
                    return;
                }
                _submenuOwner = item;
                BuildOuterToolboxSubmenu(item.Angle, files, item.GroupSubmenuLabels);
                return;
            }

            if (!item.HasSubmenu) return;
            if (IsNativeToolboxScript(item.ScriptPath))
            {
                if (ReferenceEquals(_submenuOwner, item) && HasOuterRing) return;
                BuildToolboxModuleSubmenu(item);
                return;
            }

            // Sudah terbuka untuk item ini -> tidak perlu query ulang.
            if (SubmenuItems.Count > 0 && item.ScriptPath == _submenuScriptPath) return;

            var tabs = QueryDocTabs();
            // Hanya tampilkan cincin luar kalau ada > 1 tab DOC (kasus user).
            if (tabs == null || tabs.Count <= 1)
            {
                ClearSubmenu();
                return;
            }

            _submenuTabs = tabs;
            _submenuScriptPath = item.ScriptPath;
            _submenuOwner = item;
            _outerIsToolboxGroup = false;
            BuildOuterSubmenu(item.Angle);
        }

        internal static bool IsNativeToolboxScript(string path) =>
            string.Equals(Path.GetFileName(path), "psdbucin_v3.pyw", StringComparison.OrdinalIgnoreCase);

        private void BuildToolboxModuleSubmenu(RadialMenuItem launcher)
        {
            ClearSubmenu();
            _submenuOwner = launcher;
            var modules = RadialLayout.Order(ToolboxViewModel.CreateModuleCatalog().Where(module => module.IsEnabled),
                module => module.TargetTab.ToString(), OuterOrder(Path.GetFileName(launcher.ScriptPath)));
            for (var i = 0; i < modules.Length; i++)
            {
                var module = modules[i];
                var item = new RadialMenuItem
                {
                    FullName = module.Name,
                    ShortName = RadialMenuItem.GenerateShortName(module.Name),
                    ToolboxTarget = module.TargetTab,
                    Icon = ResolveIcon(RadialLayout.NativeModuleIcon(module.Icon)),
                    Angle = RadialLayout.OuterAngle(launcher.Angle, i, modules.Length)
                };
                PlaceOuterItem(item, RadialLayout.OuterRadius);
                SubmenuItems.Add(item);
            }
        }

        /// <summary>
        /// Bangun cincin luar untuk grup TOOLBOX / grup custom:
        /// file anggota grup. Jalur eksekusi berbeda dari submenu tab DOC:
        /// klik segmen langsung ExecuteScript(path file) tanpa PrepareDocSend.
        /// </summary>
        private void BuildOuterToolboxSubmenu(double parentAngle, List<string>? files, List<string>? labels)
        {
            SubmenuItems.Clear();
            files ??= _toolboxGroupFiles;
            labels ??= _toolboxGroupLabels;
            if (files == null || files.Count == 0) return;

            int n = files.Count;
            _outerIsToolboxGroup = true;
            _submenuScriptPath = "";

            for (int i = 0; i < n; i++)
            {
                var path = files[i];
                var fn = Path.GetFileName(path);
                var display = labels != null && labels.Count == n ? labels[i] : MemberDisplay(path);
                string shortName = RadialMenuItem.GenerateShortName(display);
                Avalonia.Media.StreamGeometry? icon = null;

                // Kode + ikon anggota grup ikut metadata scripts.json (nama sudah
                // diresolusi lewat MemberDisplay) supaya sama dengan panel grup.
                if (_scriptAliases.TryGetValue(fn, out var cfg))
                {
                    if (!string.IsNullOrWhiteSpace(cfg.Code))
                        shortName = cfg.Code;
                    if (!string.IsNullOrWhiteSpace(cfg.IconKey))
                        icon = ResolveIcon(cfg.IconKey);
                }

                var item = new RadialMenuItem
                {
                    FullName = display,
                    ShortName = shortName,
                    ScriptPath = path,
                    Icon = icon,
                    TabId = "",
                    Angle = RadialLayout.OuterAngle(parentAngle, i, n)
                };
                PlaceOuterItem(item, RadialLayout.OuterRadius);
                SubmenuItems.Add(item);
            }
        }

        private string[]? OuterOrder(string key) => _scriptAliases.GetValueOrDefault(RadialLayout.OrderKey(key))?.SubmenuOrder;

        private List<string> OrderedGroupFiles(string key, List<string> files) =>
            RadialLayout.Order(files, p => Path.GetFileName(p), OuterOrder(key)).ToList();

        /// <summary>
        /// Nama tampil anggota grup: nama dari scripts.json kalau sudah diatur,
        /// kalau belum pakai nama file (prefix "_" dibuang).
        /// </summary>
        private string MemberDisplay(string path)
        {
            var fn = Path.GetFileName(path);
            return RadialLayout.MemberName(fn, _scriptAliases.GetValueOrDefault(fn));
        }

        /// <summary>
        /// Mintai BatchViewModel menulis doc_info.json milik tab terpilih
        /// sebelum script SEND-TEXT / SEND-LOGO dibaca Photoshop.
        /// </summary>
        private bool PrepareDocSend(string tabId)
        {
            try
            {
                var msg = new Messages.PrepareDocSendRequestMessage(tabId);
                _messenger.Send(msg);
                if (!msg.HasReceivedResponse)
                {
                    // BatchViewModel belum ada → jalan dengan doc_info.json apa adanya.
                    return false;
                }
                return msg.Response;
            }
            catch (Exception ex)
            {
                _logService?.AddLog($"[WARNING] Gagal menyiapkan data tab DOC: {ex.Message}");
                return false;
            }
        }

        public void ExecuteHighlighted()
        {
            if (_currentHighlightedItem != null && !_currentHighlightedItem.IsNavigation)
            {
                if (_currentHighlightedItem.IsGroupSubmenu)
                {
                    // Trigger release on a group owner is not a script pick. It can
                    // still open the fan for a subsequent click.
                    if (!ReferenceEquals(_currentHighlightedItem, _submenuOwner))
                        UpdateSubmenuDwell(_currentHighlightedItem);
                    return;
                }
                ExecuteItem(_currentHighlightedItem);
            }
            else
            {
                // Missed selection -> Close
                RequestClose?.Invoke();
            }
        }

        /// <summary>
        /// Jalankan satu item menu — dipakai juga hook lepas-tombol dan klik
        /// langsung tombol XAML. Item cincin luar (TabId terisi) menyiapkan
        /// doc_info.json milik tab tsb lebih dulu. Item induk grup TOOLBOX
        /// (IsGroupSubmenu) tidak bisa dieksekusi: hanya dipakai membuka
        /// cincin luar berisi _tb_*.jsx.
        /// </summary>
        [RelayCommand]
        private void ExecuteItem(RadialMenuItem? item)
        {
            if (item == null || item.IsNavigation) return;
            if (item.IsGroupSubmenu) return; // induk grup tidak eksekusi apa-apa; pilih cincin luar dulu
            ChoiceAccepted?.Invoke(item);
            if (item.ToolboxTarget is { } module)
            {
                OpenNativeToolbox(module);
                return;
            }
            if (_outerIsToolboxGroup)
            {
                // Cincin luar grup TOOLBOX: langsung jalankan script tanpa menyiapkan DOC.
                ClearSubmenu();
                _ = ExecuteScript(item.ScriptPath);
                return;
            }
            if (!string.IsNullOrEmpty(item.TabId) && !PrepareDocSend(item.TabId))
            {
                _logService?.AddLog("[WARNING] Data tab DOC tidak siap; script jalan dengan doc_info.json saat ini.");
            }
            _ = ExecuteScript(item.ScriptPath);
        }

    // ============================================================
    // Script Loading & Metadata (unchanged from original)
    // ============================================================

    private Dictionary<string, ScriptConfig> _scriptAliases = new();

    private void AddItem(ObservableCollection<RadialMenuItem> collection, string path, bool isMaster)
    {
        var fileName = Path.GetFileName(path);
        if (fileName.StartsWith("_")) return;

        if (_scriptAliases.TryGetValue(fileName, out var cfg) && !cfg.Enabled)
            return;

        string displayName;
        string shortName;
        int order = 9999;

        Avalonia.Media.StreamGeometry? icon = null;

        if (_scriptAliases.ContainsKey(fileName))
        {
            var config = _scriptAliases[fileName];
            displayName = config.Name;
            order = config.Order;
            
            if (!string.IsNullOrEmpty(config.IconKey))
            {
                 if (Application.Current!.TryGetResource(config.IconKey, null, out var res) && res is Avalonia.Media.StreamGeometry geom)
                 {
                     icon = geom;
                 }
            }
            
            if (!string.IsNullOrEmpty(config.Code))
            {
                shortName = config.Code;
            }
            else
            {
                shortName = RadialMenuItem.GenerateShortName(displayName);
            }
        }
        else
        {
            displayName = Path.GetFileNameWithoutExtension(fileName);
            shortName = RadialMenuItem.GenerateShortName(displayName);
        }

        collection.Add(new RadialMenuItem
                {
                    FullName = displayName,
                    ShortName = shortName,
                    ScriptPath = path,
                    IsMaster = isMaster,
                    Order = order,
                    Icon = icon,
                    HasSubmenu = IsNativeToolboxScript(path) || IsDocActionScript(fileName, displayName)
                });
    }

    private void LoadMetadata()
    {
        try
        {
            var metaPath = Path.Combine(BMachine.Core.Platform.PlatformServiceFactory.Get().GetAppDataDirectory(), "scripts.json");
            
            var folder = Path.GetDirectoryName(metaPath);
            if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder))
            {
                Directory.CreateDirectory(folder);
            }
            
            if (!File.Exists(metaPath))
            {
                var defaultPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts", "scripts.json");
                if (File.Exists(defaultPath))
                {
                    File.Copy(defaultPath, metaPath);
                }
            }

            if (File.Exists(metaPath))
            {
                var json = File.ReadAllText(metaPath);
                try 
                {
                    _scriptAliases = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, ScriptConfig>>(json) ?? new();
                }
                catch
                {
                    _scriptAliases = new(); 
                }
            }
        }
        catch { _scriptAliases = new(); }
    }

    [RelayCommand]
    public async Task ExecuteScript(string path)
    {
        try
        {
            if (IsNativeToolboxScript(path))
            {
                OpenNativeToolbox(null);
                return;
            }
            var fileName = Path.GetFileName(path);
            _logService?.AddLog($"[INFO] Menjalankan Action Script: {fileName}");

            var context = new { 
                SourceFolders = new System.Collections.Generic.List<object>(),
                OutputBasePath = "",
                UseInput = false,
                UseOutput = false
            };
            
            var json = System.Text.Json.JsonSerializer.Serialize(context, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            var tempPath = await Services.BmachineContextService.WriteContextAsync(
                json, msg => _logService?.AddLog($"[INFO] Context written to: {msg}"));
            
            _logService?.AddLog($"[INFO] Context written to: {tempPath}");
            
            var ext = Path.GetExtension(path).ToLower();
            
            if (ext == ".jsx")
            {
                 _logService?.AddLog($"[INFO] Launching JSX: {fileName}");
                 
                 var photoshopPath = await _database.GetAsync<string>("Configs.Master.PhotoshopPath");
                 if (string.IsNullOrEmpty(photoshopPath) || !_platformService.IsExecutableValid(photoshopPath))
                 {
                      _logService?.AddLog($"[ERROR] Photoshop path is invalid or not set. Please set it in Settings.\nPath checked: {photoshopPath}");
                      RequestClose?.Invoke();
                      return;
                 }
                 
                 _platformService.RunJsxInPhotoshop(path, photoshopPath);
                 _logService?.AddLog("[SUCCESS] JSX sent to Photoshop.");
            }
            else if (ext == ".pyw")
            {
                 _logService?.AddLog($"[INFO] Launching Python Script: {fileName}");
                 _platformService.RunPythonScript(path, true);
                 _logService?.AddLog("[SUCCESS] Python script launched.");
            }
            else
            {
                 _logService?.AddLog($"[INFO] Launching Script: {fileName}");
                 _platformService.RunPythonScript(path, false);
                 _logService?.AddLog("[SUCCESS] Script launched.");
            }
             
             RequestClose?.Invoke();
        }
        catch (Exception ex)
        {
            _logService?.AddLog($"[ERROR] Action Launch Failed: {ex.Message}");
        }
    }

    private void OpenNativeToolbox(ToolboxTab? target)
    {
        ClearSubmenu();
        _logService?.AddLog("[INFO] Launching Native Toolbox Window");
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            var desktop = Application.Current?.ApplicationLifetime as
                Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime;
            Views.ToolboxWindow window;
            if (target is { } module)
            {
                // Modul dari radial: buka jendela mandiri khusus modul itu (satu window per modul),
                // tanpa launcher dan tanpa nav tab Toolbox.
                window = desktop?.Windows.OfType<Views.ToolboxWindow>()
                    .FirstOrDefault(w => w.IsStandalone && w.StandaloneModule == module)
                    ?? new Views.ToolboxWindow(module);
                if (window.DataContext is ToolboxViewModel standaloneVm && module == standaloneVm.StandaloneModule)
                    window.RestoreFromMini();
            }
            else
            {
                // Script launcher / toolbox group tanpa modul target tetap membuka launcher Toolbox biasa.
                window = desktop?.Windows.OfType<Views.ToolboxWindow>()
                    .FirstOrDefault(w => !w.IsStandalone)
                    ?? new Views.ToolboxWindow();
            }
            if (window.WindowState == Avalonia.Controls.WindowState.Minimized)
                window.WindowState = Avalonia.Controls.WindowState.Normal;
            var wasTopmost = window.Topmost;
            window.Topmost = true;
            if (!window.IsVisible) window.Show();
            window.Activate();
            Avalonia.Threading.Dispatcher.UIThread.Post(() => window.Topmost = wasTopmost,
                Avalonia.Threading.DispatcherPriority.Background);
        });
        RequestClose?.Invoke();
    }

    internal event Action<RadialMenuItem>? ChoiceAccepted;
    internal RadialMenuItem? SubmenuOwner => _submenuOwner;
    public event Action? RequestClose;
}
