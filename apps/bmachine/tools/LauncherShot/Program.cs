using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Markup.Xaml;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;

namespace LauncherShot;

/// <summary>
/// Screenshot headless (Skia, piksel nyata) launcher ToolboxWindow — alat verifikasi
/// layout launcher (DESIGN_SYSTEM §29b) tanpa VM. Harness xunit default tidak memakai
/// Skia, jadi render PNG dilakukan alat ini, bukan di test.
///
/// Pakai:
///   LauncherShot --out-dir C:\path\dir [--theme dark|light]
/// Menghasilkan: launcher_4modul.png, launcher_5modul.png, launcher_narrow.png
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        string? outDir = null;
        string theme = "dark";
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--out-dir": outDir = args.Length > ++i ? args[i] : null; break;
                case "--theme": theme = args.Length > ++i ? args[i] : theme; break;
            }
        }
        if (outDir is null)
        {
            Console.Error.WriteLine("pakai: LauncherShot --out-dir <dir> [--theme dark|light]");
            return 2;
        }

        // Isolasi appdata: VM Toolbox jangan membaca DB/skrip user sungguhan.
        var appDataRoot = Path.Combine(Path.GetTempPath(), "bm-launchershot-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(appDataRoot, "BMachine"));
        Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", appDataRoot);

        try
        {
            foreach (var asmName in new[]
                     {
                         "BMachine.UI", "Semi.Avalonia", "Avalonia.Controls.ColorPicker",
                         "Avalonia.Controls.DataGrid", "Avalonia.Fonts.Inter",
                     })
            {
                try { System.Reflection.Assembly.Load(new System.Reflection.AssemblyName(asmName)); }
                catch { /* tidak fatal */ }
            }

            var appPath = FindAppAxaml() ?? throw new InvalidOperationException("App.axaml tidak ditemukan");
            var appText = File.ReadAllText(appPath);
            appText = Regex.Replace(appText, @"\s+x:Class=""[^""]+""", "");

            var builder = AppBuilder.Configure(() =>
                {
                    var app = AvaloniaRuntimeXamlLoader.Parse<Application>(appText);
                    app.RequestedThemeVariant = theme == "light" ? ThemeVariant.Light : ThemeVariant.Dark;
                    return app;
                })
                .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
                .UseSkia()
                .WithInterFont();
            builder.SetupWithoutStarting();

            var results = new List<string>();

            // 1) Launcher bawaan 4 modul.
            var window = new ToolboxWindow();
            window.Show();
            results.Add(Save(window, Path.Combine(outDir, "launcher_4modul.png")));

            // 2) Modul ke-5: baris baru otomatis, kartu terakhir span penuh.
            var vm = (ToolboxViewModel)window.DataContext!;
            vm.Modules.Add(new ToolboxModule
            {
                Name = "MODUL UJI", Description = "modul tambahan uji packing",
                TargetTab = ToolboxTab.PsdBucin, Icon = "layers", Tint = "blue"
            });
            Pump(window);
            results.Add(Save(window, Path.Combine(outDir, "launcher_5modul.png")));
            window.Close();

            // 3) Viewport sempit: satu kolom.
            window = new ToolboxWindow { Width = 700, Height = 600 };
            window.Show();
            Pump(window);
            results.Add(Save(window, Path.Combine(outDir, "launcher_narrow.png")));
            window.Close();

            foreach (var line in results) Console.WriteLine(line);
            Console.WriteLine("DONE");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("GAGAL: " + ex.GetType().Name + ": " + ex.Message);
            if (ex.InnerException != null) Console.Error.WriteLine("  inner: " + ex.InnerException.Message);
            return 1;
        }
        finally
        {
            try { Directory.Delete(appDataRoot, recursive: true); } catch { }
        }
    }

    private static void Pump(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    }

    private static string Save(Window window, string path)
    {
        Pump(window);
        var pw = Math.Max(1, (int)window.Bounds.Width);
        var ph = Math.Max(1, (int)window.Bounds.Height);
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        using var bitmap = new RenderTargetBitmap(new PixelSize(pw, ph), new Vector(96, 96));
        bitmap.Render(window);
        bitmap.Save(path);
        var size = new FileInfo(path).Length;
        return $"OK {pw}x{ph} {size}B -> {Path.GetFullPath(path)}";
    }

    private static string? FindAppAxaml()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "apps", "bmachine", "src", "BMachine.App", "App.axaml");
            if (File.Exists(candidate)) return candidate;
            candidate = Path.Combine(dir.FullName, "src", "BMachine.App", "App.axaml");
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        return null;
    }
}
