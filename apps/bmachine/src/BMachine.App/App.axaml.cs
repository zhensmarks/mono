using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using BMachine.UI.Views;
using BMachine.UI.ViewModels;
using BMachine.UI.Services;
using BMachine.Core.Database;
using BMachine.UI.Messages;
using CommunityToolkit.Mvvm.Messaging;
using System; 
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Input;
using Avalonia.Interactivity;
using System.Threading;
namespace BMachine.App;

public partial class App : Application, 
    IRecipient<ShutdownMessage>,
    IRecipient<SetRecordingModeMessage>,
    IRecipient<UpdateTriggerConfigMessage>
{
    private QaStartupOptions _qaOptions = QaStartupOptions.Production;
    private Mutex? _instanceMutex;
    private Avalonia.Controls.Window? _mainWindow;
    private GlobalInputHookService? _inputHook;
    private RadialMenuWindow? _radialMenuWindow;

    private DatabaseService? _db;
    private ProcessLogService? _logService;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        Console.WriteLine("[App] Framework Initialization Started");

        // Single-instance per data folder. Tanpa ini, meluncurkan BMachine kedua
        // (mis. saat dev) sama-sama membuka BMachine.db dan instance baru
        // nyangkut selamanya di splash "Menghubungkan Database SQLite...".
        // Run terisolasi (BMACHINE_APPDATA_ROOT) memakai mutex terpisah.
        var dataRoot = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT");
        _qaOptions = QaStartupOptions.Parse(
            (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Args, dataRoot);
        if (string.IsNullOrWhiteSpace(dataRoot))
            dataRoot = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var instanceTag = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(
            System.Text.Encoding.UTF8.GetBytes(dataRoot.ToLowerInvariant())))[..12];
        _instanceMutex = new Mutex(initiallyOwned: true, $"BMachine.SingleInstance.{instanceTag}", out var isFirstInstance);
        if (!isFirstInstance)
        {
            Log("Instance lain sudah berjalan untuk data folder ini - keluar.");
            Console.WriteLine("[App] Instance sudah berjalan - keluar.");
            // Jangan Shutdown() langsung: dispatcher belum jalan ->
            // "Cannot perform requested operation because the Dispatcher shut down".
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime dl)
                Avalonia.Threading.Dispatcher.UIThread.Post(() => dl.Shutdown());
            base.OnFrameworkInitializationCompleted();
            return;
        }

        // ATURAN: AutoCompleteBox (kolom pencarian board/list, filter, dsb) harus
        // terbuka dengan SATU KLIK di mana pun di dalam kotaknya — dulu hanya klik
        // pada chevron kecil yang membuka daftar, sehingga klik di tengah kotak
        // terasa "tidak bisa diklik". Berlaku global untuk semua AutoCompleteBox.
        // ATURAN: semua context menu seragam. Semi.Avalonia menempelkan menu bawaan
        // (Cut/Copy/Paste) dengan tema + teks BAHASA MANDARIN ("复制") di setiap
        // TextBox, jadi menu di kotak komentar tampil beda dari menu aplikasi.
        // Di sini menu bawaan itu diganti menu kita sendiri: bahasa mengikuti pilihan aplikasi,
        // tema aplikasi (ControlTheme ContextMenu/MenuItem di App.axaml).
        // Teks yang bisa diblok (SelectableTextBlock: deskripsi kartu, log) juga
        // dipasangi menu bawaan Semi (Mandarin). Diganti menu kita: Copy + Select All.
        Control.ContextRequestedEvent.AddClassHandler<SelectableTextBlock>((block, e) =>
        {
            try
            {
                if (e.Handled) return;
                var menu = new ContextMenu();
                var items = new List<object>();
                var copy = new MenuItem { Header = BMachine.UI.Services.LocalizationRuntime.Current?.GetString("common.context.copy", "Copy") ?? "Copy", InputGesture = new KeyGesture(Key.C, KeyModifiers.Control), IsEnabled = !string.IsNullOrEmpty(block.SelectedText) };
                copy.Click += (_, _) => block.Copy();
                var selAll = new MenuItem { Header = BMachine.UI.Services.LocalizationRuntime.Current?.GetString("common.context.selectAll", "Select all") ?? "Select all", InputGesture = new KeyGesture(Key.A, KeyModifiers.Control) };
                selAll.Click += (_, _) => block.SelectAll();
                items.Add(copy);
                items.Add(new Separator());
                items.Add(selAll);
                menu.ItemsSource = items;
                menu.Open(block);
                e.Handled = true;
            }
            catch { }
        }, RoutingStrategies.Tunnel);

        Control.ContextRequestedEvent.AddClassHandler<TextBox>((box, e) =>
        {
            try
            {
                if (e.Handled) return;
                var menu = new ContextMenu();
                var items = new List<object>();
                bool ro = box.IsReadOnly;
                var cut = new MenuItem { Header = BMachine.UI.Services.LocalizationRuntime.Current?.GetString("common.context.cut", "Cut") ?? "Cut", InputGesture = new KeyGesture(Key.X, KeyModifiers.Control), IsEnabled = !ro };
                cut.Click += (_, _) => box.Cut();
                var copy = new MenuItem { Header = BMachine.UI.Services.LocalizationRuntime.Current?.GetString("common.context.copy", "Copy") ?? "Copy", InputGesture = new KeyGesture(Key.C, KeyModifiers.Control) };
                copy.Click += (_, _) => box.Copy();
                var paste = new MenuItem { Header = BMachine.UI.Services.LocalizationRuntime.Current?.GetString("common.context.paste", "Paste") ?? "Paste", InputGesture = new KeyGesture(Key.V, KeyModifiers.Control), IsEnabled = !ro };
                paste.Click += (_, _) => box.Paste();
                var selAll = new MenuItem { Header = BMachine.UI.Services.LocalizationRuntime.Current?.GetString("common.context.selectAll", "Select all") ?? "Select all", InputGesture = new KeyGesture(Key.A, KeyModifiers.Control) };
                selAll.Click += (_, _) => box.SelectAll();
                items.Add(cut); items.Add(copy); items.Add(paste);
                items.Add(new Separator());
                items.Add(selAll);
                menu.ItemsSource = items;
                menu.Open(box);
                e.Handled = true;
            }
            catch { }
        }, RoutingStrategies.Tunnel);

        InputElement.PointerPressedEvent.AddClassHandler<AutoCompleteBox>((box, e) =>
        {
            try
            {
                if (!box.IsDropDownOpen && e.GetCurrentPoint(box).Properties.IsLeftButtonPressed)
                {
                    box.IsDropDownOpen = true;
                }
            }
            catch { }
        }, RoutingStrategies.Tunnel);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            try 
            {
                // 1. Show Splash Screen
                ApplySavedThemeBeforeSplash();
                ApplySavedDensityBeforeSplash();
                var splashVm = new SplashViewModel();
                var splashWindow = new SplashWindow
                {
                    DataContext = splashVm,
                    ShowActivated = _qaOptions.ShowActivated
                };
                _qaOptions.ConfigureWindow(splashWindow);
                desktop.MainWindow = splashWindow;
                splashWindow.Show();

                _ = InitializeAppAsync(desktop, splashWindow, splashVm);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[CRITICAL] Splash screen initialization failed ({ex.GetType().Name}).");
                if (_qaOptions.IsEnabled) throw;
                // Fallback: Try to show MainWindow directly if Splash fails
                try
                {
                    var mainWindow = new BMachine.App.Views.MainWindow { ShowActivated = _qaOptions.ShowActivated };
                    mainWindow.DataContext = new BMachine.App.ViewModels.MainWindowViewModel(DatabaseService.Shared, new ProcessLogService());
                    desktop.MainWindow = mainWindow;
                    mainWindow.Show();
                }
                catch(Exception e2)
                {
                     Console.WriteLine($"[CRITICAL] Main-window fallback failed ({e2.GetType().Name}).");
                }
            }
            
            base.OnFrameworkInitializationCompleted();
            return;
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void ApplySavedThemeBeforeSplash()
    {
        try
        {
            var themeStr = Task.Run(async () =>
            {
                var db = DatabaseService.Shared;
                return (Theme: await db.GetAsync<string>("Settings.Theme"),
                    Style: await db.GetAsync<string>(BMachine.UI.Services.ApplicationAppearance.SettingKey),
                    DarkPalette: await db.GetAsync<string>(BMachine.UI.Services.ApplicationAppearance.SakugaPaletteDarkKey),
                    LightPalette: await db.GetAsync<string>(BMachine.UI.Services.ApplicationAppearance.SakugaPaletteLightKey),
                    Motion: await db.GetAsync<string>("Settings.Appearance.Sakuga.Motion"),
                    Reduced: await db.GetAsync<string>("Settings.Appearance.Sakuga.ReducedMotion"),
                    Licensed: await new BMachine.UI.Services.SakugaEntitlementService(db).RevalidateAsync());
            }).GetAwaiter().GetResult();
            RequestedThemeVariant = themeStr.Theme switch
            {
                "Light" => Avalonia.Styling.ThemeVariant.Light,
                "System" => Avalonia.Styling.ThemeVariant.Default,
                _ => Avalonia.Styling.ThemeVariant.Dark
            };
            var sakugaLight = themeStr.Theme == "Light" ||
                themeStr.Theme == "System" && ActualThemeVariant == Avalonia.Styling.ThemeVariant.Light;
            var sakugaActive = themeStr.Licensed &&
                BMachine.UI.Services.ApplicationAppearance.Normalize(themeStr.Style) == "Sakuga";
            if (sakugaActive)
            {
                var palette = sakugaLight ? themeStr.LightPalette : themeStr.DarkPalette;
                foreach (var token in BMachine.UI.Services.ApplicationAppearance.SakugaTokens(sakugaLight, palette))
                    Resources[token.Key] = token.Value;
            }
            Resources["SakugaEnabled"] = sakugaActive;
            Resources["SakugaMotion"] = themeStr.Motion is "Full" or "Off" ? themeStr.Motion : "Lite";
            Resources["SakugaReducedMotion"] = themeStr.Reduced == "True";
        }
        catch { }
    }
    private void ApplySavedDensityBeforeSplash()
    {
        try
        {
            var value = Task.Run(async () =>
            {
                var db = DatabaseService.Shared;
                return await db.GetAsync<string>(BMachine.UI.Services.UiDensityService.SettingKey);
            }).GetAwaiter().GetResult();
            BMachine.UI.Services.UiDensityService.Apply(BMachine.UI.Services.UiDensityService.Parse(value));
        }
        catch { }
    }
    private void Log(string message)
    {
        try
        {
            var path = System.IO.Path.Combine(_qaOptions.IsEnabled
                ? BMachine.Core.Platform.PlatformServiceFactory.Get().GetAppDataDirectory()
                : System.Environment.GetFolderPath(System.Environment.SpecialFolder.Personal), "BMachine_Startup.log");
            System.IO.File.AppendAllText(path, $"[{DateTime.Now:HH:mm:ss}] {message}\n");
        }
        catch { }
    }

    private async Task InitializeAppAsync(IClassicDesktopStyleApplicationLifetime desktop, Window splashWindow, SplashViewModel splashVm)
    {
        Log("InitializeAppAsync Started");
        await Task.Delay(100); 

        try 
        {
            // 2. Initialize Services (Background)
            Log("Creating DatabaseService...");
            _db = DatabaseService.Shared;
            Log("DatabaseService Created.");

            _logService = new ProcessLogService();
            // Isi cache kredensial Trello untuk unduhan media inline (gambar di bubble comment).
            // Tanpa cache ini, DownloadMediaAsync dari UI tanpa creds -> foto pribadi gagal unduh (blank).
            if (_qaOptions.AllowExternalIntegrations) _ = Task.Run(async () =>
            {
                try
                {
                    var k = await _db.GetAsync<string>("Trello.ApiKey");
                    var t = await _db.GetAsync<string>("Trello.Token");
                    BMachine.UI.Services.TrelloRequestSecurity.SetCachedCredentials(k, t);
                }
                catch { /* tanpa cache, unduhan media butuh auth akan gagal (sudah ditangani) */ }
            });

            Log("Loading UI language...");
            var languageService = new LanguageService(_db);
            await languageService.InitializeAsync();
            LocalizationRuntime.SetCurrent(languageService);
            splashVm.StartupLabel = languageService.GetString("shell.startup.session");

            Log("Creating Bootstrapper...");
            var bootstrapper = new Bootstrapper(_db, languageService);
            IProgress<double> progress = new Progress<double>(p => splashVm.Progress = p);
            IProgress<string> status = new Progress<string>(s => 
            {
                splashVm.StatusText = s;
                splashVm.AddLog(s);
                Log($"[Bootstrapper] {s}");
            });

            // Run initialization
            Log("Running Bootstrapper.InitializeAsync...");
            await bootstrapper.InitializeAsync(progress, status, _qaOptions.AllowExternalIntegrations);
            Resources["ProfileFlyoutStyle"] = await _db.GetAsync<string>("Settings.Appearance.ProfileFlyoutStyle") ?? "Default";
            Resources["RadialMenuStyle"] = await _db.GetAsync<string>("Settings.Appearance.RadialMenuStyle") ?? "Default";
            Resources[BMachine.UI.Models.RadialSubmenuDisplay.ResourceKey] = BMachine.UI.Models.RadialSubmenuDisplay.Normalize(
                await _db.GetAsync<string>(BMachine.UI.Models.RadialSubmenuDisplay.SettingKey));
            BMachine.UI.Services.AppIconAppearance.Current.Select(
                await _db.GetAsync<string>(BMachine.UI.Services.AppIconAppearance.SettingKey));
            await new BMachine.UI.Services.SettingsPreloadService(_db).LoadWidgetAppearanceAsync();
            Log("Bootstrapper Completed.");
            await Task.Delay(80);

            // 3. Create Main Window
            Log("Creating MainWindow...");
            var mainWindow = new BMachine.App.Views.MainWindow { ShowActivated = _qaOptions.ShowActivated };
            _qaOptions.ConfigureWindow(mainWindow);
            Log("Creating MainWindowViewModel...");
            var mainVm = new BMachine.App.ViewModels.MainWindowViewModel(_db, _logService, bootstrapper.ThemeService, _qaOptions, languageService);
            mainWindow.DataContext = mainVm;
            Log("MainWindowViewModel Created.");
            
            // MACOS STARTUP BUG FIX: Pre-load dimensions BEFORE the window is SHOWN!
            // This prevents the OS from clipping the Avalonia layout due to programmatic resizing.
            mainVm.InitialLogPanelOpen = await BMachine.UI.Services.LogPanelPreference.LoadAsync(_db);
            var saved = await mainVm.GetSavedWindowState();
            if (saved != null)
            {
                bool isOnScreen = false;
                var targetRect = new PixelRect(saved.Value.X, saved.Value.Y, (int)saved.Value.W, (int)saved.Value.H);
                
                foreach(var screen in mainWindow.Screens.All)
                {
                    if (screen.Bounds.Intersects(targetRect))
                    {
                        isOnScreen = true;
                        break;
                    }
                }

                if (isOnScreen)
                {
                    var targetScreen = mainWindow.Screens.All.First(s => s.Bounds.Intersects(targetRect));
                    var work = targetScreen.WorkingArea;
                    var restoredWidth = Math.Clamp(saved.Value.W, 520, 3840);
                    var restoredHeight = Math.Clamp(saved.Value.H, 220, 2160);
                    mainWindow.Width = restoredWidth;
                    mainWindow.Height = restoredHeight;
                    mainWindow.WindowState = saved.Value.State == WindowState.Maximized
                        ? WindowState.Maximized
                        : WindowState.Normal;
                    mainWindow.Position = new Avalonia.PixelPoint(
                        Math.Clamp(saved.Value.X, work.X, Math.Max(work.X, work.Right - (int)restoredWidth)),
                        Math.Clamp(saved.Value.Y, work.Y, Math.Max(work.Y, work.Bottom - (int)restoredHeight)));
                    mainWindow.WindowStartupLocation = WindowStartupLocation.Manual;
                    mainWindow.WindowStatePreRestored = true;
                }
                else
                {
                    mainWindow.Width = 1100;
                    mainWindow.Height = 800;
                    mainWindow.WindowState = WindowState.Normal;
                    mainWindow.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                    mainWindow.WindowStatePreRestored = true;
                }

            }
            if (saved is null)
            {
                mainWindow.WindowStatePreRestored = true;

            }

            // Wait for Dashboard to initialize while Splash Screen is visible
            Log("Awaiting Dashboard initialization...");
            splashVm.AddLog(BMachine.UI.Services.LocalizationRuntime.Current?.GetString("shell.startup.dataDashboard", "Loading your data and dashboard…") ?? "Loading your data and dashboard…");
            progress.Report(90);
            
            await mainVm.InitializeDashboardAsync();
            
            splashVm.AddLog(BMachine.UI.Services.LocalizationRuntime.Current?.GetString("shell.startup.ready", "BMachine is ready.") ?? "BMachine is ready.");
            progress.Report(100);
            Log("Dashboard is marked ready.");
            
            // Allow progress bar transition animation to finish visually (350ms) before snapping window shut
            await Task.Delay(350);

            // 4. Swap Windows
            Log("Showing MainWindow and closing SplashWindow...");
            desktop.MainWindow = mainWindow; // FIX: Update MainWindow reference
            mainWindow.Show();
            // Re-assert the persisted variant after the window exists: OS/theme events
            // during startup must not leave the main UI on the opposite variant.
            await bootstrapper.ThemeService.ReapplyPersistedThemeAsync();
            // Dynamic Island: pill mengambang di atas aplikasi lain.
            if (_qaOptions.AllowExternalIntegrations)
            {
                var island = BMachine.UI.Services.DynamicIslandService.Current;
                island.ViewModel.ShowDailyTools = true;
#if ISLAND_WINDOWS_MEDIA
                island.ViewModel.MediaSource = new WindowsIslandMediaSource();
#endif
                _ = island.StartAsync(_db);
                BMachine.UI.Services.AgentBridgeHost.Current.Start(
                    BMachine.Core.Platform.PlatformServiceFactory.Get().GetAppDataDirectory());
                BMachine.UI.Services.PhoneTransferService.Current.NoteReceived += text => island.SendAgentNote(text, "HP");
                BMachine.UI.Services.PhoneTransferService.Current.FileReceived += name => island.ShowAgentToast("HP", $"File masuk: {name}");
                BMachine.UI.Services.PhoneTransferService.Current.EnsureStartedIfEnabled();
            }
            #if DEBUG
            // Dev-only harness (Debug builds only, stripped from publish).
            // BMACHINE_DEV_OPEN=toolbox opens the named window for headless UI capture.
            var devOpen = Environment.GetEnvironmentVariable("BMACHINE_DEV_OPEN");
            if (_qaOptions.AllowExternalIntegrations && devOpen == "toolbox")
            {
                new BMachine.UI.Views.ToolboxWindow().Show();
            }
            #endif
            splashWindow.Close();
            Log("MainWindow.Show() called.");
            // Dialog update ditunda sampai titik ini: muncul setelah window utama
            // tampil, bukan di atas splash.
            mainVm.MarkMainWindowReady();
            if (_qaOptions.IsEnabled) await mainVm.OpenQaSettingsAppearanceAsync();
            
            _mainWindow = mainWindow;
            
            // Hook Focus Events
            mainWindow.Activated += (s, e) => WeakReferenceMessenger.Default.Send(new AppFocusChangedMessage(true));
            mainWindow.Deactivated += (s, e) => WeakReferenceMessenger.Default.Send(new AppFocusChangedMessage(false));
            
            desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnMainWindowClose;

            // 5. Post-Init (Hooks)
            if (_qaOptions.AllowExternalIntegrations)
            try
            {
                Log("Initializing InputHook...");
                _inputHook = new GlobalInputHookService();
                _inputHook.OnMouseWheel += (pos, delX, delY) => {
                    // Normalize delta: Most libs give 1/-1 for notch, but let's pass as is
                    // and let the view decide multiplier. We also use InvalidateVisual to unfreeze.
                    WeakReferenceMessenger.Default.Send(new GlobalMouseWheelMessage(pos, delX, delY));
                };
                _inputHook.OnTriggerDown += OnRadialTrigger;
                _inputHook.OnTriggerUp += OnRadialRelease;
                _inputHook.OnMouseMove += OnRadialMove;
                _inputHook.OnRecorded += OnShortcutRecorded;
                
                LoadInitialShortcutConfig();
                Log("InputHook Initialized.");
            }
            catch(Exception ex)
            {
                Log($"[Hook Error] Global hook initialization failed ({ex.GetType().Name}).");
                _logService.AddLog($"[Hook Error] Global hook initialization failed ({ex.GetType().Name}).");
            }

            desktop.Exit += (s, e) => 
            {
                BMachine.UI.Services.DynamicIslandService.Current.HideWindow();
                _radialMenuWindow?.Close();
                _inputHook?.Dispose();
            };
            
            WeakReferenceMessenger.Default.RegisterAll(this);
            Log("Initialization Complete.");

            // Env var BMACHINE_RADIAL_TEST=1: langsung open radial menu saat start (bypass hotkey global)
            if (_qaOptions.AllowExternalIntegrations && System.Environment.GetEnvironmentVariable("BMACHINE_RADIAL_TEST") == "1")
            {
                Log("[App] BMACHINE_RADIAL_TEST=1: auto-opening radial menu");
                Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(async () =>
                {
                    await Task.Delay(1500);
                    var pos = GetCursorScreenPosFallback();
                    OnRadialTrigger(pos);
                });
            }

            // Command-line folder arguments (e.g. drag folder to exe, Open With, or CLI test)
            if (_qaOptions.AllowExternalIntegrations && desktop.Args != null && desktop.Args.Length > 0)
            {
                var validDirs = desktop.Args
                    .Where(a => !string.IsNullOrWhiteSpace(a) && (System.IO.Directory.Exists(a) || a.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)))
                    .ToArray();
                if (validDirs.Length > 0)
                {
                    Log($"Opening {validDirs.Length} startup folder(s) in Batch...");
                    WeakReferenceMessenger.Default.Send(new BMachine.UI.Messages.BatchAddFoldersMessage(validDirs));
                    WeakReferenceMessenger.Default.Send(new BMachine.UI.Messages.NavigateToPageMessage("Batch"));
                }
            }
        }
        catch (Exception ex)
        {
             Log($"[CRITICAL ERROR] App launch failed: {ex}");
             Console.Error.WriteLine($"[CRITICAL ERROR] App launch failed: {ex}");
             Environment.ExitCode = 1;
             splashWindow.Close();
        }
    }
    
    private void OnShortcutRecorded(BMachine.UI.Models.TriggerConfig config)
    {
         if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
         {
             Avalonia.Threading.Dispatcher.UIThread.Post(() => OnShortcutRecorded(config));
             return;
         }
         // Forward to UI
         WeakReferenceMessenger.Default.Send(new TriggerRecordedMessage(config));
         
         // Auto-disable recording
         if (_inputHook != null) _inputHook.IsRecording = false;
         WeakReferenceMessenger.Default.Send(new SetRecordingModeMessage(false));
    }
    
    public void Receive(SetRecordingModeMessage message)
    {
        if (_inputHook != null)
        {
            _inputHook.IsRecording = message.Value;
        }
    }

    public void Receive(UpdateTriggerConfigMessage message)
    {
        if (_inputHook != null)
        {
            _inputHook.UpdateConfig(message.Value);
        }
    }
    
    private void OnRadialTrigger(Point screenPos)
    {
        Console.WriteLine($"[App] OnRadialTrigger called at {screenPos}");
        
        Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
        {
            try 
            {
                if (_radialMenuWindow == null)
                {
                    Console.WriteLine("[App] creating new RadialMenuWindow");
                    _radialMenuWindow = new RadialMenuWindow();
                    var vm = new RadialMenuViewModel(_db, _logService);
                    vm.RequestClose += () => _radialMenuWindow?.Hide();
                    _radialMenuWindow.DataContext = vm;
                    _radialMenuWindow.Closed += (s,e) => _radialMenuWindow = null;
                }
                else
                {
                     Console.WriteLine("[App] Reusing existing RadialMenuWindow");
                }
    
                // Reposition
                double w = _radialMenuWindow.Width;
                double h = _radialMenuWindow.Height;
                if (double.IsNaN(w)) w = 300; 
                if (double.IsNaN(h)) h = 300;
    
                Console.WriteLine($"[App] Positioning at {screenPos.X - w/2}, {screenPos.Y - h/2}");
                var scaling = _radialMenuWindow.Screens.ScreenFromPoint(new PixelPoint((int)screenPos.X, (int)screenPos.Y))?.Scaling ?? 1.0;
                _radialMenuWindow.Position = new PixelPoint((int)Math.Round(screenPos.X - w * scaling / 2), (int)Math.Round(screenPos.Y - h * scaling / 2));
                _radialMenuWindow.Show();
                _radialMenuWindow.Activate(); // Focus
                
                if (_radialMenuWindow.DataContext is RadialMenuViewModel vmRef)
                {
                    vmRef.IsVisible = true;
                    vmRef.ReloadScripts(); 
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[App] Error showing radial menu: {ex}");
            }
        });
    }

    private void OnRadialRelease(Point screenPos) => RouteRadialPointer(screenPos, isRelease: true);

    private void OnRadialMove(Point screenPos) => RouteRadialPointer(screenPos, isRelease: false);

    private void RouteRadialPointer(Point screenPos, bool isRelease)
    {
        Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            _radialMenuWindow?.UpdateScreenPointer(new PixelPoint((int)screenPos.X, (int)screenPos.Y), isRelease));
    }

    public void Receive(ShutdownMessage message)
        {
            _radialMenuWindow?.Close();
            _inputHook?.Dispose();
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d) d.Shutdown();
        }

    private async void LoadInitialShortcutConfig()
    {
        try
        {
            if (_db == null) return;
            var json = await _db.GetAsync<string>("ShortcutConfig");
            if (!string.IsNullOrEmpty(json))
            {
                var config = System.Text.Json.JsonSerializer.Deserialize<BMachine.UI.Models.TriggerConfig>(json);
                 if (config != null && _inputHook != null)
                 {
                     _inputHook.UpdateConfig(config);
                     Console.WriteLine($"[App] Loaded Initial Shortcut: {config}");
                 }
            }
        }
        catch(Exception ex) { Console.WriteLine($"Error loading shortcut: {ex.Message}"); }
    }

    /// <summary>Ambil posisi kursor layar via Win32 GetCursorPos.</summary>
    private static Point GetCursorScreenPosFallback()
    {
        return GetCursorPos(out var p) ? new Point(p.X, p.Y) : new Point(400, 400);
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct WinPoint { public int X; public int Y; }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetCursorPos(out WinPoint p);
}
