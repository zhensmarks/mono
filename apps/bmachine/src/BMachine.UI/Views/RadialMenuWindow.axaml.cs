using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using BMachine.UI.Models;
using BMachine.UI.ViewModels;

namespace BMachine.UI.Views;

public partial class RadialMenuWindow : Window
{
    private Control? _radialSurface;

    private Control Surface => _radialSurface ??=
        this.FindControl<Grid>("RadialSurface") ?? (Control)this;

    public RadialMenuWindow()
    {
        InitializeComponent();
        this.Deactivated += (s, e) => this.Hide(); // Auto-hide on focus loss
        
        // Track mouse movement for highlight
        this.PointerMoved += OnPointerMoved;
        this.PointerReleased += OnPointerReleased;
        
        // Reset page when window becomes visible
        this.Opened += (s, e) =>
        {
            if (DataContext is RadialMenuViewModel vm)
            {
                vm.ResetPage();
            }
        };
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (DataContext is RadialMenuViewModel vm)
        {
            var pos = e.GetPosition(Surface);
            vm.UpdateHighlight(pos, Surface.Bounds.Size);
        }
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (DataContext is RadialMenuViewModel vm)
        {
            var pos = e.GetPosition(Surface);
            var w = Surface.Bounds.Width;
            var h = Surface.Bounds.Height;
            double dx = pos.X - w / 2;
            double dy = pos.Y - h / 2;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            // Deadzone atau luar window → clear cincin luar
            if (dist < 40 || dist > 154)
            {
                vm.UpdateHighlight(new Point(w / 2, h / 2), new Size(w, h));
            }
            else
            {
                vm.UpdateHighlight(pos, new Size(w, h));
            }
        }
    }

    public Point ToSurfacePoint(Point windowPoint) =>
        this.TranslatePoint(windowPoint, Surface) ?? windowPoint;

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
