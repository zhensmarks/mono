using System.Globalization;
using System.Text.Json;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BMachine.UI.Services;

/// <summary>Single application-wide localizer source for live XAML bindings.</summary>
public static partial class LocalizationRuntime
{
    private static readonly object Gate = new();
    private static readonly LocalizationBindingSource BindingSource = new();
    private static LanguageService? _current;
    private static IReadOnlyDictionary<string, string>? _englishFallback;

    public static LanguageService? Current
    {
        get { lock (Gate) return _current; }
    }

    public static LanguageService? SetCurrent(LanguageService? service)
    {
        LanguageService? previous;
        lock (Gate)
        {
            previous = _current;
            _current = service;
        }
        BindingSource.Refresh(service?.CurrentLanguage ?? CultureInfo.GetCultureInfo("en-US"));
        return previous;
    }

    public static Binding CreateBinding(string key, string? fallback = null)
    {
        var initial = Resolve(key, fallback);
        return new Binding(nameof(LocalizationBindingSource.CurrentLanguage))
        {
            Source = BindingSource,
            Converter = new FuncValueConverter<CultureInfo, string>(_ => Resolve(key, fallback)),
            FallbackValue = initial,
            TargetNullValue = initial
        };
    }

    internal static void SetEnglishFallback(IReadOnlyDictionary<string, string> catalogue)
    {
        lock (Gate) _englishFallback = catalogue;
    }

    private static string Resolve(string key, string? fallback)
    {
        var current = Current;
        if (current is not null) return current.GetString(key, fallback);

        IReadOnlyDictionary<string, string>? english;
        lock (Gate) english = _englishFallback;
        if (english is null)
        {
            try
            {
                english = LoadMergedCatalogue("en-US");
                lock (Gate) _englishFallback ??= english;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError($"English localization fallback is not available ({ex.GetType().Name}).");
            }
        }
        if (english is not null && english.TryGetValue(key, out var copy)) return copy;
        return fallback ?? "This text is unavailable.";
    }

    private sealed partial class LocalizationBindingSource : ObservableObject
    {
        [ObservableProperty]
        private CultureInfo _currentLanguage = CultureInfo.GetCultureInfo("en-US");

        public void Refresh(CultureInfo culture)
        {
            CurrentLanguage = culture;
            OnPropertyChanged(nameof(CurrentLanguage));
        }
    }

    internal static IReadOnlyDictionary<string, string> LoadMergedCatalogue(string languageCode)
    {
        var merged = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var uri in GetCatalogueUris(languageCode))
        {
            using var stream = AssetLoader.Open(uri);
            var strings = JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
            if (strings is null) continue;
            foreach (var (key, value) in strings)
            {
                if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(value))
                    throw new InvalidDataException($"Localization resource contains an empty key/copy: {uri} ({key})");
                if (!merged.TryAdd(key, value)) throw new InvalidDataException($"Duplicate localization key '{key}' in {uri}.");
            }
        }
        return merged;
    }

    private static IEnumerable<Uri> GetCatalogueUris(string languageCode)
    {
        var root = new Uri($"avares://BMachine.UI/Assets/i18n/{languageCode}/");
        var index = new Uri(root, "index.json");
        if (!AssetLoader.Exists(index)) throw new FileNotFoundException($"Localization index is missing: {index}");
        using var stream = AssetLoader.Open(index);
        var surfaces = JsonSerializer.Deserialize<string[]>(stream) ?? [];
        foreach (var surface in surfaces)
        {
            if (string.IsNullOrWhiteSpace(surface) || !surface.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_'))
                throw new InvalidDataException($"Invalid localization surface name: {surface}");
            var uri = new Uri(root, surface + ".json");
            if (!AssetLoader.Exists(uri)) throw new FileNotFoundException($"Localization resource is missing: {uri}");
            yield return uri;
        }
    }
}

public static class LocalizationCatalog
{
    public static IReadOnlyList<string> ValidateEmbeddedCatalogues()
    {
        var errors = new List<string>();
        var english = LocalizationRuntime.LoadMergedCatalogue("en-US");
        var indonesian = LocalizationRuntime.LoadMergedCatalogue("id-ID");
        foreach (var key in english.Keys.Except(indonesian.Keys, StringComparer.Ordinal)) errors.Add($"id-ID missing: {key}");
        foreach (var key in indonesian.Keys.Except(english.Keys, StringComparer.Ordinal)) errors.Add($"en-US missing: {key}");
        foreach (var key in english.Keys.Intersect(indonesian.Keys, StringComparer.Ordinal))
        {
            var en = english[key];
            var id = indonesian[key];
            if (string.IsNullOrWhiteSpace(en)) errors.Add($"en-US empty copy: {key}");
            if (string.IsNullOrWhiteSpace(id)) errors.Add($"id-ID empty copy: {key}");
            if (!ExtractFormatArguments(en).SequenceEqual(ExtractFormatArguments(id))) errors.Add($"Format argument mismatch: {key}");
        }
        return errors;
    }

    private static int[] ExtractFormatArguments(string value)
    {
        var indexes = new SortedSet<int>();
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] != '{') continue;
            if (i + 1 < value.Length && value[i + 1] == '{') { i++; continue; }
            var close = value.IndexOf('}', i + 1);
            if (close < 0) return [-1];
            var token = value.AsSpan(i + 1, close - i - 1);
            var comma = token.IndexOfAny(',', ':');
            if (comma >= 0) token = token[..comma];
            if (!int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var index)) return [-1];
            indexes.Add(index);
            i = close;
        }
        return indexes.ToArray();
    }
}

public static class LocalizationCatalogUtilities
{
}

