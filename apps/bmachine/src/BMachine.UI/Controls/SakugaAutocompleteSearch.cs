using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Markup.Xaml.MarkupExtensions;

namespace BMachine.UI.Controls;

/// <summary>Non-input search mark in the existing Semi AutoCompleteBox content slot.
/// Does not subscribe to text, selection or keyboard events. Never replaces caller content.</summary>
public sealed class SakugaAutocompleteSearch : TemplatedControl
{
    public static readonly AttachedProperty<bool> EnabledProperty = AvaloniaProperty.RegisterAttached<SakugaAutocompleteSearch, AutoCompleteBox, bool>("Enabled");
    public static bool GetEnabled(AutoCompleteBox box) => box.GetValue(EnabledProperty);
    public static void SetEnabled(AutoCompleteBox box, bool value) => box.SetValue(EnabledProperty, value);

    static SakugaAutocompleteSearch()
    {
        EnabledProperty.Changed.AddClassHandler<AutoCompleteBox>((box, _) =>
        {
            if (GetEnabled(box))
            {
                if (box.InnerLeftContent != null) return;
                var mark = new SakugaAutocompleteSearch { Width = 12, Height = 12, Margin = new Thickness(8, 0, 2, 0), IsHitTestVisible = false, Focusable = false };
                mark.Bind(ForegroundProperty, new DynamicResourceExtension("SakugaInkBrush"));
                box.SetCurrentValue(AutoCompleteBox.InnerLeftContentProperty, mark);
            }
            else if (box.InnerLeftContent is SakugaAutocompleteSearch)
                box.SetCurrentValue(AutoCompleteBox.InnerLeftContentProperty, null);
        });
        AffectsRender<SakugaAutocompleteSearch>(ForegroundProperty);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var pen = new Pen(Foreground, 1.5, lineCap: PenLineCap.Round);
        context.DrawEllipse(null, pen, new Point(4.5, 4.5), 3.5, 3.5);
        context.DrawLine(pen, new Point(7.2, 7.2), new Point(11, 11));
    }
}
