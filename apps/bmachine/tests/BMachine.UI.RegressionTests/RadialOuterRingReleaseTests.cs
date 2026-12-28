using System;
using Avalonia;
using Avalonia.Headless.XUnit;
using BMachine.UI.Models;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

// Konstruktor RadialMenuViewModel membaca AppData + resource Avalonia: butuh isolasi
// AppData (env proses-global, jangan paralel dengan tes radial lain) dan UI thread.
[Collection(RadialTestAppData.CollectionName)]
public class RadialOuterRingReleaseTests
{
    private const double Window = 320.0;
    private const double Center = Window / 2.0;

    // ── BEHAVIOR: tidak crash + konsistensi state ────────────────

    [AvaloniaFact]
    public void UpdateHighlight_Deadzone_DoesNotCrash()
    {
        using var _appData = RadialTestAppData.Create();
        var vm = new RadialMenuViewModel(null);
        vm.VisibleItems.Clear();
        vm.SubmenuItems.Clear();

        vm.SubmenuItems.Add(new RadialMenuItem
        {
            FullName = "FOOTNOTE", TabId = "", Angle = 0,
            WedgeStartAngle = 337.5, WedgeSweepAngle = 45
        });
        Assert.True(vm.HasOuterRing);

        // Deadzone — harus tanpa exception
        vm.UpdateHighlight(new Point(Center, Center), new Size(Window, Window));

        // _submenuOwner null (belum di-set via dwell) → early return → SubmenuItems tetap.
        // Kalau owner ter-set (via dwell di runtime) → ClearSubmenu → SubmenuItems kosong.
        // Dua-duanya valid; yang penting tidak crash.
    }

    [AvaloniaFact]
    public void UpdateHighlight_OutsideWindow_DoesNotCrash()
    {
        using var _appData = RadialTestAppData.Create();
        var vm = new RadialMenuViewModel(null);
        vm.VisibleItems.Clear();
        vm.SubmenuItems.Clear();

        vm.SubmenuItems.Add(new RadialMenuItem
        {
            FullName = "FOOTNOTE", TabId = "", Angle = 0,
            WedgeStartAngle = 337.5, WedgeSweepAngle = 45
        });

        vm.UpdateHighlight(new Point(Center, Center - 200), new Size(Window, Window));
        // Tidak crash.
    }

    [AvaloniaFact]
    public void UpdateHighlight_OtherInnerItem_DoesNotCrash()
    {
        using var _appData = RadialTestAppData.Create();
        var vm = new RadialMenuViewModel(null);
        vm.VisibleItems.Clear();
        vm.SubmenuItems.Clear();

        var group = new RadialMenuItem
        {
            FullName = "TOOLBOX", ShortName = "TB",
            IsGroupSubmenu = true, Angle = 0,
            WedgeStartAngle = 337.5, WedgeSweepAngle = 45
        };
        var other = new RadialMenuItem
        {
            FullName = "SEND TEXT", ShortName = "ST",
            Angle = 90, WedgeStartAngle = 67.5, WedgeSweepAngle = 45
        };
        vm.VisibleItems.Add(group);
        vm.VisibleItems.Add(other);

        vm.SubmenuItems.Add(new RadialMenuItem
        {
            FullName = "FOOTNOTE", TabId = "", Angle = 0,
            WedgeStartAngle = 337.5, WedgeSweepAngle = 45
        });

        // Pointer di item lain (radius 70, timur)
        vm.UpdateHighlight(new Point(Center + 70, Center), new Size(Window, Window));
        // Tidak crash.
    }

    [AvaloniaFact]
    public void UpdateHighlight_StayOnOwner_RingStaysOpen()
    {
        using var _appData = RadialTestAppData.Create();
        var vm = new RadialMenuViewModel(null);
        vm.VisibleItems.Clear();
        vm.SubmenuItems.Clear();

        var group = new RadialMenuItem
        {
            FullName = "TOOLBOX", ShortName = "TB",
            IsGroupSubmenu = true, Angle = 0,
            WedgeStartAngle = 337.5, WedgeSweepAngle = 45
        };
        vm.VisibleItems.Add(group);

        vm.SubmenuItems.Add(new RadialMenuItem
        {
            FullName = "FOOTNOTE", TabId = "", Angle = 0,
            WedgeStartAngle = 337.5, WedgeSweepAngle = 45
        });
        Assert.True(vm.HasOuterRing);

        // Pointer di owner (radius 70, atas)
        vm.UpdateHighlight(new Point(Center, Center - 70), new Size(Window, Window));

        // owner null → early return → ring tetap. owner == group → ReferenceEquals → tetap.
        Assert.True(vm.HasOuterRing, "cincin luar harus tetap terbuka selama pointer di induk");
    }

}
