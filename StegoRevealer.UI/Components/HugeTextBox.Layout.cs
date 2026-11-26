using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia.VisualTree;
using StegoRevealer.Common;

namespace StegoRevealer.UI.Components;

public partial class HugeTextBox
{
    private const double PaddingX = 6;
    private const double PaddingY = 2;
    private const int CacheCapacity = 96;
    private static readonly IBrush SelectionBrush = new SolidColorBrush(Color.FromArgb(110, 0, 120, 215));
    private static readonly IBrush UnfocusedSelectionBrush = new SolidColorBrush(Color.FromArgb(80, 128, 128, 128));
    private static readonly IBrush FocusBrush = new SolidColorBrush(Color.FromArgb(100, 0, 120, 215));

    private readonly Dictionary<BlockKey, LinkedListNode<FormattedBlock>> _formatted = new();
    private readonly LinkedList<FormattedBlock> _recent = new();
    private readonly Dictionary<BlockKey, TextRunCache> _reusableRuns = new();
    private readonly Dictionary<int, HugeTextMetrics> _horizontalSizes = new();
    private HugeTextDocument _document = new(string.Empty, TextWrapping.NoWrap, int.MaxValue);
    private HugeTextMetrics _heights = new(1, _ => new HugeTextMetrics.Metric(16, 1));
    private ViewAnchor? _pendingAnchor;
    private double _viewportWidth;
    private double _viewportHeight;
    private double _formatWidth;
    private double _verticalOffset;
    private double _horizontalOffset;
    private double _lineHeight = 16;
    private double _averageWidth = 7;
    private double _gutter;
    private double _widestMeasuredBlock;
    private double _widestHorizontalLine;
    private bool _updatingBars;
    private bool _barsQueued;
    private bool _followBottom;
    private bool _reportedFormatError;
    private Typeface? _measuredTypeface;
    private double _measuredFontSize;

    private readonly record struct BlockKey(int Section, int Slice = -1);
    private readonly record struct ViewAnchor(int Offset, double IntoLine);
    private readonly record struct CaretStop(BlockKey Block, int RowStart, int Offset, double X);

    private sealed class DisplayRow(BlockKey key, TextLine line, int textBase, int start, int end, double y, int number,
        bool oversizedCluster)
    {
        public BlockKey Key { get; } = key;
        public int Section => Key.Section;
        public TextLine Line { get; } = line;
        public int TextBase { get; } = textBase;
        public int Start { get; } = start;
        public int End { get; } = end;
        public double Y { get; } = y;
        public int Number { get; } = number;
        public bool OversizedCluster { get; } = oversizedCluster;
        public List<CaretStop>? Stops { get; set; }
    }

    private sealed record FormattedBlock(BlockKey Key, int Start, int End, TextLayout Layout, DisplayRow[] Rows, TextRunCache Runs);

    private int ChunkLength => ChunkLongLinesForRendering ? Math.Max(64, MaxDisplayLogicalLineLength) : int.MaxValue;

    private void LoadDocument(string text, bool resetSelection)
    {
        var anchor = resetSelection ? new ViewAnchor(0, -PaddingY) : CaptureAnchor();
        _document = new HugeTextDocument(text, TextWrapping, ChunkLength);

        if (resetSelection)
        {
            _horizontalOffset = 0;
            _caretOffset = 0;
            _anchorOffset = 0;
            _followBottom = false;
        }
        _preferredCaretX = null;
        _reportedFormatError = false;
        UpdateAppearance();
        Reflow(anchor);

        if (resetSelection)
        {
            TextChanged?.Invoke(this, EventArgs.Empty);
            CaretIndexChanged?.Invoke(this, EventArgs.Empty);
        }
        if (HugeTextBoxDiagnosticsSettings.Enabled)
            CommonLogger.LogInfo($"HugeTextBox: {text.Length} UTF-16 units, {_document.Sections.Length} sections.");
    }

    private void UpdateViewport()
    {
        double width = _surface.Bounds.Width;
        double height = _surface.Bounds.Height;
        if (Math.Abs(width - _viewportWidth) < 0.25 && Math.Abs(height - _viewportHeight) < 0.25)
            return;

        var anchor = CaptureAnchor();
        bool widthChanged = Math.Abs(width - _viewportWidth) >= 0.25;
        bool firstLayout = _viewportWidth <= 0 && width > 0;
        _viewportWidth = width;
        _viewportHeight = height;

        if (widthChanged && TextWrapping != TextWrapping.NoWrap && (ReflowSyntheticWrapOnResize || firstLayout))
            Reflow(anchor, preserveShaping: true);
        else
        {
            ClampOffsets();
            if (_pendingAnchor is null)
                UpdateScrollBars();
            _surface.InvalidateVisual();
        }
    }

