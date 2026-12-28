using System.Globalization;
using System.Text.Json;
using Avalonia.Threading;
using BMachine.SDK;
using BMachine.UI.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BMachine.UI.Services;

public partial class LanguageService : ObservableObject, ILanguageService
{
    private const string DefaultLanguage = "en-US";
    private const string IndonesianLanguage = "id-ID";
    private readonly IDatabase _database;
    private readonly object _catalogueGate = new();
    private IReadOnlyDictionary<string, string> _activeStrings = new Dictionary<string, string>();
    private IReadOnlyDictionary<string, string> _englishStrings = new Dictionary<string, string>();
    private readonly HashSet<string> _missingKeys = new(StringComparer.Ordinal);
    private bool _initialized;

    [ObservableProperty]
    private CultureInfo _currentLanguage = CultureInfo.GetCultureInfo(DefaultLanguage);

    public LanguageService(IDatabase database) => _database = database;

    public IReadOnlyList<CultureInfo> AvailableLanguages { get; } = Array.AsReadOnly([
        CultureInfo.GetCultureInfo(DefaultLanguage),
        CultureInfo.GetCultureInfo(IndonesianLanguage)
    ]);

    public IReadOnlyCollection<string> MissingKeys
    {
        get { lock (_catalogueGate) return _missingKeys.ToArray(); }
    }

    public string this[string key] => GetString(key);

    public string GetString(string key) => GetString(key, null);

    public string GetString(string key, string? fallback)
    {
        if (string.IsNullOrWhiteSpace(key)) return string.Empty;
        IReadOnlyDictionary<string, string> active;
        IReadOnlyDictionary<string, string> english;
        lock (_catalogueGate) (active, english) = (_activeStrings, _englishStrings);

        if (active.TryGetValue(key, out var value)) return value;
        if (english.TryGetValue(key, out value))
        {
            if (CurrentLanguage.Name != DefaultLanguage) RecordMissingKey(key);
            return value;
        }
        RecordMissingKey(key);
        if (!string.IsNullOrWhiteSpace(fallback)) return fallback;
        return CurrentLanguage.Name == IndonesianLanguage
            ? "Teks ini belum tersedia."
            : "This text is unavailable.";
    }

    public async Task InitializeAsync()
    {
        await EnsureCataloguesLoadedAsync().ConfigureAwait(false);
        var saved = await _database.GetAsync<string>("Settings.Language").ConfigureAwait(false);
        await ApplyLanguageAsync(saved ?? DefaultLanguage, persist: false).ConfigureAwait(false);
    }

    public async Task SetLanguageAsync(string languageCode)
    {
        await EnsureCataloguesLoadedAsync().ConfigureAwait(false);
        await ApplyLanguageAsync(languageCode, persist: true).ConfigureAwait(false);
    }

    public string Format(string key, params object?[] args)
        => FormatCopy(key, GetString(key), args);

    public string FormatWithFallback(string key, string fallback, params object?[] args)
        => FormatCopy(key, GetString(key, fallback), args);

    private string FormatCopy(string key, string copy, object?[] args)
    {
        try { return string.Format(CurrentLanguage, copy, args); }
        catch (FormatException ex)
        {
            System.Diagnostics.Trace.TraceError($"Invalid localized format for '{key}': {ex.Message}");
            RecordMissingKey($"{key}#format");
            return copy;
        }
    }

    public string FormatCount(string key, long count)
    {
        var category = CurrentLanguage.Name == IndonesianLanguage
            ? "other"
            : count == 1 ? "one" : "other";
        var pluralKey = $"{key}.{category}";
        var copy = GetString(pluralKey);
        try { return string.Format(CurrentLanguage, copy, count); }
        catch (FormatException ex)
        {
            System.Diagnostics.Trace.TraceError($"Invalid localized count format for '{pluralKey}': {ex.Message}");
            RecordMissingKey($"{pluralKey}#format");
            return copy;
        }
    }

    public string FormatNumber(double value) => value.ToString("N1", CurrentLanguage);

    internal Avalonia.Data.Binding GetBinding(string key, string? fallback) =>
        LocalizationRuntime.CreateBinding(key, fallback);

    private async Task EnsureCataloguesLoadedAsync()
    {
        if (_initialized) return;
        await Task.Run(() =>
        {
            lock (_catalogueGate)
            {
                if (_initialized) return;
                _englishStrings = LocalizationRuntime.LoadMergedCatalogue(DefaultLanguage);
                _activeStrings = _englishStrings;
                LocalizationRuntime.SetEnglishFallback(_englishStrings);
                _initialized = true;
            }
        }).ConfigureAwait(false);
    }

    private async Task ApplyLanguageAsync(string languageCode, bool persist)
    {
        var normalized = NormalizeLanguage(languageCode);
        var catalogue = normalized == DefaultLanguage
            ? _englishStrings
            : await Task.Run(() => LocalizationRuntime.LoadMergedCatalogue(normalized)).ConfigureAwait(false);
        var culture = CultureInfo.GetCultureInfo(normalized);

        void Apply()
        {
            lock (_catalogueGate) _activeStrings = catalogue;
            CurrentLanguage = culture;
            LocalizationRuntime.SetCurrent(this);
            OnPropertyChanged("Item[]");
            OnPropertyChanged(string.Empty);
        }

        if (Dispatcher.UIThread.CheckAccess()) Apply();
        else await Dispatcher.UIThread.InvokeAsync(Apply);

        if (persist) await _database.SetAsync("Settings.Language", normalized).ConfigureAwait(false);
    }

    private static string NormalizeLanguage(string? languageCode)
    {
        if (string.IsNullOrWhiteSpace(languageCode)) return DefaultLanguage;
        try
        {
            var culture = CultureInfo.GetCultureInfo(languageCode);
            return culture.Name.StartsWith("id", StringComparison.OrdinalIgnoreCase)
                ? IndonesianLanguage
                : DefaultLanguage;
        }
        catch (CultureNotFoundException) { return DefaultLanguage; }
    }

    private void RecordMissingKey(string key)
    {
        bool added;
        lock (_catalogueGate) added = _missingKeys.Add(key);
        if (added) System.Diagnostics.Trace.TraceError($"Missing localization key: '{key}' ({CurrentLanguage.Name}).");
    }
}
