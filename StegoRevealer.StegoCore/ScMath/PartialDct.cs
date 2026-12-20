namespace StegoRevealer.StegoCore.ScMath;

// ДКП блока 8x8 для выбранных коэффициентов. На каждую параллельно обрабатываемую часть изображения - свой экземпляр
internal sealed class PartialDct
{
    private const int BlockSize = 8;
    private static readonly double[,] _cosines = CalculateCosines();
    private static readonly double _multiplier = Math.Sqrt(2.0 / BlockSize);
    private static readonly double _sqrt2 = Math.Sqrt(2);

    private readonly (int Y, int X)[] _coeffs;
    private readonly int[] _columns;
    private readonly double[,] _rowsDct = new double[BlockSize, BlockSize];  // Промежуточный результат после ДКП строк

    internal PartialDct((int Y, int X)[] coeffs)
    {
        _coeffs = coeffs;
        _columns = coeffs.Select(coeff => coeff.X).Distinct().ToArray();
    }

    // Значения косинусов зависят только от размера блока, поэтому считаем их один раз
    private static double[,] CalculateCosines()
    {
        var cosines = new double[BlockSize, BlockSize];
        double angle = Math.PI / (2 * BlockSize);

        for (int k = 0; k < BlockSize; k++)
            for (int i = 0; i < BlockSize; i++)
                cosines[k, i] = Math.Cos((2 * i + 1) * k * angle);

        return cosines;
    }

    // Порядок вычислений и нормировка как в Accord.Math.CosineTransform.DCT
    // В исходном блоке заменяем только запрошенные значения
    internal void Calculate(double[,] block)
    {
        // Например, для коэффициентов (2, 3) и (4, 3) после первого прохода нужен только 3-й столбец
        foreach (int column in _columns)
        {
            for (int y = 0; y < BlockSize; y++)
            {
                double sum = 0;
                for (int x = 0; x < BlockSize; x++)
                    sum += (block[y, x] - 128) * _cosines[column, x];

                double value = _multiplier * sum;
                if (column == 0)
                    value /= _sqrt2;

                _rowsDct[y, column] = value;
            }
        }

        // ДКП столбцов - для каждого вычисляем только нужные элементы
        foreach (var coeff in _coeffs)
        {
            double sum = 0;
            for (int y = 0; y < BlockSize; y++)
                sum += _rowsDct[y, coeff.X] * _cosines[coeff.Y, y];

            double value = _multiplier * sum;
            if (coeff.Y == 0)
                value /= _sqrt2;

            block[coeff.Y, coeff.X] = value;
        }
    }
}
