using System;

namespace StegoRevealer.UI.Components;

// Суммы высот и числа строк по участкам. Измерение одного участка меняет только его ветку.
// По этим же суммам полоса прокрутки находит участок, даже если его ещё не форматировали.
internal sealed class HugeTextMetrics
{
    internal readonly record struct Metric(double Size, int Rows)
    {
        public static Metric operator +(Metric left, Metric right) => new(left.Size + right.Size, left.Rows + right.Rows);
    }

    private readonly Metric[] _tree;
    private readonly int _leafStart;
    private readonly int _count;

    public HugeTextMetrics(int count, Func<int, Metric> estimate)
    {
        _count = count;
        _leafStart = 1;
        while (_leafStart < count)
            _leafStart *= 2;

        _tree = new Metric[_leafStart * 2];
        for (int i = 0; i < count; i++)
            _tree[_leafStart + i] = estimate(i);
        for (int i = _leafStart - 1; i > 0; i--)
            _tree[i] = _tree[i * 2] + _tree[i * 2 + 1];
    }

    public Metric Total => _tree[1];
    public Metric At(int index) => _tree[_leafStart + index];

    public void Set(int index, Metric value)
    {
        int node = _leafStart + index;
        if (_tree[node] == value)
            return;
        _tree[node] = value;
        while (node > 1)
        {
            node /= 2;
            _tree[node] = _tree[node * 2] + _tree[node * 2 + 1];
        }
    }

    public Metric Before(int index)
    {
        var sum = default(Metric);
        for (int node = _leafStart + index; node > 1; node /= 2)
        {
            if (node % 2 == 1)
                sum += _tree[node - 1];
        }
        return sum;
    }

    public int FindOffset(double offset)
    {
        int node = 1;
        while (node < _leafStart)
        {
            node *= 2;
            double left = _tree[node].Size;
            if (offset >= left)
            {
                offset -= left;
                node++;
            }
        }
        return Math.Min(node - _leafStart, _count - 1);
    }

    public int FindRow(int row)
    {
        int node = 1;
        while (node < _leafStart)
        {
            node *= 2;
            int left = _tree[node].Rows;
            if (row >= left)
            {
                row -= left;
                node++;
            }
        }
        return Math.Min(node - _leafStart, _count - 1);
    }
}
