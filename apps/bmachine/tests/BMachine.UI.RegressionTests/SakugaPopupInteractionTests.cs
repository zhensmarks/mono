using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Controls.Notifications;
using BMachine.UI.Controls;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class SakugaPopupInteractionTests
{
    private static void Configure(bool enabled = true, string motion = "Full", bool reduced = false)
    {
        Application.Current!.Resources["SakugaEnabled"] = enabled;
        Application.Current.Resources["SakugaMotion"] = motion;
        Application.Current.Resources["SakugaReducedMotion"] = reduced;
    }
    private static void Enable(Control control, bool enabled = true)
    {
        SakugaPopupInteraction.SetEnabled(control, enabled);
    }
    private static SakugaFxHost? Host(Control control) => AdornerLayer.GetAdornerLayer(control)?.Children.OfType<SakugaFxHost>().SingleOrDefault();
    private static void Clear(Control control)
    {
        if (Host(control) is { } host) AdornerLayer.GetAdornerLayer(control)!.Children.Remove(host);
    }

    private sealed class ObservedFlyout : Flyout
    {
        public Control? Presenter { get; private set; }
        protected override Control CreatePresenter()
        {
            Presenter = base.CreatePresenter();
            Enable(Presenter);
            return Presenter;
        }
    }

    [AvaloniaFact]
    public void FlyoutActuallyShowsAndHidesWithDialogVocabulary()
    {
        Configure();
        var anchor = new Button { Content = "Open" };
        var flyout = new ObservedFlyout { Content = new TextBlock { Text = "Dialog body" } };
        var window = new Window { Width = 400, Height = 240, Content = anchor };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            flyout.ShowAt(anchor);
            SettingsSidebarResizeTests.Flush(window);
            Assert.True(flyout.IsOpen);
            Assert.Equal("zudon", Host(anchor)?.LastWord);
            Clear(anchor);
            flyout.Hide();
            Assert.False(flyout.IsOpen);
            Assert.Equal("shu", Host(anchor)?.LastWord);
            Clear(anchor);
            flyout.ShowAt(anchor);
            SettingsSidebarResizeTests.Flush(window);
            Assert.Equal("zudon", Host(anchor)?.LastWord);
            Clear(anchor);
            anchor.IsVisible = false;
            flyout.Hide();
            Assert.Null(Host(anchor));
        }
        finally { flyout.Hide(); window.Close(); Configure(false); }
    }

    [AvaloniaFact]
    public void ExistingPopupActuallyOpensAndCloses()
    {
        Configure();
        var anchor = new Button { Content = "Popup" };
        var popup = new Popup { PlacementTarget = anchor, Child = new TextBlock { Text = "Body" } };
        Enable(popup);
        var window = new Window { Width = 400, Height = 240, Content = anchor };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            popup.Open();
            Assert.True(popup.IsOpen);
            Assert.NotNull(popup.Host);
            Assert.Equal("shupa", Host(anchor)?.LastWord);
            Clear(anchor);
            popup.Close();
            Assert.False(popup.IsOpen);
            Assert.Null(popup.Host);
            Assert.Equal("pachin", Host(anchor)?.LastWord);
        }
        finally { popup.Close(); window.Close(); Configure(false); }
    }

    [AvaloniaFact]
    public void ContextMenuActuallyOpensAndCloses()
    {
        Configure();
        var anchor = new Button { Content = "Menu" };
        var menu = new ContextMenu { Items = { new MenuItem { Header = "Action" } } };
        Enable(menu);
        var window = new Window { Width = 400, Height = 240, Content = anchor };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            menu.Open(anchor); SettingsSidebarResizeTests.Flush(window);
            Assert.True(menu.IsOpen);
            Assert.Equal("shupa", Host(anchor)?.LastWord);
            Clear(anchor);
            menu.Close();
            Assert.False(menu.IsOpen);
            Assert.Equal("pachin", Host(anchor)?.LastWord);
        }
        finally { menu.Close(); window.Close(); Configure(false); }
    }

    [AvaloniaTheory]
    [InlineData(false, "Full", false)]
    [InlineData(true, "Lite", false)]
    [InlineData(true, "Off", false)]
    [InlineData(true, "Full", true)]
    public void PopupMotionGatesDoNotAllocateHost(bool enabled, string motion, bool reduced)
    {
        Configure(enabled, motion, reduced);
        var anchor = new Button();
        var popup = new Popup { PlacementTarget = anchor, Child = new TextBlock { Text = "Body" } };
        Enable(popup);
        var window = new Window { Width = 400, Height = 240, Content = anchor };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            popup.Open(); popup.Close();
            Assert.Null(Host(anchor));
        }
        finally { popup.Close(); window.Close(); Configure(false); }
    }

    [AvaloniaFact]
    public void MenuSubmenuAndKeyboardSelectionPreserveNativeClick()
    {
        Configure();
        int clicks = 0;
        var leaf = new MenuItem { Header = "Choose" };
        leaf.Click += (_, _) => clicks++;
        var parent = new MenuItem { Header = "Options", Items = { leaf } };
        Enable(parent); Enable(leaf);
        var menu = new Menu { Items = { parent } };
        var window = new Window { Width = 400, Height = 240, Content = menu };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            parent.IsSubMenuOpen = true;
            SettingsSidebarResizeTests.Flush(window);
            Assert.True(parent.IsSubMenuOpen);
            Assert.Equal("shupa", Host(parent)?.LastWord);
            Clear(parent);
            parent.IsSubMenuOpen = false;
            Assert.Equal("pachin", Host(parent)?.LastWord);
            Clear(parent);
            parent.IsSubMenuOpen = true;
            SettingsSidebarResizeTests.Flush(window);
            Clear(parent);
            Clear(leaf);
            leaf.Focus();
            TopLevel.GetTopLevel(leaf)!.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Assert.Equal(1, clicks);
            Assert.False(parent.IsSubMenuOpen);
            Assert.Equal("pachin", Host(parent)?.LastWord);
        }
        finally { window.Close(); Configure(false); }
    }

    [AvaloniaFact]
    public void DialogUsesActualShowDialogAndCloseNotBusinessCompletion()
    {
        Configure();
        var anchor = new Border();
        var owner = new Window { Width = 400, Height = 240, Content = anchor };
        var dialog = new Window { Width = 200, Height = 120 };
        Enable(dialog);
        try
        {
            owner.Show(); SettingsSidebarResizeTests.Flush(owner);
            var result = dialog.ShowDialog<bool>(owner);
            SettingsSidebarResizeTests.Flush(dialog);
            Assert.False(result.IsCompleted);
            Assert.Equal("zudon", Host(anchor)?.LastWord);
            Clear(anchor);
            dialog.Close(false);
            Assert.True(result.IsCompletedSuccessfully);
            Assert.Equal("shu", Host(anchor)?.LastWord);
        }
        finally { dialog.Close(); owner.Close(); Configure(false); }
    }

    [AvaloniaFact]
    public void TooltipShowIsKachiAndHideIsSilent()
    {
        Configure();
        var anchor = new Button { Content = "Help" };
        ToolTip.SetTip(anchor, "Hint");
        Enable(anchor);
        var window = new Window { Width = 400, Height = 240, Content = anchor };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            ToolTip.SetIsOpen(anchor, true);
            Assert.True(ToolTip.GetIsOpen(anchor));
            Assert.Equal("kachi", Host(anchor)?.LastWord);
            Clear(anchor);
            ToolTip.SetIsOpen(anchor, false);
            Assert.Null(Host(anchor));
        }
        finally { ToolTip.SetIsOpen(anchor, false); window.Close(); Configure(false); }
    }

    [AvaloniaFact]
    public void NotificationAppearsAndClosesWithoutClaimingSuccess()
    {
        Configure();
        var card = new NotificationCard { Content = new TextBlock { Text = "Error notification" }, NotificationType = NotificationType.Error };
        Enable(card);
        var window = new Window { Width = 400, Height = 240, Content = card };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            Assert.Equal("zuza", Host(card)?.LastWord);
            Clear(card);
            card.Close();
            Assert.True(card.IsClosing);
            Assert.Equal("fuwa", Host(card)?.LastWord);
        }
        finally { window.Close(); Configure(false); }
    }

    [AvaloniaFact]
    public void TooltipPresenterUsesTooltipVocabularyWithoutOptingInOwner()
    {
        Configure();
        var anchor = new Button { Content = "Help" };
        var tip = new ToolTip { Content = "Hint" };
        Enable(tip);
        ToolTip.SetTip(anchor, tip);
        var window = new Window { Width = 400, Height = 240, Content = anchor };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            ToolTip.SetIsOpen(anchor, true);
            SettingsSidebarResizeTests.Flush(window);
            Assert.Equal("kachi", Host(anchor)?.LastWord);
            Clear(anchor);
            ToolTip.SetIsOpen(anchor, false);
            Assert.Null(Host(anchor));
        }
        finally { ToolTip.SetIsOpen(anchor, false); window.Close(); Configure(false); }
    }

    [AvaloniaFact]
    public void FlyoutDisabledWhileOpenUnsubscribesImmediately()
    {
        Configure();
        var anchor = new Button();
        var flyout = new ObservedFlyout { Content = new TextBlock { Text = "Body" } };
        var window = new Window { Width = 400, Height = 240, Content = anchor };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            flyout.ShowAt(anchor); SettingsSidebarResizeTests.Flush(window);
            Assert.Equal("zudon", Host(anchor)?.LastWord);
            Enable(flyout.Presenter!, false);
            Clear(anchor);
            flyout.Hide();
            Assert.Null(Host(anchor));
        }
        finally { flyout.Hide(); window.Close(); Configure(false); }
    }

    [AvaloniaFact]
    public void ComboDisableDetachReattachHiddenAndDisabledRemainSilent()
    {
        Configure();
        var combo = new ComboBox { ItemsSource = new[] { "A", "B" }, SelectedIndex = 0 };
        Enable(combo);
        var window = new Window { Width = 400, Height = 240, Content = combo };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            Enable(combo, false);
            combo.SelectedIndex = 1;
            Assert.Null(Host(combo));
            Enable(combo);
            window.Content = null;
            combo.SelectedIndex = 0;
            window.Content = combo; SettingsSidebarResizeTests.Flush(window);
            Assert.Null(Host(combo));
            combo.SelectedIndex = 1;
            Assert.Equal("pachin", Host(combo)?.LastWord);
            Clear(combo);
            combo.IsVisible = false;
            combo.SelectedIndex = 0;
            Assert.Null(Host(combo));
            combo.IsVisible = true;
            combo.IsEnabled = false;
            combo.SelectedIndex = 1;
            Assert.Null(Host(combo));
        }
        finally { window.Close(); Configure(false); }
    }

    [AvaloniaFact]
    public void ComboBoxActuallyOpensSelectsAndClosesWithoutChangingNativeState()
    {
        Configure();
        var combo = new ComboBox { ItemsSource = new[] { "First", "Second" }, SelectedIndex = 0 };
        var window = new Window { Width = 400, Height = 240, Content = combo };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            Enable(combo);
            combo.IsDropDownOpen = true;
            SettingsSidebarResizeTests.Flush(window);
            Assert.True(combo.IsDropDownOpen);
            Assert.Equal("shupa", Host(combo)?.LastWord);
            Clear(combo);
            combo.SelectedIndex = 1;
            Assert.Equal("Second", combo.SelectedItem);
            Assert.Equal("pachin", Host(combo)?.LastWord);
            Clear(combo);
            combo.IsDropDownOpen = false;
            Assert.False(combo.IsDropDownOpen);
            Assert.Equal("pachin", Host(combo)?.LastWord);
            Assert.False(Host(combo)!.IsHitTestVisible);
        }
        finally { window.Close(); Configure(false); }
    }
}
