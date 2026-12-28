using System.ComponentModel;
using System.Globalization;

namespace BMachine.SDK;

public interface ILanguageService : INotifyPropertyChanged
{
    CultureInfo CurrentLanguage { get; }
    IReadOnlyList<CultureInfo> AvailableLanguages { get; }
    
    // Get curated copy by stable key; optional fallback supports a readable preview if wiring is partial.
    string GetString(string key);
    string GetString(string key, string? fallback);
    string Format(string key, params object?[] args);
    string FormatCount(string key, long count);
    string FormatNumber(double value);
    
    // Indexer for direct XAML binding; raise Item[] on locale change.
    string this[string key] { get; }

    Task InitializeAsync();
    Task SetLanguageAsync(string languageCode);
}
