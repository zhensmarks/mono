using System;
using System.Linq;
using Avalonia;
using Avalonia.Headless.XUnit;
using BMachine.UI.Models;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

/// <summary>
/// Hover radial cuma boleh menyala SATU elemen: kalau pointer ada di cincin luar (submenu
/// grup / tab DOC), wedge cincin dalam milik tombol induk TIDAK ikut menyala.
/// Keluhan user: "2-2 nya nyala, harusnya yang di dalam tidak ikut menyala".
/// </summary>
// Konstruktor RadialMenuViewModel membaca AppData + resource Avalonia: butuh isolasi
// AppData (env proses-global, jangan paralel dengan tes radial lain) dan UI thread.
[Collection(RadialTestAppData.CollectionName)]
public class RadialSingleHighlightTests
{
    private const double Window = 320.0;
    private const double Center = Window / 2.0;

    private static RadialMenuItem Item(string name, string shortName, string tabId = "")
        => new()
        {
            FullName = name,
            ShortName = shortName,
            TabId = tabId,
            Angle = 0,
            WedgeStartAngle = 337.5,
            WedgeSweepAngle = 45
        };

    [AvaloniaFact]
    public void OuterRingHoverDoesNotLightInnerWedge()
    {
        using var _appData = RadialTestAppData.Create();
        var vm = new RadialMenuViewModel(null);
        vm.VisibleItems.Clear();
        vm.SubmenuItems.Clear();

        var parent = Item("TOOLBOX", "TB");
        var member = Item("FOOTNOTE", "TF", tabId: "");
        vm.VisibleItems.Add(parent);
        vm.SubmenuItems.Add(member);

        // Pointer tepat di cincin luar (jarak 128 px dari pusat, arah atas).
        vm.UpdateHighlight(new Point(Center, Center - 128), new Size(Window, Window));

        Assert.True(member.IsHighlighted, "item cincin luar yang di-hover harus menyala");
        Assert.False(parent.IsHighlighted, "tombol induk tidak boleh ikut menyala");
        Assert.False(vm.IsWedgeVisible, "wedge cincin dalam tidak boleh tampil saat fokus di submenu");

        // Pindah ke tombol induk (cincin dalam) -> wedge dalam yang menyala, anggota padam.
        vm.SubmenuItems.Clear();
        vm.UpdateHighlight(new Point(Center, Center - 70), new Size(Window, Window));

        Assert.True(parent.IsHighlighted);
        Assert.True(vm.IsWedgeVisible);
    }

    [AvaloniaFact]
    public void InnerWedgeFollowsMainRingNotTabId()
    {
        using var _appData = RadialTestAppData.Create();
        var vm = new RadialMenuViewModel(null);
        vm.VisibleItems.Clear();
        vm.SubmenuItems.Clear();

        // Item roda utama yang punya TabId (dulu dipakai sebagai penanda "cincin luar")
        // tetap harus menampilkan wedge dalam saat di-hover.
        var mainItem = Item("SEND TEXT", "ST", tabId: "tab-1");
        vm.VisibleItems.Add(mainItem);

        vm.UpdateHighlight(new Point(Center, Center - 70), new Size(Window, Window));

        Assert.True(mainItem.IsHighlighted);
        Assert.True(vm.IsWedgeVisible);
    }

    [Fact]
    public void SourceKeepsWedgeBoundToMainRing()
    {
        var src = ReadRepoFile("apps/bmachine/src/BMachine.UI/ViewModels/RadialMenuViewModel.cs");

        Assert.Contains("IsWedgeVisible = VisibleItems.Contains(_currentHighlightedItem);", src);
        Assert.DoesNotContain("IsWedgeVisible = string.IsNullOrEmpty(_currentHighlightedItem.TabId);", src);
    }

    [Fact]
    public void OuterRingItemCreationLeavesTabIdEmptyForGroups()
    {
        var src = ReadRepoFile("apps/bmachine/src/BMachine.UI/ViewModels/RadialMenuViewModel.cs");
        var radial = ReadRepoFile("apps/bmachine/src/BMachine.UI/Views/RadialMenuWindow.axaml");

        // Anggota grup dibuat dengan TabId kosong (bukan tab DOC), jadi penanda cincin luar
        // TIDAK boleh memakai TabId.
        Assert.Contains("TabId = \"\",", src);
        // Cincin luar tetap punya highlight sendiri.
        // The redesigned outer ring uses a 320px template surface rather than literal radii.
        var doc = System.Xml.Linq.XDocument.Parse(radial);
        var hover = doc.Descendants().Single(e => e.Name.LocalName == "PieWedge"
            && (string?)e.Attribute("IsVisible") == "{Binding IsHighlighted}");
        Assert.Equal("320", (string?)hover.Attribute("Width"));
        Assert.Equal("320", (string?)hover.Attribute("Height"));
        Assert.Equal("True", (string?)hover.Attribute("ShowHoverIndicators"));
        Assert.Equal("{Binding WedgeStartAngle}", (string?)hover.Attribute("StartAngle"));
        Assert.Equal("{Binding WedgeSweepAngle}", (string?)hover.Attribute("SweepAngle"));
    }

    [AvaloniaFact]
    public void Constructor_LoadsSyntheticAliasWithIconKey_OnUiThread()
    {
        // Buktikan jalur app + thread benar-benar jalan: alias sintetis punya IconKey,
        // jadi AddItem mengeksekusi Application.Current!.TryGetResource di UI thread.
        using var _appData = RadialTestAppData.Create();
        var vm = new RadialMenuViewModel(null);

        var risoA = vm.ActionItems.SingleOrDefault(i => i.FullName == "RISO A");
        Assert.NotNull(risoA);
        Assert.Equal("RA", risoA!.ShortName);
        Assert.NotNull(risoA.Icon); // IconKey "IconGrid" harus resolve dari resource headless app
        Assert.NotNull(vm.ActionItems.SingleOrDefault(i => i.FullName == "RISO B"));
    }

    private static string ReadRepoFile(string relativePath)
    {
        var current = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (System.IO.File.Exists(System.IO.Path.Combine(current.FullName, "WORKSPACES.md")))
                return System.IO.File.ReadAllText(System.IO.Path.Combine(current.FullName, relativePath));
            current = current.Parent;
        }

        throw new System.IO.FileNotFoundException($"{relativePath} tidak ditemukan dari {AppContext.BaseDirectory}");
    }
}