using BMachine.UI.Services;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Views;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Text.RegularExpressions;

namespace BMachine.UI.Controls;

public partial class FormattedTextBlock : UserControl
{
    private static readonly Regex ImagePattern = new(
        @"(!\[.*?\]\((https?://[^\s]+)\))|((https?://[^\s]+\.(?:png|jpg|jpeg|gif|webp)(?:\?[^\s]*)?))",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static readonly StyledProperty<string> TextProperty =
        AvaloniaProperty.Register<FormattedTextBlock, string>(nameof(Text));

    public string Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    private readonly List<DragText> _selectableBlocks = new();
    private int _selAnchorBlock = -1, _selAnchorOffset;
    private int _selFocusBlock = -1, _selFocusOffset;
    private bool _isSelecting;
    private Point _pointerInViewer;
    private ScrollViewer? _dragViewer;
    private readonly DispatcherTimer _dragScrollTimer = new() { Interval = TimeSpan.FromMilliseconds(35) };

    public FormattedTextBlock()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, OnDocumentPointerPressed, RoutingStrategies.Tunnel, true);
        AddHandler(PointerMovedEvent, OnDocumentPointerMoved, RoutingStrategies.Tunnel, true);
        AddHandler(PointerReleasedEvent, OnDocumentPointerReleased, RoutingStrategies.Tunnel, true);
        AddHandler(KeyDownEvent, OnDocumentKeyDown, RoutingStrategies.Tunnel, true);
        _dragScrollTimer.Tick += (_, _) => TickDragScroll();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty)
            OnTextChanged(change.NewValue as string ?? "");
    }

    private void OnTextChanged(string text)
    {
        var rootPanel = this.FindControl<StackPanel>("RootPanel");
        if (rootPanel == null) return;
        _dragScrollTimer.Stop();
        _isSelecting = false;
        _selAnchorBlock = _selFocusBlock = -1;
        _selectableBlocks.Clear();
        rootPanel.Children.Clear();
        rootPanel.Spacing = 6;
        if (string.IsNullOrEmpty(text)) return;

        foreach (var block in TrelloMarkdown.ParseBlocks(text))
        {
            switch (block.Kind)
            {
                case TrelloBlockKind.Paragraph:
                    rootPanel.Children.Add(CreateContent(block.Content, FontSize));
                    break;
                case TrelloBlockKind.Heading1:
                    AddHeading(rootPanel, block.Content, FontSize * 1.33);
                    break;
                case TrelloBlockKind.Heading2:
                    AddHeading(rootPanel, block.Content, FontSize * 1.17);
                    break;
                case TrelloBlockKind.Heading3:
                    AddHeading(rootPanel, block.Content, FontSize * 1.08);
                    break;
                case TrelloBlockKind.Bullet:
                case TrelloBlockKind.Numbered:
                    rootPanel.Children.Add(CreateListItem(block));
                    break;
                case TrelloBlockKind.Quote:
                    rootPanel.Children.Add(CreateQuote(block.Content));
                    break;
                case TrelloBlockKind.Code:
                    rootPanel.Children.Add(CreateCodeBlock(block.Content));
                    break;
            }
        }
    }

    private void AddHeading(StackPanel panel, string content, double fontSize)
    {
        var heading = CreateTextBlock(content, fontSize, FontWeight.Bold);
        heading.Margin = new Thickness(0, 4, 0, 0);
        panel.Children.Add(heading);
    }

    private Control CreateListItem(TrelloBlock block)
    {
        var row = new Grid { Margin = new Thickness(block.Indent * 18, 0, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition(20, GridUnitType.Pixel));
        row.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));

        var marker = new TextBlock
        {
            Text = block.Marker,
            Foreground = Foreground,
            FontSize = FontSize,
            Opacity = 0.72,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top
        };
        Grid.SetColumn(marker, 0);
        row.Children.Add(marker);

        var content = CreateContent(block.Content, FontSize);
        Grid.SetColumn(content, 1);
        row.Children.Add(content);
        return row;
    }

    private Control CreateQuote(string content)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition(3, GridUnitType.Pixel));
        row.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        var bar = new Border
        {
            Background = FindBrush("SeparatorBrush", Brushes.Gray),
            CornerRadius = new CornerRadius(1.5),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch
        };
        row.Children.Add(bar);
        var text = CreateTextBlock(content, FontSize);
        text.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        return row;
    }

    private Control CreateCodeBlock(string content)
    {
        var border = new Border
        {
            Background = FindBrush("CardBackgroundBrush", SolidColorBrush.Parse("#14FFFFFF")),
            BorderBrush = FindBrush("SeparatorBrush", Brushes.Gray),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(9, 7),
            ClipToBounds = true
        };
        border.Child = CreateTextBlock(content, FontSize, forcePlain: true, monospace: true);
        return border;
    }

    private Control CreateContent(string content, double fontSize, FontWeight weight = FontWeight.Normal)
    {
        var matches = ImagePattern.Matches(content);
        if (matches.Count == 0) return CreateTextBlock(content, fontSize, weight);

        var panel = new StackPanel { Spacing = 4 };
        var lastIndex = 0;
        foreach (Match match in matches)
        {
            if (match.Index > lastIndex)
            {
                var before = content[lastIndex..match.Index].Trim('\n', '\r');
                if (!string.IsNullOrWhiteSpace(before))
                    panel.Children.Add(CreateTextBlock(before, fontSize, weight));
            }
            var imageUrl = match.Groups[1].Success ? match.Groups[2].Value : match.Groups[3].Value;
            if (!string.IsNullOrEmpty(imageUrl)) panel.Children.Add(CreateImageControl(imageUrl));
            lastIndex = match.Index + match.Length;
        }
        if (lastIndex < content.Length)
        {
            var after = content[lastIndex..].Trim('\n', '\r');
            if (!string.IsNullOrWhiteSpace(after))
                panel.Children.Add(CreateTextBlock(after, fontSize, weight));
        }
        return panel.Children.Count == 0 ? CreateTextBlock(content, fontSize, weight) : panel;
    }

    private sealed class DragText : SelectableTextBlock
    {
        public string PlainText { get; set; } = "";
    }

    private static DragText? FindBlock(object? source)
    {
        if (source is DragText block) return block;
        return source is Visual visual ? visual.FindAncestorOfType<DragText>() : null;
    }

    private int HitOffset(DragText block, Point rootPoint)
    {
        if (block.TextLayout == null) return 0;
        var local = this.TranslatePoint(rootPoint, block) ?? new Point(0, 0);
        var x = Math.Clamp(local.X, 0, Math.Max(0, block.Bounds.Width));
        var y = Math.Clamp(local.Y, 0, Math.Max(0, block.Bounds.Height));
        var hit = block.TextLayout.HitTestPoint(new Point(x, y));
        return Math.Clamp(hit.TextPosition + (hit.IsTrailing ? 1 : 0), 0, block.PlainText.Length);
    }

    private (int Block, int Offset) HitDocument(Point rootPoint)
    {
        if (_selectableBlocks.Count == 0) return (0, 0);
        var bestIndex = 0;
        var bestOffset = 0;
        var bestDistance = double.MaxValue;
        for (var i = 0; i < _selectableBlocks.Count; i++)
        {
            var block = _selectableBlocks[i];
            var topLeft = block.TranslatePoint(new Point(0, 0), this);
            if (topLeft == null) continue;
            var top = topLeft.Value.Y;
            var bottom = top + block.Bounds.Height;
            double distance;
            int offset;
            if (rootPoint.Y < top) { distance = top - rootPoint.Y; offset = 0; }
            else if (rootPoint.Y > bottom) { distance = rootPoint.Y - bottom; offset = block.PlainText.Length; }
            else { distance = 0; offset = HitOffset(block, rootPoint); }
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestIndex = i;
                bestOffset = offset;
            }
        }
        return (bestIndex, bestOffset);
    }

    private void ApplySelection()
    {
        if (_selAnchorBlock < 0 || _selFocusBlock < 0) return;
        var startBlock = _selAnchorBlock;
        var startOffset = _selAnchorOffset;
        var endBlock = _selFocusBlock;
        var endOffset = _selFocusOffset;
        if (startBlock > endBlock || (startBlock == endBlock && startOffset > endOffset))
        {
            (startBlock, endBlock) = (endBlock, startBlock);
            (startOffset, endOffset) = (endOffset, startOffset);
        }
        for (var i = 0; i < _selectableBlocks.Count; i++)
        {
            var block = _selectableBlocks[i];
            var length = block.PlainText.Length;
            int start = 0, end = 0;
            if (i == startBlock && i == endBlock)
            {
                start = Math.Min(startOffset, endOffset);
                end = Math.Max(startOffset, endOffset);
            }
            else if (i == startBlock) { start = startOffset; end = length; }
            else if (i == endBlock) { start = 0; end = endOffset; }
            else if (i > startBlock && i < endBlock) { start = 0; end = length; }
            start = Math.Clamp(start, 0, length);
            end = Math.Clamp(end, 0, length);
            if (end > start)
            {
                block.SelectionStart = start;
                block.SelectionEnd = end;
            }
            else
            {
                block.ClearSelection();
            }
        }
    }

    private void OnDocumentPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var block = FindBlock(e.Source);
        if (block == null) return;
        var index = _selectableBlocks.IndexOf(block);
        if (index < 0) return;
        var offset = HitOffset(block, e.GetPosition(this));
        _selAnchorBlock = _selFocusBlock = index;
        _selAnchorOffset = _selFocusOffset = offset;
        _isSelecting = true;
        _dragViewer = this.FindAncestorOfType<ScrollViewer>();
        if (_dragViewer != null) _pointerInViewer = e.GetPosition(_dragViewer);
        block.Focus();
        e.Pointer.Capture(this);
        ApplySelection();
        e.Handled = true;
    }

    private void UpdateDrag(Point rootPoint)
    {
        var hit = HitDocument(rootPoint);
        if (hit.Block != _selFocusBlock || hit.Offset != _selFocusOffset)
        {
            _selFocusBlock = hit.Block;
            _selFocusOffset = hit.Offset;
            ApplySelection();
        }
    }

    private void OnDocumentPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isSelecting) return;
        UpdateDrag(e.GetPosition(this));
        if (_dragViewer != null)
        {
            _pointerInViewer = e.GetPosition(_dragViewer);
            if (_pointerInViewer.Y <= 24 || _pointerInViewer.Y >= _dragViewer.Bounds.Height - 24)
                _dragScrollTimer.Start();
            else
                _dragScrollTimer.Stop();
        }
        e.Handled = true;
    }

    private void TickDragScroll()
    {
        if (!_isSelecting || _dragViewer == null) { _dragScrollTimer.Stop(); return; }
        var delta = _pointerInViewer.Y <= 24 ? -12 : 12;
        var oldOffset = _dragViewer.Offset.Y;
        _dragViewer.Offset = _dragViewer.Offset.WithY(oldOffset + delta);
        if (Math.Abs(_dragViewer.Offset.Y - oldOffset) < 0.5) { _dragScrollTimer.Stop(); return; }
        var rootPoint = _dragViewer.TranslatePoint(_pointerInViewer, this);
        if (rootPoint != null) UpdateDrag(rootPoint.Value);
    }

    private void OnDocumentPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isSelecting) return;
        _isSelecting = false;
        _dragScrollTimer.Stop();
        if (e.Pointer.Captured == this) e.Pointer.Capture(null);
        e.Handled = true;
    }

    private string GetSelectedText()
    {
        if (_selAnchorBlock < 0 || _selFocusBlock < 0) return "";
        var startBlock = _selAnchorBlock;
        var startOffset = _selAnchorOffset;
        var endBlock = _selFocusBlock;
        var endOffset = _selFocusOffset;
        if (startBlock > endBlock || (startBlock == endBlock && startOffset > endOffset))
        {
            (startBlock, endBlock) = (endBlock, startBlock);
            (startOffset, endOffset) = (endOffset, startOffset);
        }
        var parts = new List<string>();
        for (var i = startBlock; i <= endBlock && i < _selectableBlocks.Count; i++)
        {
            var text = _selectableBlocks[i].PlainText;
            var start = i == startBlock ? Math.Clamp(startOffset, 0, text.Length) : 0;
            var end = i == endBlock ? Math.Clamp(endOffset, 0, text.Length) : text.Length;
            if (end > start) parts.Add(text[start..end]);
        }
        return string.Join("\n", parts);
    }

    private async void OnDocumentKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.A && e.KeyModifiers == KeyModifiers.Control && _selectableBlocks.Count > 0)
        {
            _selAnchorBlock = 0;
            _selAnchorOffset = 0;
            _selFocusBlock = _selectableBlocks.Count - 1;
            _selFocusOffset = _selectableBlocks[^1].PlainText.Length;
            ApplySelection();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.C && e.KeyModifiers == KeyModifiers.Control)
        {
            var selected = GetSelectedText();
            if (selected.Length == 0) return;
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.Clipboard != null) await topLevel.Clipboard.SetTextAsync(selected);
            e.Handled = true;
        }
    }

    private IBrush FindBrush(string key, IBrush fallback) => this.FindResource(key) is IBrush brush ? brush : fallback;

    private SelectableTextBlock CreateTextBlock(string text, double fontSize, FontWeight weight = FontWeight.Normal,
        bool forcePlain = false, bool monospace = false)
    {
        var tb = new DragText
        {
            TextWrapping = TextWrapping.Wrap,
            Background = Brushes.Transparent,
            Focusable = true,
            Foreground = this.Foreground,
            FontSize = fontSize,
            FontWeight = weight,
            FontFamily = monospace ? AppFonts.Mono : FontFamily.Default,
            SelectionBrush = FindBrush("AccentColorBrush", Brushes.DodgerBlue),
            SelectionForegroundBrush = null
        };
        if (forcePlain)
        {
            tb.Text = text;
            tb.PlainText = text;
            _selectableBlocks.Add(tb);
            return tb;
        }

        var segments = TrelloMarkdown.ParseInline(text);
        if (segments.Count == 1 && segments[0].Kind == TrelloInlineKind.Plain)
        {
            tb.Text = segments[0].Text;
            tb.PlainText = segments[0].Text;
            _selectableBlocks.Add(tb);
            return tb;
        }

        foreach (var segment in segments)
        {
            var run = new Run { Text = segment.Text };
            switch (segment.Kind)
            {
                case TrelloInlineKind.Bold:
                    run.FontWeight = FontWeight.Bold;
                    break;
                case TrelloInlineKind.Italic:
                    run.FontStyle = FontStyle.Italic;
                    break;
                case TrelloInlineKind.BoldItalic:
                    run.FontWeight = FontWeight.Bold;
                    run.FontStyle = FontStyle.Italic;
                    break;
                case TrelloInlineKind.Strike:
                    run.TextDecorations = TextDecorations.Strikethrough;
                    break;
                case TrelloInlineKind.Code:
                    run.FontFamily = AppFonts.Mono;
                    run.Background = SolidColorBrush.Parse("#20FFFFFF");
                    break;
                case TrelloInlineKind.Link:
                case TrelloInlineKind.Mention:
                    run.Foreground = FindBrush("AccentColorBrush", Brushes.DodgerBlue);
                    if (segment.Kind == TrelloInlineKind.Link) run.TextDecorations = TextDecorations.Underline;
                    break;
            }
            tb.Inlines!.Add(run);
        }
        tb.PlainText = string.Concat(segments.Select(segment => segment.Text));
        _selectableBlocks.Add(tb);
        return tb;
    }

    private Control CreateImageControl(string url)
    {
        var border = new Border
        {
            CornerRadius = new CornerRadius(8),
            ClipToBounds = true,
            Margin = new Thickness(0, 5, 0, 5),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            MaxHeight = 300,
            MaxWidth = 400,
            Background = SolidColorBrush.Parse("#1AFFFFFF")
        };

        var img = new Image
        {
            Stretch = Stretch.Uniform,
            Cursor = new Cursor(StandardCursorType.Hand)
        };

        var btn = new Button
        {
            Content = img,
            Background = Brushes.Transparent,
            Padding = new Thickness(0),
            BorderThickness = new Thickness(0),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch
        };

        btn.Click += (s, e) =>
        {
            var lightbox = new ImageLightboxWindow(url);
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel is Window win)
            {
                lightbox.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                lightbox.Show(win);
            }
            else
            {
                lightbox.Show();
            }
        };

        border.Child = btn;
        _ = DownloadAndSetImageAsync(url, img);
        return border;
    }

    private async System.Threading.Tasks.Task DownloadAndSetImageAsync(string url, Image imgControl)
    {
        try
        {
            var bytes = await TrelloRequestSecurity.DownloadMediaAsync(url);
            if (bytes is null) return;

            Dispatcher.UIThread.Post(() =>
            {
                using var stream = new System.IO.MemoryStream(bytes);
                try
                {
                    stream.Position = 0;
                    imgControl.Source = new Avalonia.Media.Imaging.Bitmap(stream);
                }
                catch (Exception ex)
                { BMachine.Core.Diagnostics.FailureDiagnostics.TryWrite("WARNING", "FormattedTextBlock", "DownloadAndSetImageAsync", ex);
                    System.Diagnostics.Debug.WriteLine($"[FormattedTextBlock] Bitmap decode failed: {ex.GetType().Name}");
                }
            });
        }
        catch (Exception ex)
        { BMachine.Core.Diagnostics.FailureDiagnostics.TryWrite("WARNING", "FormattedTextBlock", "DownloadAndSetImageAsync", ex);
            System.Diagnostics.Debug.WriteLine($"[FormattedTextBlock] Image download failed: {ex.GetType().Name}");
        }
    }
}
