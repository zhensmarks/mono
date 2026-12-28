using System;
using System.Threading.Tasks;
using BMachine.Core.PluginSystem;
using BMachine.SDK;
using BMachine.UI.ViewModels;

namespace BMachine.UI.Services;

public class Bootstrapper
{
    private readonly IDatabase _database;
    private readonly ILanguageService _languageService;
    public ThemeService ThemeService { get; }

    /// <summary>Manager plugin aktif setelah bootstrap; dipakai UI untuk
    /// menampilkan menu &amp; widget dari plugin.</summary>
    public static PluginManager? PluginManager { get; private set; }

    public Bootstrapper(IDatabase database, ILanguageService? languageService = null)
    {
        _database = database;
        _languageService = languageService ?? LocalizationRuntime.Current ?? new LanguageService(database);
        ThemeService = new ThemeService(database);
    }

    public async Task InitializeAsync(IProgress<double>? progress = null, IProgress<string>? status = null, bool allowExternalIntegrations = true)
    {
        await _languageService.InitializeAsync();

        // 1. Init Database
        status?.Report(L("startup.database.connect"));
        progress?.Report(10);
        await Task.Yield();

        // 2. Load Core Settings
        status?.Report(L("startup.settings.load"));
        progress?.Report(20);
        
        // Initialize Theme BEFORE verifying scripts or showing UI
        try
        {
            await ThemeService.InitializeAsync();
            status?.Report(L("startup.theme.applied"));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[WARNING] Theme initialization failed ({ex.GetType().Name}).");
            status?.Report(L("startup.theme.warning"));
        }
        progress?.Report(30);

        // 2a. Preload All Settings (with robust error handling)
        status?.Report(L("startup.settings.preload"));
        progress?.Report(35);
        try
        {
            var settingsPreload = new SettingsPreloadService(_database);
            if (allowExternalIntegrations) await settingsPreload.PreloadAllSettingsAsync();
            status?.Report(L("startup.settings.cached"));
        }
        catch (Exception ex)
        {
            // Don't crash if preload fails - just log and continue
            Console.WriteLine($"[WARNING] Settings preload failed ({ex.GetType().Name}); continuing with defaults.");
            status?.Report(L("startup.settings.warning"));
        }
        progress?.Report(50);

        // 3. Verify Scripts
        status?.Report(L("startup.dependencies.check"));
        progress?.Report(55);
        await Task.Yield(); 
        status?.Report(L("startup.engine.ready"));

        if (!allowExternalIntegrations)
        {
            status?.Report(L("startup.qa.integrationsDisabled"));
            progress?.Report(100);
            return;
        }

        // 4. Initialize Services
        status?.Report(L("startup.services.prepare"));
        progress?.Report(65);
        await Task.Yield();
        status?.Report(L("startup.services.ready"));
        
        // Register Update Service (Singleton-ish via ServiceLocator pattern typically, but here we just ensure logic is ready)
        // For now, MainWindowViewModel creates it, so we might just log ready.
        
        // 5. Initialize Plugins
        status?.Report(L("startup.plugins.prepare"));
        progress?.Report(75);
        try
        {
            var eventBus = new EventBus();
            var logger = new SimpleLogger(); 
            var activity = new ActivityService(_database);
            var nav = new NavigationService(); 
            var notify = ToastNotificationService.Instance; 
            
            status?.Report(L("startup.plugins.buildGraph"));
            // Build mocked/real dep graph
            var pluginManager = new BMachine.Core.PluginSystem.PluginManager(
                System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "plugins"),
                eventBus,
                logger, 
                _database,
                activity,
                nav,
                notify,
                new AppServiceProvider() // Use Simple Provider
            );
            
            status?.Report(L("startup.plugins.load"));
            progress?.Report(80);
            await pluginManager.LoadAllPluginsAsync();
            PluginManager = pluginManager;
            status?.Report(_languageService.Format("startup.plugins.loaded", pluginManager.Plugins.Count));
        }
        catch (Exception ex)
        {
             Console.WriteLine($"[WARNING] Plugin initialization failed ({ex.GetType().Name}).");
             status?.Report(L("startup.plugins.warning"));
        }

        // 6. Finalizing
        status?.Report(L("startup.ui.sync"));
        progress?.Report(85);

        status?.Report(L("startup.ready"));
        progress?.Report(100);
    }

    private string L(string key) => _languageService.GetString(key);

    // Quick mock services to satisfy constructor if real ones aren't available yet
    // In a real app we'd use DI container.
    public class SimpleLogger : ILogger
    {
        public void Debug(string message) => Console.WriteLine($"[DEBUG] {message}");
        public void Info(string message) => Console.WriteLine($"[INFO] {message}");
        public void Warning(string message) => Console.WriteLine($"[WARN] {message}");
        public void Error(string message, Exception? ex = null) => Console.WriteLine(ex is null ? "[ERROR] Plugin operation failed." : $"[ERROR] Plugin operation failed ({ex.GetType().Name}).");
    }

    public class AppServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    public class ActivityService : IActivityService 
    {
        private readonly IDatabase _db;
        public ActivityService(IDatabase db) => _db = db;
        public Task ClearAsync() => Task.CompletedTask;
        public Task<int> GetCountAsync(string type) => Task.FromResult(0);
        public Task<IEnumerable<ActivityLog>> GetRecentAsync(int count = 10) => Task.FromResult(Enumerable.Empty<ActivityLog>());
        public Task LogAsync(string type, string title, string description) => Task.CompletedTask;
    }

    public class NavigationService : INavigationService 
    {
        public bool CanGoBack => false;
        public void GoBack() {}
        public void NavigateTo(string viewId, object? parameter = null) {}
    }

    public class NotificationService : INotificationService
    {
        public Task<bool> ShowConfirmAsync(string message, string? title = null) => Task.FromResult(true);
        public void ShowError(string message, string? title = null) => Console.WriteLine($"[Error] {message}");
        public void ShowInfo(string message, string? title = null) => Console.WriteLine($"[Info] {message}");
        public void ShowSuccess(string message, string? title = null) => Console.WriteLine($"[Success] {message}");
        public void ShowWarning(string message, string? title = null) => Console.WriteLine($"[Warn] {message}");
    }
}
