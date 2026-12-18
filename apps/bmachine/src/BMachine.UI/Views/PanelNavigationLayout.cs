using Avalonia.Controls;

namespace BMachine.UI.Views;

/// <summary>
/// Keeps the Log Panel tab slots equal while removing hidden Explorer/Doc slots
/// from the layout instead of leaving blank columns behind.
/// </summary>
public static class PanelNavigationLayout
{
    public const int ColumnCount = 6;

    public static GridLength[] GetColumnWidths(bool explorerVisible, bool docVisible, bool masterVisible = true, bool toneVisible = true)
    {
        var tab = new GridLength(1, GridUnitType.Star);
        var collapsed = new GridLength(0);

        return
        [
            explorerVisible ? GridLength.Auto : collapsed,
            explorerVisible ? GridLength.Auto : collapsed,
            tab,
            masterVisible ? tab : collapsed,
            docVisible ? tab : collapsed,
            toneVisible ? tab : collapsed
        ];
    }
}
