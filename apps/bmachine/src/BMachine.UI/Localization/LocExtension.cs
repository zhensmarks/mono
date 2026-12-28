using Avalonia.Markup.Xaml;
using BMachine.UI.Services;

namespace BMachine.UI.Localization;

/// <summary>Returns a live binding to reviewed locale copy; never translates at runtime.</summary>
public sealed class LocExtension : MarkupExtension
{
    public string Key { get; set; } = string.Empty;
    public string? Fallback { get; set; }

    public override Avalonia.Data.Binding ProvideValue(IServiceProvider serviceProvider) =>
        LocalizationRuntime.CreateBinding(Key, Fallback);
}

public sealed class LocBindingProbe : Avalonia.Controls.TextBlock
{
    public void SetLocalizedText(string key, string? fallback = null)
    {
        var service = LocalizationRuntime.Current
            ?? throw new InvalidOperationException("Localization must be initialized before loading a localized view.");
        Bind(TextProperty, service.GetBinding(key, fallback));
    }
}