    private void Reflow(ViewAnchor anchor, bool preserveShaping = false)
    {
        MeasureTypeface();
        var last = _document.Sections[^1];
        int digits = (last.FirstLine + last.LogicalLines).ToString(CultureInfo.InvariantCulture).Length;
        _gutter = ShowLineNumbers ? _averageWidth * digits + PaddingX * 2 : 0;
        _formatWidth = Math.Max(1, _viewportWidth - TextOrigin - PaddingX);

        // Метрики остальных участков пока оценочные. При изменении ширины ни один из них не форматируем.
        int columns = Math.Max(1, (int)(_formatWidth / _averageWidth));
        _heights = new HugeTextMetrics(_document.Sections.Length, index =>
        {
            var section = _document.Sections[index];
            int rows = section.LogicalLines;
            if (TextWrapping != TextWrapping.NoWrap && section.HorizontalStarts is null && _viewportWidth > 0)
            {
                int wrapped = (int)Math.Ceiling(section.Length / (double)columns);
                rows = Math.Max(rows, wrapped);
            }
            return new HugeTextMetrics.Metric(rows * _lineHeight, rows);
        });

        ClearFormattedCache(preserveShaping);
        _horizontalSizes.Clear();
        _widestMeasuredBlock = 0;
        _widestHorizontalLine = 0;
        _caretStop = null;
        RestoreAnchor(anchor);
    }

    private void MeasureTypeface()
    {
        var typeface = new Typeface(FontFamily, FontStyle, FontWeight, FontStretch);
        if (_measuredTypeface == typeface && _measuredFontSize == FontSize)
            return;

        _measuredTypeface = typeface;
        _measuredFontSize = FontSize;
        using var sample = CreateLayout("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789",
            TextWrapping.NoWrap, double.PositiveInfinity);
        _lineHeight = Math.Max(1, sample.Height);
        _averageWidth = Math.Max(1, sample.Width / 62);
    }

    private double TextOrigin => PaddingX + _gutter;
    private double MaximumY => Math.Max(0, _heights.Total.Size + PaddingY * 2 - _viewportHeight);
    private double MaximumX => TextWrapping == TextWrapping.Wrap ? 0 :
        Math.Max(0, TextOrigin + PaddingX + Math.Max(_widestMeasuredBlock, _widestHorizontalLine) - _viewportWidth);

    private ViewAnchor CaptureAnchor()
    {
        if (_pendingAnchor is { } pending)
            return pending;
        int section = _heights.FindOffset(Math.Max(0, _verticalOffset - PaddingY));
        double top = PaddingY + _heights.Before(section).Size;
        double local = Math.Max(0, _verticalOffset - top);
        if (_formatted.TryGetValue(new BlockKey(section), out var formatted))
        {
            var row = FindRow(formatted.Value.Rows, local);
            return new ViewAnchor(row.Start, _verticalOffset - top - row.Y);
        }
        return new ViewAnchor(_document.Sections[section].Start, _verticalOffset - top);
    }

    private void RestoreAnchor(ViewAnchor anchor)
    {
        var section = _document.SectionAt(anchor.Offset);
        _verticalOffset = _heights.Before(section).Size + PaddingY + anchor.IntoLine;
        _pendingAnchor = anchor;
        _surface.InvalidateVisual();
        // Полосы обновим после измерения видимых строк. Иначе оценка высоты на resize
        // может снова показать полосу, которую только что скрыла точная раскладка.
    }

    private void ResolveAnchor()
    {
        if (_pendingAnchor is not { } anchor || _viewportWidth <= 0)
            return;
        _pendingAnchor = null;
        int section = _document.SectionAt(anchor.Offset);
        double rowTop = 0;
        double lineHeight = _lineHeight;
        if (_document.Sections[section].HorizontalStarts is null)
        {
            var row = RowAtOffset(anchor.Offset);
            rowTop = row.Y;
            lineHeight = row.Line.Height;
        }

        double within = Math.Clamp(anchor.IntoLine, -PaddingY, Math.Max(0, lineHeight - 0.1));
        _verticalOffset = Math.Clamp(_heights.Before(section).Size + PaddingY + rowTop + within, 0, MaximumY);
    }

