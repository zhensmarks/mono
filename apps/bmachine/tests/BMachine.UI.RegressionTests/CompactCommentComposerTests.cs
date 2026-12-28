using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class CompactCommentComposerTests
{
    [AvaloniaFact]
    public void CompactComposerPreservesDraftAndKeyboardFocusAcrossResizeAndToggle()
    {
        var editor = new TextBox { Text = "draft remains", Height = 80 };
        var composer = new ScrollViewer { Content = editor };
        var toggle = new Button { Height = 32 };
        var viewport = new Grid { RowDefinitions = new RowDefinitions("*,Auto,Auto") };
        Grid.SetRow(composer, 1);
        Grid.SetRow(toggle, 2);
        viewport.Children.Add(new Border());
        viewport.Children.Add(composer);
        viewport.Children.Add(toggle);
        typeof(CommentWindow).Assembly.GetType("BMachine.UI.Views.CompactCommentComposer")!
            .GetMethod("Attach", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, new object[] { viewport, composer, toggle, editor });
        var window = new Window { Width = 400, Height = 180, Content = viewport };
        void Settle() { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
        void Click() { toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Settle(); }
        window.Show();
        Settle();
        try
        {
            Assert.True(toggle.IsVisible);
            Assert.False(composer.IsVisible);
            Assert.Equal("Write a comment", toggle.Content);
            Click();
            Assert.True(composer.IsVisible);
            Assert.Equal("Hide composer", toggle.Content);
            Assert.True(editor.IsFocused);
            Assert.True(composer.MaxHeight <= viewport.Bounds.Height - 40);
            Click();
            Assert.False(composer.IsVisible);
            Assert.True(toggle.IsFocused);
            window.Height = 360;
            Settle();
            Assert.False(toggle.IsVisible);
            Assert.True(composer.IsVisible);
            Assert.True(editor.IsFocused);
            window.Height = 180;
            Settle();
            Assert.True(composer.IsVisible); // Keep an actively edited draft open.
            Assert.True(editor.IsFocused);
            Assert.Equal("draft remains", editor.Text);
        }
        finally { window.Close(); }
    }

    private static string SourcePath([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;

    [Theory]
    [InlineData("CardDetailPanelHost")]
    [InlineData("CommentWindow")]
    public void BothCommentSurfacesWireTheSharedCompactComposer(string view)
    {
        var root = new DirectoryInfo(Path.GetDirectoryName(SourcePath())!);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "WORKSPACES.md"))) root = root.Parent;
        Assert.NotNull(root);
        var path = Path.Combine(root!.FullName, "apps/bmachine/src/BMachine.UI/Views", view);
        Assert.Contains("CompactCommentComposer.Attach(CommentsViewport, ComposerArea, ComposerToggle, Part_CommentTextBox)", File.ReadAllText(path + ".axaml.cs"));
        var doc = System.Xml.Linq.XDocument.Parse(File.ReadAllText(path + ".axaml"));
        var names = doc.Descendants().SelectMany(e => e.Attributes()).Where(a => a.Name.LocalName == "Name").Select(a => a.Value).ToArray();
        foreach (var name in new[] { "CommentsViewport", "ComposerArea", "ComposerToggle", "Part_CommentTextBox" }) Assert.Contains(name, names);
    }
}
