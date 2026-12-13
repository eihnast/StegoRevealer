using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using Avalonia.Media;

namespace StegoRevealer.UI.Components;

// Здесь только исходные индексы. Ни шрифты, ни ширина окна для построения документа не нужны.
internal sealed class HugeTextDocument
{
    private const int SectionLength = 640;
    private const int LinesPerSection = 12;
    private static readonly SearchValues<char> LineBreaks = SearchValues.Create("\r\n\v\f\u0085\u2028\u2029");

    internal readonly record struct Section(int Start, int End, int FirstLine, int LogicalLines, int[]? HorizontalStarts = null)
    {
        public int Length => End - Start;
    }

    public HugeTextDocument(string text, TextWrapping wrapping, int chunkLength)
    {
        Text = text;
        var sections = new List<Section>();
        int sectionStart = 0;
        int sectionEnd = 0;
        int sectionFirstLine = 0;
        int sectionLines = 0;
        int sourceStart = 0;
        int lineNumber = 0;

        // У обычных строк объединяем несколько абзацев в один небольшой участок раскладки.
        // Так индекс остаётся компактным даже у текста с миллионами пустых строк.
        while (true)
        {
            int lineEnd = FindLineEnd(text, sourceStart);
            int length = lineEnd - sourceStart;
            bool isLong = length > chunkLength;
            if (sectionLines > 0 && (isLong || sectionLines == LinesPerSection || lineEnd - sectionStart > SectionLength))
            {
                sections.Add(new Section(sectionStart, sectionEnd, sectionFirstLine, sectionLines));
                sectionLines = 0;
            }

            if (isLong)
            {
                AddLongLine(sections, text, sourceStart, lineEnd, lineNumber, chunkLength, wrapping);
            }
            else
            {
                if (sectionLines == 0)
                {
                    sectionStart = sourceStart;
                    sectionFirstLine = lineNumber;
                }

                sectionEnd = lineEnd;
                sectionLines++;
            }

            if (lineEnd == text.Length)
                break;

            sourceStart = lineEnd + LineBreakLength(text, lineEnd);
            lineNumber++;
        }

        if (sectionLines > 0)
            sections.Add(new Section(sectionStart, sectionEnd, sectionFirstLine, sectionLines));

        Sections = sections.ToArray();
    }

    public string Text { get; }
    public Section[] Sections { get; }

    public int SectionAt(int offset)
    {
        int left = 0;
        int right = Sections.Length - 1;
        while (left < right)
        {
            int middle = left + (right - left + 1) / 2;
            if (Sections[middle].Start <= offset)
                left = middle;
            else
                right = middle - 1;
        }

        return left;
    }

    public static bool IsLineBreak(char value) => LineBreaks.Contains(value);

    private static int FindLineEnd(string text, int start)
    {
        int relativeEnd = text.AsSpan(start).IndexOfAny(LineBreaks);
        return relativeEnd < 0 ? text.Length : start + relativeEnd;
    }

    private static int LineBreakLength(string text, int start) =>
        text[start] == '\r' && start + 1 < text.Length && text[start + 1] == '\n' ? 2 : 1;

    private static void AddLongLine(List<Section> sections, string text, int start, int end, int line,
        int chunkLength, TextWrapping wrapping)
    {
        if (wrapping == TextWrapping.NoWrap)
        {
            sections.Add(new Section(start, end, line, 1, GetHorizontalStarts(text, start, end, chunkLength)));
            return;
        }

        while (start < end)
        {
            int length = Math.Min(chunkLength, end - start);
            int next = start + length;
            if (next < end)
            {
                // Если блок заканчивается внутри фразы, по возможности переносим целое слово.
                // В WrapWithOverflow длинное слово остаётся на одной прокручиваемой строке.
                int wordEnd = next;
                while (wordEnd > start && !char.IsWhiteSpace(text[wordEnd - 1]))
                    wordEnd--;

                if (wordEnd > start && (wrapping == TextWrapping.WrapWithOverflow || wordEnd - start >= length / 2))
                    next = wordEnd;
                else if (wrapping == TextWrapping.WrapWithOverflow)
                {
                    next = start;
                    while (next < end && !char.IsWhiteSpace(text[next]))
                        next++;
                    if (next - start > chunkLength)
                    {
                        sections.Add(new Section(start, next, line, 1, GetHorizontalStarts(text, start, next, chunkLength)));
                        start = next;
                        continue;
                    }
                    next = start + length;
                }

                next = GraphemeBoundary(text, start, end, next);
            }

            sections.Add(new Section(start, next, line, 1));
            start = next;
        }
    }

    private static int[] GetHorizontalStarts(string text, int start, int end, int chunkLength)
    {
        var starts = new List<int>();
        while (start < end)
        {
            starts.Add(start);
            int next = start + Math.Min(chunkLength, end - start);
            start = next < end ? GraphemeBoundary(text, start, end, next) : end;
        }
        starts.Add(end);
        return starts.ToArray();
    }

    private static int GraphemeBoundary(string text, int start, int end, int target)
    {
        // ASCII не требует разбора графем внутри одной строки. Для Unicode идём по целым элементам.
        if (char.IsAscii(text[target]) && text.AsSpan(start, target - start).IndexOfAnyExceptInRange('\0', '\u007F') < 0)
            return target;

        int offset = start;
        while (offset < target)
        {
            int next = offset + StringInfo.GetNextTextElementLength(text.AsSpan(offset, end - offset));
            if (next > target)
                return offset == start ? next : offset;
            offset = next;
        }
        return offset;
    }
}
