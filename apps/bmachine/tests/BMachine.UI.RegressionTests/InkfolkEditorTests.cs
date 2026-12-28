using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using ImageMagick;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class InkfolkEditorTests
{
    [AvaloniaFact]
    public void SixStylesUseDeterministicInkfolkArtworkAndPreserveRealTraitOptions()
    {
        var engine = new InkfolkPortraitService();
        Assert.Equal(new[] { "folk", "ink", "studio", "clay", "doodle", "pop" }, engine.Styles.Keys);
        Assert.Equal(new[] { "studio", "clay", "doodle" }, engine.Styles.Where(s => s.Value.Options.ContainsKey("outfit")).Select(s => s.Key));
        foreach (var style in engine.Styles.Keys)
        {
            var recipe = new PortraitRecipe("Abeng", style, new());
            var svg = engine.RenderSvg(recipe, 128);
            Assert.Equal(svg, engine.RenderSvg(recipe, 128));
            Assert.NotEqual(svg, engine.RenderSvg(recipe with { Seed = "Nora" }, 128));
            using var png = new MagickImage(engine.RenderPng(recipe, 128));
            Assert.Equal(128u, png.Width);
            Assert.Equal(128u, png.Height);
            var colors = png.Histogram();
            Assert.True(colors.Count > 20, $"{style} raster lacks portrait details: {colors.Count} colors");
        }
        var plain = new PortraitRecipe("Nora", "studio", new());
        var outfit = plain with { Traits = new() { ["outfit"] = "jacket" }, Background = "#112233" };
        Assert.NotEqual(engine.RenderSvg(plain, 128), engine.RenderSvg(outfit, 128));
        var styled = engine.RenderSvg(outfit, 128);
        Assert.Contains("#112233", styled);
        Assert.ThrowsAny<Exception>(() => engine.RenderSvg(plain with { Traits = new() { ["outfit"] = "unsupported" } }, 128));
    }

    [AvaloniaFact]
    public void GeneratedAvatarReopensItsOwnRecipeWithoutTouchingLegacySource()
    {
        var baseFolder = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT") ?? System.AppContext.BaseDirectory;
        var folder = Path.Combine(baseFolder, "inkfolk-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var engine = new InkfolkPortraitService();
            var recipe = new PortraitRecipe("Abeng", "clay", new() { ["outfit"] = "hoodie" }, "transparent");
            var png = engine.RenderPng(recipe, 128);
            var source = InkfolkPortraitService.Save(recipe, png, folder);
            Assert.Equal(png, File.ReadAllBytes(source[7..]));
            var restored = Assert.IsType<PortraitRecipe>(InkfolkPortraitService.ReadSaved(source, folder));
            Assert.Equal(recipe.Seed, restored.Seed);
            Assert.Equal(recipe.Style, restored.Style);
            Assert.Equal(recipe.Traits["outfit"], restored.Traits["outfit"]);
            Assert.Equal(recipe.Background, restored.Background);
            Assert.Null(InkfolkPortraitService.ReadSaved("preset:avatar_ink.png", folder));
            Assert.Null(InkfolkPortraitService.ReadSaved(source, folder + "-different"));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task EditorCancelAndAliasOnlyDoNotWriteAvatarThenStudioSaveReopens()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "profile-editor-test-" + Guid.NewGuid().ToString("N"));
        var owner = new Avalonia.Controls.Window();
        owner.Show();
        BMachine.UI.Views.InkfolkProfileWindow Open()
        {
            var editor = new BMachine.UI.Views.InkfolkProfileWindow();
            editor.Configure("ABENG EDITOR", "Abeng", "preset:avatar_ink.png", avatarFolder: folder);
            return editor;
        }
        static void Click(Avalonia.Controls.Button button) => button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        try
        {
            var editor = Open();
            var canceled = editor.ShowDialog<BMachine.UI.Views.ProfileEditorResult?>(owner);
            editor.FindControl<Avalonia.Controls.TextBox>("AliasBox")!.Text = "Draft";
            editor.Close();
            Assert.Null(await canceled);
            Assert.False(Directory.Exists(folder));

            editor = Open();
            var aliasOnly = editor.ShowDialog<BMachine.UI.Views.ProfileEditorResult?>(owner);
            editor.FindControl<Avalonia.Controls.TextBox>("AliasBox")!.Text = "Alias saja";
            Click(editor.FindControl<Avalonia.Controls.Button>("CommitButton")!);
            var aliasResult = Assert.IsType<BMachine.UI.Views.ProfileEditorResult>(await aliasOnly);
            Assert.Equal("Alias saja", aliasResult.Alias);
            Assert.Null(aliasResult.AvatarSource);
            Assert.False(Directory.Exists(folder));

            editor = Open();
            var saved = editor.ShowDialog<BMachine.UI.Views.ProfileEditorResult?>(owner);
            var styles = editor.FindControl<Avalonia.Controls.WrapPanel>("StylePicker")!;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (styles.Children.Count < 6) await Task.Delay(25, timeout.Token);
            Click((Avalonia.Controls.Button)styles.Children[2]);
            editor.FindControl<Avalonia.Controls.TextBox>("SeedBox")!.Text = "Nora";
            Click(editor.FindControl<Avalonia.Controls.Button>("CommitButton")!);
            var result = Assert.IsType<BMachine.UI.Views.ProfileEditorResult>(await saved.WaitAsync(timeout.Token));
            var recipe = Assert.IsType<PortraitRecipe>(InkfolkPortraitService.ReadSaved(result.AvatarSource, folder));
            Assert.Equal("studio", recipe.Style);
            Assert.Equal("Nora", recipe.Seed);
            Assert.Equal("Abeng", result.Alias);
        }
        finally { owner.Close(); if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task StyleChangesPreserveCompatibleChoicesAndRestoreStyleSpecificCustomization()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "style-draft-test-" + Guid.NewGuid().ToString("N"));
        var owner = new Window();
        owner.Show();
        var editor = new BMachine.UI.Views.InkfolkProfileWindow();
        try
        {
            editor.Configure("ABENG EDITOR", "Abeng", "preset:avatar_ink.png", avatarFolder: folder);
            var resultTask = editor.ShowDialog<BMachine.UI.Views.ProfileEditorResult?>(owner);
            var styles = editor.FindControl<WrapPanel>("StylePicker")!;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            while (styles.Children.Count < 6) await Task.Delay(25, timeout.Token);
            void Style(int index) => Click((Button)styles.Children[index]);
            ComboBox Trait(string label) => editor.FindControl<WrapPanel>("TraitsPanel")!.Children
                .Cast<StackPanel>().Single(p => ((TextBlock)p.Children[0]).Text == label).Children.OfType<ComboBox>().Single();
            void Choose(string label, string value) => Trait(label).SelectedItem = value;
            Style(2); // studio
            Choose("Rambut", "bob");
            Choose("Baju", "jacket");
            Choose("Ekspresi", "smirk");
            Choose("Kacamata", "cat");
            editor.FindControl<TextBox>("BackgroundBox")!.Text = "#112233";
            Style(3); // clay: bob is compatible, jacket/cat/smirk are not
            Assert.Equal("bob", Trait("Rambut").SelectedItem);
            Assert.Equal("Otomatis", Trait("Baju").SelectedItem);
            Assert.Equal("Otomatis", Trait("Ekspresi").SelectedItem);
            Assert.Equal("#112233", editor.FindControl<TextBox>("BackgroundBox")!.Text);
            Choose("Baju", "hoodie");
            Choose("Rambut", "swirl");
            editor.FindControl<TextBox>("SeedBox")!.Text = "Nora";
            Style(2);
            Assert.Equal("bob", Trait("Rambut").SelectedItem);
            Assert.Equal("jacket", Trait("Baju").SelectedItem);
            Assert.Equal("smirk", Trait("Ekspresi").SelectedItem);
            Assert.Equal("cat", Trait("Kacamata").SelectedItem);
            Style(3);
            Assert.Equal("swirl", Trait("Rambut").SelectedItem);
            Assert.Equal("hoodie", Trait("Baju").SelectedItem);
            Assert.Equal("Nora", editor.FindControl<TextBox>("SeedBox")!.Text);
            Click(editor.FindControl<Button>("CommitButton")!);
            var result = Assert.IsType<BMachine.UI.Views.ProfileEditorResult>(await resultTask.WaitAsync(timeout.Token));
            var recipe = Assert.IsType<PortraitRecipe>(InkfolkPortraitService.ReadSaved(result.AvatarSource, folder));
            Assert.Equal("clay", recipe.Style);
            Assert.Equal("#112233", recipe.Background);
            Assert.Equal("hoodie", recipe.Traits["outfit"]);
            Assert.DoesNotContain("glasses", recipe.Traits.Keys);

            editor = new BMachine.UI.Views.InkfolkProfileWindow();
            editor.Configure("ABENG EDITOR", result.Alias, result.AvatarSource, avatarFolder: folder);
            editor.Show(owner);
            styles = editor.FindControl<WrapPanel>("StylePicker")!;
            while (styles.Children.Count < 6) await Task.Delay(25, timeout.Token);
            Assert.Equal("swirl", Trait("Rambut").SelectedItem);
            Style(2);
            Assert.Equal("jacket", Trait("Baju").SelectedItem);
            Assert.Equal("cat", Trait("Kacamata").SelectedItem);
            Assert.Equal("#112233", editor.FindControl<TextBox>("BackgroundBox")!.Text);
            Choose("Rambut", "Otomatis");
            Style(3);
            Click(editor.FindControl<Button>("ResetButton")!);
            Assert.Equal("Otomatis", Trait("Baju").SelectedItem);
            Assert.True(string.IsNullOrEmpty(editor.FindControl<TextBox>("BackgroundBox")!.Text));
            Style(2);
            Assert.Equal("Otomatis", Trait("Rambut").SelectedItem);
            Assert.Equal("jacket", Trait("Baju").SelectedItem);
            Style(3);
            Assert.Equal("Otomatis", Trait("Baju").SelectedItem);
        }
        finally { editor.Close(); owner.Close(); if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    private static void Click(Button button) => button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    [AvaloniaFact]
    public void AliasChangesDisplayNameButNotWorkingIdentity()
    {
        var dashboard = (DashboardViewModel)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        dashboard.UserName = "ABENG EDITOR";
        Assert.Equal("ABENG EDITOR", dashboard.ProfileDisplayName);
        dashboard.ProfileAlias = " Abeng ";
        Assert.Equal("Abeng", dashboard.ProfileDisplayName);
        Assert.Equal("ABENG EDITOR", dashboard.UserName);
        dashboard.ProfileAlias = " ";
        Assert.Equal("ABENG EDITOR", dashboard.ProfileDisplayName);
    }
}
