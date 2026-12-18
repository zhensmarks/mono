using BMachine.UI.Controls;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class TrelloMarkdownTests
{
    [Fact]
    public void NumberedAndBulletListsKeepMarkersOutsideSelectableContent()
    {
        var blocks = TrelloMarkdown.ParseBlocks("1. NO 1 MASIH ADA BG\n2. NO 2 RAPIHKAN\n- bullet satu\n- bullet dua");

        Assert.Collection(blocks,
            b => { Assert.Equal(TrelloBlockKind.Numbered, b.Kind); Assert.Equal("1.", b.Marker); Assert.Equal("NO 1 MASIH ADA BG", b.Content); },
            b => { Assert.Equal(TrelloBlockKind.Numbered, b.Kind); Assert.Equal("2.", b.Marker); Assert.Equal("NO 2 RAPIHKAN", b.Content); },
            b => { Assert.Equal(TrelloBlockKind.Bullet, b.Kind); Assert.Equal("•", b.Marker); Assert.Equal("bullet satu", b.Content); },
            b => { Assert.Equal(TrelloBlockKind.Bullet, b.Kind); Assert.Equal("•", b.Marker); Assert.Equal("bullet dua", b.Content); });
    }

    [Fact]
    public void HeadingsQuoteCodeAndInlineStylesMatchTrelloMarkdown()
    {
        var blocks = TrelloMarkdown.ParseBlocks("# REVISI\n## MEDALI\n> kutipan\n```\nkode\n```\nTeks **tebal** *miring* `kode` [link](https://example.com)");

        Assert.Equal(TrelloBlockKind.Heading1, blocks[0].Kind);
        Assert.Equal("REVISI", blocks[0].Content);
        Assert.Equal(TrelloBlockKind.Heading2, blocks[1].Kind);
        Assert.Equal(TrelloBlockKind.Quote, blocks[2].Kind);
        Assert.Equal(TrelloBlockKind.Code, blocks[3].Kind);

        var inline = TrelloMarkdown.ParseInline(blocks[4].Content);
        Assert.Contains(inline, s => s.Kind == TrelloInlineKind.Bold && s.Text == "tebal");
        Assert.Contains(inline, s => s.Kind == TrelloInlineKind.Italic && s.Text == "miring");
        Assert.Contains(inline, s => s.Kind == TrelloInlineKind.Code && s.Text == "kode");
        Assert.Contains(inline, s => s.Kind == TrelloInlineKind.Link && s.Text == "link" && s.Url == "https://example.com");
    }

    [Fact]
    public void ParagraphsKeepSingleNewlinesLikeTrello()
    {
        var blocks = TrelloMarkdown.ParseBlocks("baris satu\nbaris dua\n\nparagraf kedua");
        Assert.Equal(2, blocks.Count);
        Assert.Equal("baris satu\nbaris dua", blocks[0].Content);
        Assert.Equal("paragraf kedua", blocks[1].Content);
    }
}

public class FormattedTextBlockSelectionTests
{
    [Avalonia.Headless.XUnit.AvaloniaFact]
    public void DraggingAcrossListItemsSelectsMultipleLinesWithoutMarkers()
    {
        var control = new BMachine.UI.Controls.FormattedTextBlock
        {
            Text = "1. alpha satu\n2. beta dua\n3. gamma tiga",
            FontSize = 14,
            Foreground = Avalonia.Media.Brushes.White,
            Width = 320
        };
        var window = new Avalonia.Controls.Window { Content = control, Width = 360, Height = 300 };
        try
        {
            window.Show();
            window.UpdateLayout();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var blocks = control.GetVisualDescendants().OfType<Avalonia.Controls.SelectableTextBlock>().ToList();
            Assert.Equal(3, blocks.Count);
            var p1 = blocks[0].TranslatePoint(new Avalonia.Point(2, blocks[0].Bounds.Height / 2), window)!.Value;
            var p3 = blocks[2].TranslatePoint(new Avalonia.Point(blocks[2].Bounds.Width - 2, blocks[2].Bounds.Height / 2), window)!.Value;
            window.MouseDown(p1, Avalonia.Input.MouseButton.Left);
            window.MouseMove(p3, Avalonia.Input.RawInputModifiers.LeftMouseButton);
            window.MouseUp(p3, Avalonia.Input.MouseButton.Left);
            Assert.NotEmpty(blocks[0].SelectedText);
            Assert.NotEmpty(blocks[1].SelectedText);
            Assert.NotEmpty(blocks[2].SelectedText);
            Assert.DoesNotContain("1.", blocks[0].SelectedText);
        }
        finally { window.Close(); }
    }
}
