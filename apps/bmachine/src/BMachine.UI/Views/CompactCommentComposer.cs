using System;
using Avalonia.Controls;
using BMachine.UI.Services;

namespace BMachine.UI.Views;

internal static class CompactCommentComposer
{
    private static string Text(string key, string fallback) =>
        LocalizationRuntime.Current?.GetString(key, fallback) ?? fallback;

    public static void Attach(Grid viewport, ScrollViewer composer, Button toggle, TextBox editor)
    {
        bool compact = false;
        bool expanded = false;

        void Update()
        {
            bool small = viewport.Bounds.Height < 200;
            if (small != compact)
                expanded = small && composer.IsKeyboardFocusWithin;

            compact = small;
            bool restoreFocus = !small && toggle.IsFocused;
            composer.MaxHeight = small ? Math.Max(0, viewport.Bounds.Height - 40) : double.PositiveInfinity;
            composer.IsVisible = !small || expanded;
            toggle.Content = expanded
                ? Text("comment.composer.hide", "Hide composer")
                : Text("comment.composer.write", "Write a comment");
            toggle.IsVisible = small;
            if (restoreFocus)
                editor.Focus();
        }

        viewport.SizeChanged += (_, _) => Update();
        toggle.Click += (_, _) =>
        {
            expanded = !expanded;
            Update();
            if (expanded)
                editor.Focus();
            else
                toggle.Focus();
        };
    }
}