    private void ClampOffsets()
    {
        _verticalOffset = Math.Clamp(_verticalOffset, 0, MaximumY);
        _horizontalOffset = Math.Clamp(_horizontalOffset, 0, MaximumX);
    }

    private void SetScroll(double x, double y)
    {
        _pendingAnchor = null;
        _followBottom = MaximumY > 0 && y >= MaximumY - 0.01;
        _horizontalOffset = Math.Clamp(x, 0, MaximumX);
        _verticalOffset = Math.Clamp(y, 0, MaximumY);
        UpdateScrollBars();
        _surface.InvalidateVisual();
    }

    private void QueueScrollBars()
    {
        if (_barsQueued)
            return;
        _barsQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _barsQueued = false;
            if (this.IsAttachedToVisualTree())
                UpdateScrollBars();
        }, DispatcherPriority.Render);
    }

    private void UpdateScrollBars()
    {
        if (_updatingBars)
            return;
        _updatingBars = true;
        try
        {
            double maxY = MaximumY;
            double maxX = MaximumX;
            SetBar(_verticalScrollBar, maxY, _verticalOffset, _viewportHeight, _lineHeight,
                VerticalScrollBarVisibility);
            SetBar(_horizontalScrollBar, maxX, _horizontalOffset, _viewportWidth, _averageWidth * 4,
                HorizontalScrollBarVisibility);
            _scrollCorner.IsVisible = _verticalScrollBar.IsVisible && _horizontalScrollBar.IsVisible;
        }
        finally
        {
            _updatingBars = false;
        }
    }

    private static void SetBar(ScrollBar bar, double maximum, double value, double viewport,
        double step, ScrollBarVisibility visibility)
    {
        bar.Maximum = maximum;
        bar.ViewportSize = viewport;
        bar.SmallChange = step;
        bar.LargeChange = Math.Max(step, viewport - step);
        bar.Value = Math.Clamp(value, 0, maximum);
        bar.IsVisible = visibility == ScrollBarVisibility.Visible ||
            (visibility == ScrollBarVisibility.Auto && maximum > 0.5);
    }

    internal void RenderSurface(DrawingContext context)
    {
        if (_viewportWidth <= 0 || _viewportHeight <= 0)
            return;

        using var clip = context.PushClip(new Rect(_surface.Bounds.Size));
        ResolveAnchor();
        if (_followBottom)
        {
            MeasureEarlierSections(_document.Sections.Length, _viewportHeight);
            _verticalOffset = MaximumY;
        }

        int first = _heights.FindOffset(Math.Max(0, _verticalOffset - PaddingY));
        var firstSection = _document.Sections[first];
        double firstTop = PaddingY + _heights.Before(first).Size;
        if (firstSection.HorizontalStarts is null)
        {
            GetBlock(new BlockKey(first));
            // Дальний переход мог попасть в оценочную часть участка. После действительного
            // измерения привязываем начало окна к его строке, а не к прежнему номеру пикселя.
            _verticalOffset = Math.Min(_verticalOffset, firstTop + _heights.At(first).Size - 0.1);
        }
        _verticalOffset = Math.Clamp(_verticalOffset, 0, MaximumY);

        int index = _heights.FindOffset(Math.Max(0, _verticalOffset - PaddingY));
        double y = PaddingY + _heights.Before(index).Size - _verticalOffset;
        if (TextWrapping == TextWrapping.Wrap)
            _horizontalOffset = 0;

        while (index < _document.Sections.Length && y < _viewportHeight)
        {
            if (_document.Sections[index].HorizontalStarts is not null)
                RenderHorizontalLine(context, index, y);
            else
                RenderBlock(context, GetBlock(new BlockKey(index)), TextOrigin - _horizontalOffset, y);

            y += _heights.At(index).Size;
            index++;
        }

        if (_surface.IsFocused && _showCaret)
            RenderCaret(context);
        if (_surface.IsFocused && ShowFocusAdorner)
            context.DrawRectangle(null, new Pen(FocusAdornerBrush ?? FocusBrush, 1),
                new Rect(0.5, 0.5, Math.Max(0, _viewportWidth - 1), Math.Max(0, _viewportHeight - 1)));

        QueueScrollBars();
    }

    private void RenderHorizontalLine(DrawingContext context, int index, double y)
    {
        var sizes = HorizontalSizes(index);
        int firstPart = sizes.FindOffset(_horizontalOffset);
        int realPartCount = _document.Sections[index].HorizontalStarts!.Length - 1;
        double partX = sizes.Before(firstPart).Size;
        GetBlock(new BlockKey(index, firstPart));
        // Коррекция ширины видимого фрагмента не сдвигает начало текста слева от окна.
        _horizontalOffset = Math.Min(_horizontalOffset, partX + sizes.At(firstPart).Size);
        _horizontalOffset = Math.Min(_horizontalOffset, MaximumX);

        firstPart = sizes.FindOffset(_horizontalOffset);
        partX = sizes.Before(firstPart).Size;
        for (int i = firstPart; i < realPartCount && TextOrigin + partX - _horizontalOffset < _viewportWidth; i++)
        {
            RenderBlock(context, GetBlock(new BlockKey(index, i)), TextOrigin + partX - _horizontalOffset, y);
            partX += sizes.At(i).Size;
        }
    }

    private void RenderBlock(DrawingContext context, FormattedBlock block, double x, double y)
    {
        var origin = new Point(x, y);
        using (context.PushClip(new Rect(_gutter, 0, Math.Max(0, _viewportWidth - _gutter), _viewportHeight)))
        {
            int start = Math.Max(block.Start, SelectionStart);
            int end = Math.Min(block.End, SelectionStart + SelectionLength);
            if (end > start)
            {
                var brush = _surface.IsFocused ? SelectionBrush : UnfocusedSelectionBrush;
                bool oversizedCluster = block.Rows[0].OversizedCluster;
                int first = oversizedCluster ? 0 : start - block.Start;
                int length = oversizedCluster ? 1 : end - start;
                foreach (var rect in block.Layout.HitTestTextRange(first, length))
                    context.DrawRectangle(brush, null, new Rect(rect.Position + origin, rect.Size));
            }
            block.Layout.Draw(context, origin);
        }

        if (!ShowLineNumbers)
            return;
        foreach (var row in block.Rows)
        {
            double rowY = y + row.Y;
            if (row.Number == 0 || rowY + row.Line.Height < 0 || rowY > _viewportHeight)
                continue;
            using var number = CreateLayout(row.Number.ToString(CultureInfo.InvariantCulture), TextWrapping.NoWrap,
                double.PositiveInfinity);
            number.Draw(context, new Point(Math.Max(0, _gutter - PaddingX - number.Width), rowY));
        }
    }

    private void RenderCaret(DrawingContext context)
    {
        int section = _caretStop?.Block.Section ?? _document.SectionAt(_caretOffset);
        double top = PaddingY + _heights.Before(section).Size - _verticalOffset;
        if (top + _heights.At(section).Size < 0 || top > _viewportHeight)
            return;

        var row = CaretRow();
        var stop = GetCaretStop(row);
        double x = TextOrigin + DocumentX(stop) - _horizontalOffset;
        double y = DocumentY(row) - _verticalOffset;
        if (x >= _gutter && x <= _viewportWidth)
            context.DrawRectangle(Foreground ?? Brushes.White, null, new Rect(x, y, 1, row.Line.Height));
    }

    private FormattedBlock GetBlock(BlockKey key)
    {
        if (_formatted.TryGetValue(key, out var existing))
        {
            _recent.Remove(existing);
            _recent.AddFirst(existing);
            return existing.Value;
        }

        var section = _document.Sections[key.Section];
        int start = section.Start;
        int end = section.End;
        var wrapping = TextWrapping;
        if (key.Slice >= 0)
        {
            start = section.HorizontalStarts![key.Slice];
            end = section.HorizontalStarts[key.Slice + 1];
            wrapping = TextWrapping.NoWrap;
        }

        // Один элемент Unicode тоже может быть огромным, например буква с тысячами диакритик.
        // Отображаем его одним знаком, сохраняя полные границы для выделения и копирования.
        bool oversizedCluster = section.LogicalLines == 1 && end - start > ChunkLength;
        // Передаём форматтеру только текущий фрагмент, без промежуточной копии длинной строки.
        string slice = oversizedCluster ? "�" : DisplayText(start, end - start);
        double width = wrapping == TextWrapping.NoWrap ? double.PositiveInfinity : _formatWidth;
        var runs = _reusableRuns.Remove(key, out var existingRuns) ? existingRuns : new TextRunCache();
        TextLayout layout;
        try
        {
            layout = CreateLayout(slice, wrapping, width, runs);
        }
        catch
        {
            runs.Dispose();
            throw;
        }
        var rows = new DisplayRow[layout.TextLines.Count];
        int sourceLine = section.FirstLine + 1;
        double y = 0;
        bool atLineStart = (key.Slice <= 0) && (start == 0 || HugeTextDocument.IsLineBreak(_document.Text[start - 1]));
        for (int i = 0; i < rows.Length; i++)
        {
            TextLine line = layout.TextLines[i];
            int lineStart = Math.Min(end, start + line.FirstTextSourceIndex);
            int lineEnd = oversizedCluster ? end :
                lineStart + Math.Min(end - lineStart, Math.Max(0, line.Length - line.NewLineLength));
            rows[i] = new DisplayRow(key, line, start, lineStart, lineEnd, y, atLineStart ? sourceLine : 0, oversizedCluster);
            y += line.Height;
            atLineStart = line.NewLineLength > 0;
            if (atLineStart)
                sourceLine++;
        }

        UpdateMetrics(key, layout, rows.Length);
        if (_recent.Count >= CacheCapacity)
        {
            var last = _recent.Last!;
            _recent.RemoveLast();
            _formatted.Remove(last.Value.Key);
            last.Value.Layout.Dispose();
            last.Value.Runs.Dispose();
        }

        var result = new FormattedBlock(key, start, end, layout, rows, runs);
        _formatted.Add(key, _recent.AddFirst(result));
        return result;
    }

    private void UpdateMetrics(BlockKey key, TextLayout layout, int rows)
    {
        if (key.Slice >= 0)
        {
            var sizes = HorizontalSizes(key.Section);
            double previousWidth = sizes.Total.Size;
            sizes.Set(key.Slice, new HugeTextMetrics.Metric(Math.Max(0.1, layout.WidthIncludingTrailingWhitespace), 0));
            if (previousWidth >= _widestHorizontalLine && sizes.Total.Size < previousWidth)
            {
                _widestHorizontalLine = 0;
                foreach (var known in _horizontalSizes.Values)
                    _widestHorizontalLine = Math.Max(_widestHorizontalLine, known.Total.Size);
            }
            else
            {
                _widestHorizontalLine = Math.Max(_widestHorizontalLine, sizes.Total.Size);
            }
            _heights.Set(key.Section, new HugeTextMetrics.Metric(Math.Max(_heights.At(key.Section).Size, layout.Height), 1));
        }
        else
        {
            _heights.Set(key.Section, new HugeTextMetrics.Metric(Math.Max(1, layout.Height), rows));
            _widestMeasuredBlock = Math.Max(_widestMeasuredBlock, layout.WidthIncludingTrailingWhitespace);
        }
    }

    private HugeTextMetrics HorizontalSizes(int section)
    {
        if (_horizontalSizes.TryGetValue(section, out var sizes))
            return sizes;
        int[] starts = _document.Sections[section].HorizontalStarts!;
        sizes = new HugeTextMetrics(starts.Length - 1,
            i => new HugeTextMetrics.Metric((starts[i + 1] - starts[i]) * _averageWidth, 0));
        _horizontalSizes.Add(section, sizes);
        _widestHorizontalLine = Math.Max(_widestHorizontalLine, sizes.Total.Size);
        return sizes;
    }

    private void ClearFormattedCache(bool preserveShaping = false)
    {
        foreach (var runs in _reusableRuns.Values)
            runs.Dispose();
        _reusableRuns.Clear();
        foreach (var block in _recent)
        {
            block.Layout.Dispose();
            if (preserveShaping)
                _reusableRuns.Add(block.Key, block.Runs);
            else
                block.Runs.Dispose();
        }
        _formatted.Clear();
        _recent.Clear();
    }

    private TextLayout CreateLayout(string text, TextWrapping wrapping, double width, TextRunCache? runs = null)
    {
        var typeface = new Typeface(FontFamily, FontStyle, FontWeight, FontStretch);
        try
        {
            return new TextLayout(text, typeface, FontSize, Foreground, textWrapping: wrapping,
                maxWidth: width, flowDirection: FlowDirection, textRunCache: runs);
        }
        catch (InvalidOperationException ex) when (OperatingSystem.IsLinux())
        {
            if (!_reportedFormatError)
            {
                _reportedFormatError = true;
                CommonLogger.LogWarning($"HugeTextBox: сбой форматирования, используется встроенный Inter. {ex}");
            }
            runs?.Invalidate();
            var embedded = new Typeface(new FontFamily("fonts:Inter#Inter"), FontStyle, FontWeight, FontStretch);
            return new TextLayout(text, embedded, FontSize, Foreground, textWrapping: wrapping,
                maxWidth: width, flowDirection: FlowDirection, textRunCache: runs);
        }
    }

    private string DisplayText(int start, int length)
    {
        // Проекция совпадает с исходным текстом по индексам UTF-16. Копирование и сохранение
        // пользуются исходной строкой. Нормализуем только те разрывы, которые по-разному читает форматтер.
        return string.Create(length, (Text: _document.Text, Start: start, Mode: SanitizationMode, Replacement: ReplacementCharacter),
            static (destination, input) =>
            {
                input.Text.AsSpan(input.Start, destination.Length).CopyTo(destination);
                char replacement = char.IsSurrogate(input.Replacement) || char.IsControl(input.Replacement) ||
                    HugeTextDocument.IsLineBreak(input.Replacement)
                    ? '\uFFFD' : input.Replacement;
                for (int i = 0; i < destination.Length; i++)
                {
                    char c = destination[i];
                    if (c is '\v' or '\f' or '\u0085' or '\u2028' or '\u2029')
                    {
                        destination[i] = '\n';
                    }
                    else if (char.IsHighSurrogate(c) && i + 1 < destination.Length && char.IsLowSurrogate(destination[i + 1]))
                    {
                        i++;
                    }
                    else if (char.IsSurrogate(c) || (input.Mode != HugeTextSanitizationMode.None && IsUnsafeForDisplay(c, input.Mode)))
                    {
                        destination[i] = replacement;
                    }
                }
            });
    }

    private static bool IsUnsafeForDisplay(char c, HugeTextSanitizationMode mode)
    {
        if (c is '\t' or '\n' or '\r')
            return false;
        if (char.IsControl(c) || c is '\u061C' or '\u200E' or '\u200F' or >= '\u202A' and <= '\u202E' or
            >= '\u2066' and <= '\u2069' or >= '\uFDD0' and <= '\uFDEF' or '\uFFFE' or '\uFFFF')
            return true;
        return mode == HugeTextSanitizationMode.Aggressive && char.GetUnicodeCategory(c) == UnicodeCategory.Format;
    }

    private DisplayRow RowByNumber(int line)
    {
        int target = Math.Clamp(line, 1, LineCount) - 1;
        int section = _heights.FindRow(target);
        int local = target - _heights.Before(section).Rows;
        var block = BlockAtX(section, _horizontalOffset);
        return block.Rows[Math.Clamp(local, 0, block.Rows.Length - 1)];
    }

    private DisplayRow RowAtY(double y, double x)
    {
        int section = _heights.FindOffset(Math.Max(0, y - PaddingY));
        double local = Math.Max(0, y - PaddingY - _heights.Before(section).Size);
        return FindRow(BlockAtX(section, x).Rows, local);
    }

    private FormattedBlock BlockAtX(int section, double documentX)
    {
        if (_document.Sections[section].HorizontalStarts is null)
            return GetBlock(new BlockKey(section));

        var sizes = HorizontalSizes(section);
        int part = sizes.FindOffset(Math.Max(0, documentX));
        var block = GetBlock(new BlockKey(section, part));
        // Если измеренная ширина меньше оценки, координата может перейти к следующему срезу.
        // Две попытки достаточно для клика по уже отрисованной полосе.
        int refined = sizes.FindOffset(Math.Max(0, documentX));
        return part == refined ? block : GetBlock(new BlockKey(section, refined));
    }

    private DisplayRow RowAtOffset(int offset)
    {
        int section = _document.SectionAt(offset);
        var range = _document.Sections[section];
        int slice = -1;
        if (range.HorizontalStarts is { } starts)
            slice = FindPartAtOffset(starts, offset);
        var block = GetBlock(new BlockKey(section, slice));
        for (int i = block.Rows.Length - 1; i > 0; i--)
        {
            if (block.Rows[i].Start <= offset)
                return block.Rows[i];
        }
        return block.Rows[0];
    }

    private static int FindPartAtOffset(int[] starts, int offset)
    {
        int index = Array.BinarySearch(starts, offset);
        if (index < 0)
            index = -index - 2; // BinarySearch возвращает -1 минус позиция вставки.
        return Math.Clamp(index, 0, starts.Length - 2);
    }

    private static DisplayRow FindRow(DisplayRow[] rows, double local)
    {
        int low = 0;
        int high = rows.Length - 1;
        while (low < high)
        {
            int middle = low + (high - low + 1) / 2;
            // Суммы высот до участка и до строки вычисляются разными способами.
            // На границе допускаем малую погрешность округления координаты.
            if (rows[middle].Y <= local + 0.001)
                low = middle;
            else
                high = middle - 1;
        }
        return rows[low];
    }

    private DisplayRow CaretRow()
    {
        if (_caretStop is { } stop)
        {
            var block = GetBlock(stop.Block);
            foreach (var row in block.Rows)
            {
                if (row.Start == stop.RowStart)
                    return row;
            }
        }
        return RowAtOffset(_caretOffset);
    }

    private DisplayRow AdjacentRow(DisplayRow row, int direction, double x)
    {
        if (row.Key.Slice < 0)
        {
            var rows = GetBlock(row.Key).Rows;
            int adjacent = Array.IndexOf(rows, row) + direction;
            if (adjacent >= 0 && adjacent < rows.Length)
                return rows[adjacent];
        }

        int section = row.Section + direction;
        if (section < 0 || section >= _document.Sections.Length)
            return row;
        var next = BlockAtX(section, x);
        return direction < 0 ? next.Rows[^1] : next.Rows[0];
    }

    private double DocumentY(DisplayRow row) => PaddingY + _heights.Before(row.Section).Size + row.Y;

    private double PartX(BlockKey key) => key.Slice < 0 ? 0 : HorizontalSizes(key.Section).Before(key.Slice).Size;
    private double DocumentX(CaretStop stop) => PartX(stop.Block) + stop.X;

    private CaretStop HitAt(Point point)
    {
        ResolveAnchor();
        double x = _horizontalOffset + Math.Max(0, point.X - TextOrigin);
        double y = _verticalOffset + Math.Clamp(point.Y, 0, _viewportHeight);
        return HitOnRow(RowAtY(y, x), x);
    }

    private CaretStop HitOnRow(DisplayRow row, double documentX)
    {
        double x = documentX - PartX(row.Key);
        var hit = row.Line.GetCharacterHitFromDistance(x);
        if (row.OversizedCluster)
            return StopAtOffset(row, hit.TrailingLength > 0 || hit.FirstCharacterIndex > 0 ? row.End : row.Start);
        int offset = Math.Clamp(row.TextBase + hit.FirstCharacterIndex + hit.TrailingLength, row.Start, row.End);
        if (offset == RoundToCaretBoundary(offset))
            return new CaretStop(row.Key, row.Start, offset, row.Line.GetDistanceFromCharacterHit(hit));

        var stops = GetStops(row);
        var nearest = stops[0];
        foreach (var stop in stops)
        {
            if (Math.Abs(stop.X - x) < Math.Abs(nearest.X - x))
                nearest = stop;
        }
        return nearest;
    }

    private CaretStop StopAtOffset(DisplayRow row, int index)
    {
        index = Math.Clamp(index, row.Start, row.End);
        if (row.OversizedCluster)
        {
            var position = new CharacterHit(0, index == row.End ? 1 : 0);
            return new CaretStop(row.Key, row.Start, index, row.Line.GetDistanceFromCharacterHit(position));
        }
        if (index == row.End && row.End > row.Start)
        {
            int previous = PreviousBoundary(index);
            var tail = new CharacterHit(previous - row.TextBase, index - previous);
            return new CaretStop(row.Key, row.Start, index, row.Line.GetDistanceFromCharacterHit(tail));
        }

        var hit = new CharacterHit(index - row.TextBase);
        return new CaretStop(row.Key, row.Start, index, row.Line.GetDistanceFromCharacterHit(hit));
    }

    private CaretStop GetCaretStop(DisplayRow row) => _caretStop ?? StopAtOffset(row, _caretOffset);

    private List<CaretStop> GetStops(DisplayRow row)
    {
        if (row.Stops is { } cached)
            return cached;

        // Берём координаты границ из той же строки, которую видит пользователь.
        // У одной позиции в смешанной LTR/RTL строке бывают две экранные координаты.
        var stops = new List<CaretStop>();
        if (row.OversizedCluster)
        {
            stops.Add(StopAtOffset(row, row.Start));
            stops.Add(StopAtOffset(row, row.End));
            row.Stops = stops;
            return stops;
        }
        int offset = row.Start;
        while (offset < row.End)
        {
            int next = Math.Min(row.End, NextBoundary(offset));
            int first = offset - row.TextBase;
            double leading = row.Line.GetDistanceFromCharacterHit(new CharacterHit(first));
            double trailing = row.Line.GetDistanceFromCharacterHit(new CharacterHit(first, next - offset));
            stops.Add(new CaretStop(row.Key, row.Start, offset, leading));
            stops.Add(new CaretStop(row.Key, row.Start, next, trailing));
            offset = next;
        }
        if (stops.Count == 0)
            stops.Add(StopAtOffset(row, row.Start));
        stops.Sort(static (left, right) =>
        {
            int compare = left.X.CompareTo(right.X);
            return compare != 0 ? compare : left.Offset.CompareTo(right.Offset);
        });

        row.Stops = stops;
        return stops;
    }

    private CaretStop NextVisualStop(DisplayRow row, int direction)
    {
        var current = GetCaretStop(row);
        var stops = GetStops(row);
        int index = -1;
        double distance = double.PositiveInfinity;
        for (int i = 0; i < stops.Count; i++)
        {
            if (stops[i].Offset != current.Offset)
                continue;
            double delta = Math.Abs(stops[i].X - current.X);
            if (delta < distance)
            {
                index = i;
                distance = delta;
            }
        }

        // TextFormatter мог свести несколько управляющих символов к одной точке.
        // Пропускаем повторы той же позиции, но оставляем возможность выделить исходные символы.
        if (index < 0)
            return StopAtOffset(row, direction < 0 ? PreviousBoundary(current.Offset) : NextBoundary(current.Offset));
        var nearest = stops[index];
        for (int i = index + direction; i >= 0 && i < stops.Count; i += direction)
        {
            if (stops[i] != nearest)
                return stops[i];
        }

        if (row.Key.Slice >= 0)
        {
            int nextSlice = row.Key.Slice + direction;
            if (nextSlice >= 0 && nextSlice < _document.Sections[row.Section].HorizontalStarts!.Length - 1)
            {
                var nextBlock = GetBlock(new BlockKey(row.Section, nextSlice));
                var nextStops = GetStops(nextBlock.Rows[0]);
                for (int i = direction < 0 ? nextStops.Count - 1 : 0; i >= 0 && i < nextStops.Count; i += direction)
                {
                    if (nextStops[i].Offset != current.Offset)
                        return nextStops[i];
                }
                return direction < 0 ? nextStops[^1] : nextStops[0];
            }
        }
        var nextRow = AdjacentRow(row, direction, DocumentX(current));
        if (nextRow == row)
            return current;
        var adjacentStops = GetStops(nextRow);
        return direction < 0 ? adjacentStops[^1] : adjacentStops[0];
    }

    private void EnsureCaretVisible()
    {
        if (_viewportWidth <= 0 || _viewportHeight <= 0)
            return;
        var row = CaretRow();
        var stop = GetCaretStop(row);
        double top = DocumentY(row);
        double y = _verticalOffset;
        if (top < y)
            y = top - PaddingY;
        else if (top + row.Line.Height > y + _viewportHeight - PaddingY)
        {
            // Сначала измеряем строки, которые окажутся перед кареткой на экране.
            // Их новые высоты не должны вытолкнуть каретку за нижнюю границу при рисовании.
            MeasureEarlierSections(row.Section, _viewportHeight - row.Y - row.Line.Height);
            y = DocumentY(row) + row.Line.Height - _viewportHeight + PaddingY;
        }

        double x = _horizontalOffset;
        double position = DocumentX(stop);
        if (position < x)
            x = position - PaddingX;
        else if (position + TextOrigin + PaddingX > x + _viewportWidth)
            x = position + TextOrigin + PaddingX - _viewportWidth;

        SetScroll(x, y);
    }

    private void MeasureEarlierSections(int before, double requestedHeight)
    {
        for (int section = before - 1; section >= 0 && requestedHeight > 0; section--)
        {
            BlockAtX(section, _horizontalOffset);
            requestedHeight -= _heights.At(section).Size;
        }
    }
}
