using Avalonia;
using Avalonia.Controls;

namespace BMachine.UI.Controls;

/// <summary>Island capsule whose actual Border corner radius follows the bound live surface radius.</summary>
public sealed class DynamicIslandFrame : Border
{
    public static readonly StyledProperty<double> IslandRadiusProperty =
        AvaloniaProperty.Register<DynamicIslandFrame, double>(nameof(IslandRadius));

    public double IslandRadius
    {
        get => GetValue(IslandRadiusProperty);
        set => SetValue(IslandRadiusProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IslandRadiusProperty)
        {
            var radius = double.IsFinite(IslandRadius) ? System.Math.Max(0, IslandRadius) : 0;
            SetCurrentValue(CornerRadiusProperty, new CornerRadius(radius));
        }
    }
}
