using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using BMachine.App.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

/// <summary>
/// Regresi layout dialog logout (MainWindow.axaml, overlay "SYSTEM CONFIRMATION").
/// Keluhan nyata: pada window kecil, tombol "Exit" menimpa judul
/// "Exit BMachine?" dan teks peringatan; Cancel/Restart terdorong keluar.
/// Semua asersi diukur dari geometry hasil layout (bukan atribut XAML), jadi
/// gagal jika judul/warning/tombol saling tumpang tindih atau tidak terjangkau.
/// Tidak ada logout/restart yang benar-benar dijalankan: VM dibuat tanpa
/// konstruktor (tanpa service/db) dan hanya properti IsExitConfirmOpen di-set.
/// </summary>
public class LogoutDialogLayoutTests
{
    private static MainWindow CreateOpenDialogWindow(double width, double height)
    {
        // Tanpa DataContext: overlay dialog terlihat karena nilai XAML default
        // IsVisible=true (binding tidak pernah menimpanya tanpa VM). Dengan ini
        // OnOpened/OnClosing code-behind tidak menyentuh service/db sama sekali,
        // dan tidak ada command logout/restart yang dipanggil di test ini.
        var window = new MainWindow { Width = width, Height = height };
        window.Show();
        window.UpdateLayout();
        return window;
    }

    private static Visual FindOverlay(MainWindow window) =>
        window.FindControl<Border>("LogoutDialogSurface")
        ?? throw new InvalidOperationException("Exit dialog surface was not found.");

    private static TextBlock FindText(MainWindow window, string name) =>
        window.FindControl<TextBlock>(name)
        ?? throw new InvalidOperationException($"Exit dialog text control '{name}' was not found.");

    private static Button FindButton(MainWindow window, string name) =>
        window.FindControl<Button>(name)
        ?? throw new InvalidOperationException($"Exit dialog button '{name}' was not found.");

    private static Rect BoundsInWindow(Visual window, Visual control)
    {
        var m = control.TransformToVisual(window)!.Value;
        return new Rect(m.Transform(new Point(0, 0)), control.Bounds.Size);
    }

    private static void AssertNoOverlap(Rect a, Rect b, string labelA, string labelB)
    {
        var overlap = a.Intersects(b);
        Assert.True(!overlap,
            $"{labelA} ({a}) tumpang tindih dengan {labelB} ({b}) pada window kecil.");
    }

    private static void AssertDialogLayout(MainWindow window, string sizeLabel)
    {
        var overlay = FindOverlay(window);
        var title = FindText(window, "LogoutDialogTitle");
        var warning = FindText(window, "LogoutDialogDescription");
        var exit = FindButton(window, "LogoutDialogExitButton");
        var cancel = FindButton(window, "LogoutDialogCancelButton");
        var restart = FindButton(window, "LogoutDialogRestartButton");

        var titleBounds = BoundsInWindow(window, title);
        var warningBounds = BoundsInWindow(window, warning);
        var exitBounds = BoundsInWindow(window, exit);
        var cancelBounds = BoundsInWindow(window, cancel);
        var restartBounds = BoundsInWindow(window, restart);

        // 1. Teks tidak ditimpa tombol mana pun.
        foreach (var (bounds, name) in new[] { (titleBounds, "judul"), (warningBounds, "warning") })
        {
            AssertNoOverlap(bounds, exitBounds, name, "Exit");
            AssertNoOverlap(bounds, cancelBounds, name, "Cancel");
            AssertNoOverlap(bounds, restartBounds, name, "Restart");
        }

        // 2. Tidak ada teks yang tertimpa teks lain.
        AssertNoOverlap(titleBounds, warningBounds, "judul", "warning");

        // 3. Semua elemen terjangkau: muat penuh di dalam kartu, dan kartu di
        //    dalam area client. Pada window pendek kartu di-scroll — setiap elemen
        //    yang di luar layar wajib bisa dibawa masuk viewport (BringIntoView).
        var card = window.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("card"));
        var cardBounds = BoundsInWindow(window, card);
        var scroll = overlay.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        var client = new Rect(0, 0, window.Bounds.Width, window.Bounds.Height);
        Assert.True(client.Contains(cardBounds), $"kartu dialog ({cardBounds}) keluar dari area client {sizeLabel}.");

        foreach (var (control, name) in new (Visual Control, string Name)[]
                 {
                     (title, "judul"), (warning, "warning"),
                     (exit, "Exit"), (cancel, "Cancel"), (restart, "Restart")
                 })
        {
            var bounds = BoundsInWindow(window, control);
            Assert.True(client.Contains(bounds),
                $"{name} ({bounds}) tidak terjangkau pada {sizeLabel} ({client}).");
        }

        // 4. Urutan vertikal tetap: judul -> warning -> Exit -> Cancel -> Restart.
        Assert.True(titleBounds.Y < exitBounds.Y, $"judul di atas Exit gagal ({sizeLabel}).");
        Assert.True(warningBounds.Y < exitBounds.Y, $"warning di atas Exit gagal ({sizeLabel}).");
        Assert.True(exitBounds.Y < cancelBounds.Y, $"Exit di atas Cancel gagal ({sizeLabel}).");
        Assert.InRange(exitBounds.Y - restartBounds.Y, -0.5, 0.5);
        Assert.InRange(exitBounds.Width - restartBounds.Width, -0.5, 0.5);
        Assert.True(exitBounds.Right < restartBounds.Left);
        Assert.True(restartBounds.Bottom < cancelBounds.Top);
        AssertNoOverlap(exitBounds, restartBounds, "Exit", "Restart");
        AssertNoOverlap(cancelBounds, restartBounds, "Cancel", "Restart");
    }

    [AvaloniaFact]
    public void WindowKecil_JudulWarningDanTombolTidakTumpangTindih()
    {
        var window = CreateOpenDialogWindow(520, 340);
        try { AssertDialogLayout(window, "520x340"); }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void WindowKecilSempit_DialogTetapDalamAreaClient()
    {
        var window = CreateOpenDialogWindow(360, 260);
        try { AssertDialogLayout(window, "360x260"); }
        finally { window.Close(); }
    }

    /// <summary>Desktop behavior tetap: pada ukuran normal semua elemen dalam posisi
    /// sama seperti sebelumnya — tidak ada scrollbar ekstra, dialog muat utuh.</summary>
    [AvaloniaFact]
    public void WindowNormal_LayoutTidakBerubahDanTidakAdaScroll()
    {
        var window = CreateOpenDialogWindow(1280, 800);
        try
        {
            AssertDialogLayout(window, "1280x800");
            var overlay = FindOverlay(window);
            var scroll = overlay.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
            if (scroll != null)
            {
                Assert.True(scroll.Extent.Height <= scroll.Viewport.Height + 0.5,
                    $"Dialog normal tidak boleh scroll: extent {scroll.Extent.Height} > viewport {scroll.Viewport.Height}.");
                Assert.Equal(0, scroll.Offset.Y);
            }
        }
        finally { window.Close(); }
    }
}
