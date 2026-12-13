using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using StegoRevealer.Common;

namespace StegoRevealer.UI.Components;

public enum HugeTextSanitizationMode
{
    None,
    Safe,
    Aggressive
}

public static class HugeTextBoxDiagnosticsSettings
{
    public static bool Enabled { get; set; }
}

public partial class HugeTextBox : UserControl
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<HugeTextBox, string?>(
            nameof(Text),
            string.Empty,
            defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<string?> PlaceholderTextProperty =
        AvaloniaProperty.Register<HugeTextBox, string?>(nameof(PlaceholderText), string.Empty);

    public static readonly StyledProperty<bool> IsReadOnlyProperty =
        AvaloniaProperty.Register<HugeTextBox, bool>(nameof(IsReadOnly), true);

    public static readonly StyledProperty<TextWrapping> TextWrappingProperty =
        AvaloniaProperty.Register<HugeTextBox, TextWrapping>(nameof(TextWrapping), TextWrapping.NoWrap);

    public static readonly StyledProperty<ScrollBarVisibility> HorizontalScrollBarVisibilityProperty =
        AvaloniaProperty.Register<HugeTextBox, ScrollBarVisibility>(
            nameof(HorizontalScrollBarVisibility),
            ScrollBarVisibility.Auto);

    public static readonly StyledProperty<ScrollBarVisibility> VerticalScrollBarVisibilityProperty =
        AvaloniaProperty.Register<HugeTextBox, ScrollBarVisibility>(
            nameof(VerticalScrollBarVisibility),
            ScrollBarVisibility.Auto);

    public static readonly StyledProperty<HugeTextSanitizationMode> SanitizationModeProperty =
        AvaloniaProperty.Register<HugeTextBox, HugeTextSanitizationMode>(
            nameof(SanitizationMode),
            HugeTextSanitizationMode.Safe);

    public static readonly StyledProperty<char> ReplacementCharacterProperty =
        AvaloniaProperty.Register<HugeTextBox, char>(nameof(ReplacementCharacter), '\uFFFD');

    public static readonly StyledProperty<bool> ShowLineNumbersProperty =
        AvaloniaProperty.Register<HugeTextBox, bool>(nameof(ShowLineNumbers), false);

    public static readonly StyledProperty<bool> ShowFocusAdornerProperty =
        AvaloniaProperty.Register<HugeTextBox, bool>(nameof(ShowFocusAdorner), false);

    public static readonly StyledProperty<IBrush?> FocusAdornerBrushProperty =
        AvaloniaProperty.Register<HugeTextBox, IBrush?>(nameof(FocusAdornerBrush));

    public static readonly StyledProperty<IBrush?> ContentBackgroundProperty =
        AvaloniaProperty.Register<HugeTextBox, IBrush?>(nameof(ContentBackground));

    public static readonly StyledProperty<bool> ChunkLongLinesForRenderingProperty =
        AvaloniaProperty.Register<HugeTextBox, bool>(nameof(ChunkLongLinesForRendering), true);

    public static readonly StyledProperty<int> MaxDisplayLogicalLineLengthProperty =
        AvaloniaProperty.Register<HugeTextBox, int>(nameof(MaxDisplayLogicalLineLength), 2048);

    public static readonly StyledProperty<bool> ReflowSyntheticWrapOnResizeProperty =
        AvaloniaProperty.Register<HugeTextBox, bool>(nameof(ReflowSyntheticWrapOnResize), true);

    private readonly Border _outerBorder;
    private readonly Border _contentBorder;
    private readonly HugeTextSurface _surface;
    private readonly TextBlock _placeholder;
    private readonly ScrollBar _verticalScrollBar;
    private readonly ScrollBar _horizontalScrollBar;
    private readonly Border _scrollCorner;
    private readonly DispatcherTimer _caretTimer;
    private readonly DispatcherTimer _dragTimer;
    private bool _ready;
    private bool _dragging;
    private bool _showCaret;
    private IPointer? _capturedPointer;
    private Point _dragPoint;
    private int _caretOffset;
    private int _anchorOffset;
    private CaretStop? _caretStop;
    private double? _preferredCaretX;

    public HugeTextBox()
    {
        InitializeComponent();
        _outerBorder = this.FindControl<Border>("PART_OuterBorder")!;
        _contentBorder = this.FindControl<Border>("PART_ContentBorder")!;
        _surface = this.FindControl<HugeTextSurface>("PART_Surface")!;
        _placeholder = this.FindControl<TextBlock>("PART_Placeholder")!;
        _verticalScrollBar = this.FindControl<ScrollBar>("PART_VerticalScrollBar")!;
        _horizontalScrollBar = this.FindControl<ScrollBar>("PART_HorizontalScrollBar")!;
        _scrollCorner = this.FindControl<Border>("PART_ScrollCorner")!;
        _surface.Owner = this;
        _surface.Cursor = new Cursor(StandardCursorType.Ibeam);
        _contentBorder.Cursor = _surface.Cursor;

        _caretTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(530) };
        _caretTimer.Tick += (_, _) =>
        {
            _showCaret = !_showCaret;
            _surface.InvalidateVisual();
        };
        _dragTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        _dragTimer.Tick += (_, _) => ScrollWhileSelecting();

        // Событие колеса проходит через дерево дважды. Обрабатываем его только при всплытии.
        _contentBorder.PointerWheelChanged += OnWheel;
        _contentBorder.PointerPressed += OnPointerPressed;
        _contentBorder.PointerMoved += OnPointerMoved;
        _contentBorder.PointerReleased += OnPointerReleased;
        _surface.PointerCaptureLost += (_, _) => StopSelecting();
        _surface.GotFocus += (_, _) => RestartCaret();
        _surface.LostFocus += (_, _) =>
        {
            _caretTimer.Stop();
            StopSelecting();
            _surface.InvalidateVisual();
        };
        _surface.KeyDown += OnKeyDown;
        _surface.TextInput += (_, e) =>
        {
            if (IsReadOnly || string.IsNullOrEmpty(e.Text))
                return;
            ReplaceSelection(e.Text);
            e.Handled = true;
        };
        _surface.SizeChanged += (_, _) => UpdateViewport();
        _verticalScrollBar.ValueChanged += (_, _) =>
        {
            if (!_updatingBars)
                SetScroll(_horizontalOffset, _verticalScrollBar.Value);
        };
        _horizontalScrollBar.ValueChanged += (_, _) =>
        {
            if (!_updatingBars)
                SetScroll(_horizontalScrollBar.Value, _verticalOffset);
        };

        _ready = true;
        UpdateAppearance();
        LoadDocument(Text ?? string.Empty, resetSelection: true);
    }

    public event EventHandler? TextChanged;
    public event EventHandler? CaretIndexChanged;

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public string? PlaceholderText
    {
        get => GetValue(PlaceholderTextProperty);
        set => SetValue(PlaceholderTextProperty, value);
    }

    public bool IsReadOnly
    {
        get => GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    public TextWrapping TextWrapping
    {
        get => GetValue(TextWrappingProperty);
        set => SetValue(TextWrappingProperty, value);
    }

    public ScrollBarVisibility HorizontalScrollBarVisibility
    {
        get => GetValue(HorizontalScrollBarVisibilityProperty);
        set => SetValue(HorizontalScrollBarVisibilityProperty, value);
    }

    public ScrollBarVisibility VerticalScrollBarVisibility
    {
        get => GetValue(VerticalScrollBarVisibilityProperty);
        set => SetValue(VerticalScrollBarVisibilityProperty, value);
    }

    public HugeTextSanitizationMode SanitizationMode
    {
        get => GetValue(SanitizationModeProperty);
        set => SetValue(SanitizationModeProperty, value);
    }

    public char ReplacementCharacter
    {
        get => GetValue(ReplacementCharacterProperty);
        set => SetValue(ReplacementCharacterProperty, value);
    }

    public bool ShowLineNumbers
    {
        get => GetValue(ShowLineNumbersProperty);
        set => SetValue(ShowLineNumbersProperty, value);
    }

    public bool ShowFocusAdorner
    {
        get => GetValue(ShowFocusAdornerProperty);
        set => SetValue(ShowFocusAdornerProperty, value);
    }

    public IBrush? FocusAdornerBrush
    {
        get => GetValue(FocusAdornerBrushProperty);
        set => SetValue(FocusAdornerBrushProperty, value);
    }

    public IBrush? ContentBackground
    {
        get => GetValue(ContentBackgroundProperty);
        set => SetValue(ContentBackgroundProperty, value);
    }

    public bool ChunkLongLinesForRendering
    {
        get => GetValue(ChunkLongLinesForRenderingProperty);
        set => SetValue(ChunkLongLinesForRenderingProperty, value);
    }

    public int MaxDisplayLogicalLineLength
    {
        get => GetValue(MaxDisplayLogicalLineLengthProperty);
        set => SetValue(MaxDisplayLogicalLineLengthProperty, value);
    }

    public bool ReflowSyntheticWrapOnResize
    {
        get => GetValue(ReflowSyntheticWrapOnResizeProperty);
        set => SetValue(ReflowSyntheticWrapOnResizeProperty, value);
    }

    public int TextLength => _document.Text.Length;

    /// <summary>Число видимых строк во всём документе, с оценкой ещё не размеченных участков.</summary>
    public int LineCount => _heights.Total.Rows;
    public Control InnerEditor => _surface;

    public int CaretIndex
    {
        get => _caretOffset;
        set
        {
            int offset = RoundToCaretBoundary(value);
            SetCaret(offset, SelectionLength == 0 ? offset : _anchorOffset, scroll: true);
        }
    }

    public int SelectionStart
    {
        get => Math.Min(_caretOffset, _anchorOffset);
        set => Select(value, SelectionLength);
    }

    public int SelectionLength
    {
        get => Math.Abs(_caretOffset - _anchorOffset);
        set => Select(SelectionStart, value);
    }

    public string SelectedText
    {
        get => _document.Text.Substring(SelectionStart, SelectionLength);
        set
        {
            if (!IsReadOnly)
                ReplaceSelection(value ?? string.Empty);
        }
    }

    public void Select(int start, int length)
    {
        start = Math.Clamp(start, 0, TextLength);
        length = Math.Clamp(length, 0, TextLength - start);
        int end = start + length;
        start = RoundToCaretBoundary(start);
        end = length == 0 ? start : RoundToCaretBoundary(end, forward: true);
        SetCaret(end, start, scroll: true);
    }

    public void SelectAll() => SetCaret(TextLength, 0, scroll: false);

    public void Clear() => SetCurrentValue(TextProperty, string.Empty);

    public void AppendText(string text)
    {
        if (string.IsNullOrEmpty(text))
            return;
        int previousEnd = TextLength;
        var anchor = CaptureAnchor();
        bool followEnd = _caretOffset == previousEnd && _anchorOffset == previousEnd &&
            _verticalOffset + _viewportHeight + _lineHeight >= _heights.Total.Size;
        int caret = _caretOffset;
        int selectionAnchor = _anchorOffset;
        SetCurrentValue(TextProperty, _document.Text + text);
        if (followEnd)
            ScrollToEnd();
        else
        {
            SetCaret(caret, selectionAnchor, scroll: false);
            RestoreAnchor(anchor);
        }
    }

    public void Copy()
    {
        if (SelectionLength != 0)
            _ = WriteClipboardAsync(SelectedText);
    }

    public void Cut()
    {
        if (IsReadOnly || SelectionLength == 0)
            return;
        Copy();
        ReplaceSelection(string.Empty);
    }

    public async void Paste()
    {
        if (IsReadOnly)
            return;

        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            var document = _document;
            if (clipboard is not null && await clipboard.TryGetTextAsync() is { Length: > 0 } text &&
                this.IsAttachedToVisualTree() && _document == document && !IsReadOnly)
                ReplaceSelection(text);
        }
        catch (Exception ex)
        {
            CommonLogger.LogWarning($"Не удалось вставить текст из буфера обмена: {ex.Message}");
        }
    }

    public void ScrollToLine(int line)
    {
        var row = RowByNumber(line);
        SetScroll(_horizontalOffset, DocumentY(row));
    }

    public void ScrollTo(int line, int column)
    {
        var row = RowByNumber(line);
        int offset = row.Start + Math.Clamp(column, 0, row.End - row.Start);
        offset = RoundToCaretBoundary(offset);
        SetCaret(offset, offset, scroll: true, StopAtOffset(row, offset));
    }

    public void ScrollToEnd()
    {
        SetCaret(TextLength, TextLength, scroll: true);
        SetScroll(_horizontalOffset, MaximumY);
    }
    public void FocusEditor() => _surface.Focus();
    public void RefreshWrapFromCurrentWidth() => Reflow(CaptureAnchor());

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (!_ready)
            return;

        var property = change.Property;
        if (property == TextProperty)
        {
            LoadDocument(Text ?? string.Empty, resetSelection: true);
        }
        else if (property == TextWrappingProperty || property == ChunkLongLinesForRenderingProperty ||
                 property == MaxDisplayLogicalLineLengthProperty)
        {
            LoadDocument(_document.Text, resetSelection: false);
        }
        else if (property == FontSizeProperty || property == FontFamilyProperty || property == FontWeightProperty ||
                 property == FontStyleProperty || property == FontStretchProperty || property == FlowDirectionProperty ||
                 property == ForegroundProperty || property == ShowLineNumbersProperty || property == SanitizationModeProperty ||
                 property == ReplacementCharacterProperty)
        {
            UpdateAppearance();
            Reflow(CaptureAnchor());
        }
        else if (property == BackgroundProperty || property == ContentBackgroundProperty || property == PlaceholderTextProperty)
        {
            UpdateAppearance();
        }
        else if (property == VerticalScrollBarVisibilityProperty || property == HorizontalScrollBarVisibilityProperty)
        {
            UpdateScrollBars();
        }
        else if (property == ShowFocusAdornerProperty || property == FocusAdornerBrushProperty)
        {
            _surface.InvalidateVisual();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _caretTimer.Stop();
        StopSelecting();
        ClearFormattedCache();
        base.OnDetachedFromVisualTree(e);
    }

    private void UpdateAppearance()
    {
        _outerBorder.Background = Background;
        _contentBorder.Background = ContentBackground ?? Background ?? Brushes.Transparent;
        _scrollCorner.Background = Background;
        _placeholder.Text = PlaceholderText;
        _placeholder.Foreground = Foreground;
        _placeholder.IsVisible = TextLength == 0 && !string.IsNullOrEmpty(PlaceholderText);
    }

    private void SetCaret(int offset, int anchor, bool scroll, CaretStop? stop = null)
    {
        bool changed = offset != _caretOffset || anchor != _anchorOffset;
        _caretOffset = offset;
        _anchorOffset = anchor;
        _caretStop = stop;
        if (scroll)
            EnsureCaretVisible();

        RestartCaret();
        if (changed)
            CaretIndexChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RestartCaret()
    {
        _showCaret = true;
        _caretTimer.Stop();
        if (_surface.IsFocused && this.IsAttachedToVisualTree())
            _caretTimer.Start();
        _surface.InvalidateVisual();
    }

    private async Task WriteClipboardAsync(string value)
    {
        try
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
                await clipboard.SetTextAsync(value);
        }
        catch (Exception ex)
        {
            CommonLogger.LogWarning($"Не удалось скопировать текст в буфер обмена: {ex.Message}");
        }
    }

    private void ReplaceSelection(string replacement)
    {
        int start = SelectionStart;
        string text = _document.Text;
        string updated = string.Concat(text.AsSpan(0, start), replacement, text.AsSpan(start + SelectionLength));
        SetCurrentValue(TextProperty, updated);
        int offset = RoundToCaretBoundary(start + replacement.Length, forward: true);
        SetCaret(offset, offset, scroll: true);
    }

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        double y = _verticalOffset - e.Delta.Y * Math.Max(_lineHeight * 3, 48);
        double x = _horizontalOffset - e.Delta.X * Math.Max(_averageWidth * 12, 48);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) && TextWrapping != TextWrapping.Wrap)
        {
            x = _horizontalOffset - e.Delta.Y * Math.Max(_averageWidth * 12, 48);
            y = _verticalOffset;
        }
        SetScroll(x, y);
        e.Handled = true;
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_surface).Properties.IsLeftButtonPressed)
            return;

        FocusEditor();
        _preferredCaretX = null;
        _dragPoint = e.GetPosition(_surface);
        var hit = HitAt(_dragPoint);
        int anchor = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? _anchorOffset : hit.Offset;
        SetCaret(hit.Offset, anchor, scroll: false, hit);
        _dragging = true;
        _capturedPointer = e.Pointer;
        e.Pointer.Capture(_surface);
        _dragTimer.Start();
        e.Handled = true;
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_dragging || _capturedPointer != e.Pointer)
            return;
        _dragPoint = e.GetPosition(_surface);
        SelectFromPointer();
        e.Handled = true;
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_dragging || _capturedPointer != e.Pointer || e.InitialPressMouseButton != MouseButton.Left)
            return;
        _dragPoint = e.GetPosition(_surface);
        SelectFromPointer();
        StopSelecting();
        e.Handled = true;
    }

    private void SelectFromPointer()
    {
        var hit = HitAt(_dragPoint);
        SetCaret(hit.Offset, _anchorOffset, scroll: false, hit);
    }

    private void ScrollWhileSelecting()
    {
        if (!_dragging)
            return;

        double dy = Outside(_dragPoint.Y, _viewportHeight);
        double dx = Outside(_dragPoint.X, _viewportWidth);
        if (dy == 0 && dx == 0)
            return;
        SetScroll(_horizontalOffset + dx, _verticalOffset + dy);
        SelectFromPointer();
    }

    private static double Outside(double point, double size)
    {
        if (point < 0)
            return Math.Max(-96, point);
        if (point > size)
            return Math.Min(96, point - size);
        return 0;
    }

    private void StopSelecting()
    {
        _dragTimer.Stop();
        _dragging = false;
        var pointer = _capturedPointer;
        _capturedPointer = null;
        if (pointer?.Captured == _surface)
            pointer.Capture(null);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        bool command = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (e.Key is not (Key.Up or Key.Down or Key.PageUp or Key.PageDown))
            _preferredCaretX = null;

        switch (e.Key)
        {
            case Key.A when command: SelectAll(); break;
            case Key.C when command: Copy(); break;
            case Key.X when command && !IsReadOnly: Cut(); break;
            case Key.V when command && !IsReadOnly: Paste(); break;
            case Key.Left: MoveHorizontally(-1, shift, command); break;
            case Key.Right: MoveHorizontally(1, shift, command); break;
            case Key.Up: MoveVertically(-1, shift, page: false); break;
            case Key.Down: MoveVertically(1, shift, page: false); break;
            case Key.PageUp: MoveVertically(-1, shift, page: true); break;
            case Key.PageDown: MoveVertically(1, shift, page: true); break;
            case Key.Home: MoveToBoundary(start: true, shift, command); break;
            case Key.End: MoveToBoundary(start: false, shift, command); break;
            case Key.Back when !IsReadOnly: Delete(before: true); break;
            case Key.Delete when !IsReadOnly: Delete(before: false); break;
            case Key.Enter when !IsReadOnly: ReplaceSelection(Environment.NewLine); break;
            case Key.Tab when !IsReadOnly: ReplaceSelection("\t"); break;
            default: return;
        }
        e.Handled = true;
    }

    private void Delete(bool before)
    {
        if (SelectionLength == 0)
            _anchorOffset = before ? PreviousBoundary(_caretOffset) : NextBoundary(_caretOffset);
        if (SelectionLength > 0)
            ReplaceSelection(string.Empty);
    }

    private void MoveToBoundary(bool start, bool extend, bool document)
    {
        if (document)
        {
            int offset = start ? 0 : TextLength;
            SetCaret(offset, extend ? _anchorOffset : offset, scroll: true);
            if (!start)
                SetScroll(_horizontalOffset, MaximumY);
            return;
        }

        var row = CaretRow();
        var part = _document.Sections[row.Section];
        int target = start ? row.Start : row.End;
        if (part.HorizontalStarts is not null)
            target = start ? part.Start : part.End;
        var hint = part.HorizontalStarts is null ? StopAtOffset(row, target) : (CaretStop?)null;
        SetCaret(target, extend ? _anchorOffset : target, scroll: true, hint);
    }

    private void MoveHorizontally(int direction, bool extend, bool byWord)
    {
        if (!extend && SelectionLength != 0)
        {
            int edge = direction < 0 ? SelectionStart : SelectionStart + SelectionLength;
            SetCaret(edge, edge, scroll: true);
            return;
        }
        if (byWord)
        {
            int offset = WordBoundary(_caretOffset, direction);
            SetCaret(offset, extend ? _anchorOffset : offset, scroll: true);
            return;
        }

        var row = CaretRow();
        var stop = NextVisualStop(row, direction);
        SetCaret(stop.Offset, extend ? _anchorOffset : stop.Offset, scroll: true, stop);
    }

    private void MoveVertically(int direction, bool extend, bool page)
    {
        var row = CaretRow();
        double x = _preferredCaretX ?? DocumentX(GetCaretStop(row));
        _preferredCaretX = x;
        var target = page
            ? RowAtY(DocumentY(row) + direction * Math.Max(_lineHeight, _viewportHeight - _lineHeight), x)
            : AdjacentRow(row, direction, x);
        var stop = HitOnRow(target, x);
        SetCaret(stop.Offset, extend ? _anchorOffset : stop.Offset, scroll: true, stop);
    }

    private int WordBoundary(int offset, int direction)
    {
        string text = _document.Text;
        if (direction < 0)
        {
            while (offset > 0 && char.IsWhiteSpace(text[offset - 1]))
                offset--;
            while (offset > 0 && !char.IsWhiteSpace(text[offset - 1]))
                offset--;
        }
        else
        {
            while (offset < text.Length && !char.IsWhiteSpace(text[offset]))
                offset++;
            while (offset < text.Length && char.IsWhiteSpace(text[offset]))
                offset++;
        }
        return RoundToCaretBoundary(offset, forward: direction > 0);
    }

    private int NextBoundary(int offset)
    {
        if (offset >= TextLength)
            return TextLength;
        return offset + StringInfo.GetNextTextElementLength(_document.Text.AsSpan(offset));
    }

    private int PreviousBoundary(int offset)
    {
        if (offset == 0)
            return 0;
        return RoundToCaretBoundary(offset - 1);
    }

    private int RoundToCaretBoundary(int offset, bool forward = false)
    {
        offset = Math.Clamp(offset, 0, TextLength);
        if (offset == 0 || offset == TextLength)
            return offset;

        string text = _document.Text;
        if (text[offset - 1] == '\r' && text[offset] == '\n')
            return forward ? offset + 1 : offset - 1;

        // Быстрый путь для обычного текста, в том числе длинных hex/base64-строк.
        if (char.IsAscii(text[offset - 1]) && char.IsAscii(text[offset]))
            return offset;

        int section = _document.SectionAt(offset);
        int start = _document.Sections[section].Start;
        if (_document.Sections[section].HorizontalStarts is { } parts)
            start = parts[FindPartAtOffset(parts, offset)];
        while (start < offset)
        {
            int next = NextBoundary(start);
            if (next > offset)
                return forward ? next : start;
            start = next;
        }
        return offset;
    }
}

public sealed class HugeTextSurface : Control
{
    public HugeTextBox? Owner { get; set; }
    public override void Render(DrawingContext context) => Owner?.RenderSurface(context);
}
