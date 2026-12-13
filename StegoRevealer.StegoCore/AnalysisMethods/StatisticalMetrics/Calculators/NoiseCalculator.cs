using StegoRevealer.StegoCore.CommonLib;
using StegoRevealer.StegoCore.ImageHandlerLib.Blocks;
using StegoRevealer.StegoCore.ScMath;

namespace StegoRevealer.StegoCore.AnalysisMethods.StatisticalMetrics.Calculators;

/*
 * Новиков, А. И. Метод оценки уровня шума цифрового изображения 
 * / А. И. Новиков, А. В. Пронькин // Компьютерная оптика. – 2021. – Т. 45, № 5. – С. 713–720.
 * https://cyberleninka.ru/article/n/metod-otsenki-urovnya-shuma-tsifrovogo-izobrazheniya
 */
public class NoiseCalculator
{
    private readonly StatmParameters _params;

    public NoiseCalculator(StatmParameters parameters)
    {
        _params = parameters;
    }

    private readonly double[] mask5 = new double[5] { -3 / 35.0, 12 / 35.0, 17 / 35.0, 12 / 35.0, -3 / 35.0 };
    private readonly double[] mask7 = new double[7] { -2 / 21.0, 3 / 21.0, 6 / 21.0, 7 / 21.0, 6 / 21.0, 3 / 21.0, -2 / 21.0 };

    public enum NoiseCalculationMethod
    {
        Method1,
        Method2
    }

    /// <summary>
    /// Оценка шума - СКО аддитивной шумовой составляющей изображения<br/>
    /// Возвращает NaN, если для оценки недостаточно значений с окрестностью
    /// </summary>
    public double CalcNoiseLevel(NoiseCalculationMethod method)
    {
        using var session = AnalysisSession.Enter(_params.Image);
        return method switch
        {
            NoiseCalculationMethod.Method1 => CalcNoiseLevelMethod1(),
            NoiseCalculationMethod.Method2 => CalcNoiseLevelMethod2(),
            _ => CalcNoiseLevelMethod2(),
        };
    }

    // Оценка шума. Метод 2. (Основной)
    private double CalcNoiseLevelMethod2()
    {
        if (_params.NoiseCalcSteps < 1)
            throw new ArgumentOutOfRangeException(nameof(_params.NoiseCalcSteps));
        if (_params.NoiseCalcStepsDivider < 1)
            throw new ArgumentOutOfRangeException(nameof(_params.NoiseCalcStepsDivider));
        if (_params.NoiseCalcIntervalNumber < 1)
            throw new ArgumentOutOfRangeException(nameof(_params.NoiseCalcIntervalNumber));

        int height = _params.Image.Height;
        int width = _params.Image.Width;
        int radius = mask5.Length / 2;

        int availableWidth = width - 2 * radius;
        if (availableWidth < 2)
            return double.NaN;

        // Если недостаточно высоты изображения для выбора строк с заданным шагом
        // уменьшаем шаг локально (параметры не меняются).
        int step = Math.Max(1, Math.Min(_params.NoiseCalcSteps, height / _params.NoiseCalcStepsDivider));

        // На маленьких изображениях уменьшаем число интервалов, чтобы в каждом было хотя бы два значения.
        int intervalsNumber = Math.Min(_params.NoiseCalcIntervalNumber, availableWidth / 2);
        int intervalLength = availableWidth / intervalsNumber;  // L

        var gimar = PixelsTools.ToGrayscale(_params.Image.ImgArray, false);
        var rowsMinDispersions = new List<(int RowId, int IntervalStartId, double Dispersion)>();

        // П.1. С заданным шагом выбираем строки, разбиваем их на интервалы равной длины
        // и вычисляем дисперсию сигнала на каждом интервале.
        for (int y = step - 1; y < height; y += step)
        {
            AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

            double minDispersion = double.PositiveInfinity;
            int minIntervalStart = radius;

            for (int i = 0; i < intervalsNumber; i++)
            {
                int intervalStart = radius + i * intervalLength;
                double dispersion = CalcVariance(gimar, y, intervalStart, 1, intervalLength);

                if (dispersion < minDispersion)
                {
                    minDispersion = dispersion;
                    minIntervalStart = intervalStart;
                }
            }

            rowsMinDispersions.Add((y, minIntervalStart, minDispersion));
        }

        // П.1. Фиксируем 5 строк и промежутки с минимальной дисперсией.
        // Если строк меньше 5 - работаем с имеющимся количеством.
        var fixedIntervals = rowsMinDispersions.OrderBy(interval => interval.Dispersion).Take(5).ToList();
        if (fixedIntervals.Count == 0)
            return double.NaN;

        var selectedSko = new double[fixedIntervals.Count];
        for (int i = 0; i < fixedIntervals.Count; i++)
        {
            AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

            var interval = fixedIntervals[i];

            // П.2. Сглаживаем выбранные интервалы полиномиальным оператором с маской длины 5.
            var smoothedInterval = ApplyLinearOperatorA(gimar, interval.RowId, interval.IntervalStartId, intervalLength, mask5);

            // П.2. Вычитаем сглаженные интервалы из исходных сигналов: eta = I - A(I).
            var differences = new double[intervalLength];
            for (int j = 0; j < intervalLength; j++)
                differences[j] = gimar[interval.RowId, interval.IntervalStartId + j] - smoothedInterval[j];

            // П.3. Вычисляем выборочные дисперсии и отвечающие им СКО.
            double dispersion = MathMethods.Dispersion(differences);
            selectedSko[i] = Math.Sqrt(dispersion);
        }

        // П.3. Вычисляем среднее значение СКО выбранных интервалов.
        double averageSelectedSko = MathMethods.Average(selectedSko);

        // П.4. Вычисление оценки шума: для маски длины 5 множитель sqrt(35 / 18).
        double noiseSko = Math.Sqrt(35.0 / 18) * averageSelectedSko;
        return noiseSko;
    }

    // Оценка шума. Метод 1.
    private double CalcNoiseLevelMethod1()
    {
        if (_params.NoiseCalcBlocksNumber < 1)
            throw new ArgumentOutOfRangeException(nameof(_params.NoiseCalcBlocksNumber));
        if (_params.NoiseCalcFixedBlocksCount < 1)
            throw new ArgumentOutOfRangeException(nameof(_params.NoiseCalcFixedBlocksCount));
        if (_params.NoiseCalcRowsInBlock < 1)
            throw new ArgumentOutOfRangeException(nameof(_params.NoiseCalcRowsInBlock));

        int height = _params.Image.Height;
        int width = _params.Image.Width;
        int radius = mask7.Length / 2;

        if (width < mask7.Length)
            return double.NaN;

        var gimar = PixelsTools.ToGrayscale(_params.Image.ImgArray, false);

        // П.1. Разбиваем изображение на блоки.
        int minSize = Math.Min(width, height);
        int blockSize = Math.Max(1, Math.Max(width, height) / _params.NoiseCalcBlocksNumber);

        if (blockSize > minSize)
            blockSize = minSize;

        var blocks = new ImageBlocks(new ImageBlocksParameters(_params.Image, blockSize));
        int rowsInBlock = Math.Min(_params.NoiseCalcRowsInBlock, blockSize);  // Если в блоке вообще не окажется такого числа строк.

        // П.1. Вычисление дисперсии в каждом блоке.
        var dispersions = new List<(int StartRow, int StartColumn, int IntervalLength, double Dispersion)>();
        for (int i = 0; i < blocks.BlocksInColumn; i++)
        {
            AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

            for (int j = 0; j < blocks.BlocksInRow; j++)
            {
                var blockCoords = blocks[i, j];

                // Исключаем пиксели без полной окрестности для радиуса 7.
                int startColumn = Math.Max(blockCoords.Lt.X, radius);
                int endColumn = Math.Min(blockCoords.Rd.X + 1, width - radius);
                int intervalLength = endColumn - startColumn;
                if (intervalLength < 1 || intervalLength * rowsInBlock < 2)
                    continue;

                double dispersion = CalcVariance(gimar, blockCoords.Lt.Y, startColumn, blockSize, intervalLength);
                dispersions.Add((blockCoords.Lt.Y, startColumn, intervalLength, dispersion));
            }
        }

        // П.1. Фиксация 5 (NoiseCalcFixedBlocksCount) блоков с минимальными дисперсиями:
        // в данном случае если их меньше - работаем с имеющимся количеством (исходя из описания метода, можно и с 1).
        var fixedBlocks = dispersions.OrderBy(block => block.Dispersion).Take(_params.NoiseCalcFixedBlocksCount).ToList();
        if (fixedBlocks.Count == 0)
            return double.NaN;

        // П.2. Фиксируем в каждом блоке строки с равномерным шагом.
        int rowsStep = blockSize / rowsInBlock;
        var selectedSko = new double[fixedBlocks.Count];

        for (int i = 0; i < fixedBlocks.Count; i++)
        {
            AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

            var block = fixedBlocks[i];
            var differences = new double[rowsInBlock * block.IntervalLength];

            for (int rowIndex = 0; rowIndex < rowsInBlock; rowIndex++)
            {
                int rowId = block.StartRow + rowIndex * rowsStep;

                // П.2. Сглаживаем зафиксированные строки в выбранных блоках разностным оператором B = A1-5 - A1-7.
                var smoothedRowA15 = ApplyLinearOperatorA(gimar, rowId, block.StartColumn, block.IntervalLength, mask5);
                var smoothedRowA17 = ApplyLinearOperatorA(gimar, rowId, block.StartColumn, block.IntervalLength, mask7);

                // Сохраняем разности только обработанных строк.
                for (int j = 0; j < block.IntervalLength; j++)
                    differences[rowIndex * block.IntervalLength + j] = smoothedRowA15[j] - smoothedRowA17[j];
            }

            // П.3. В зафиксированных блоках вычисляем выборочные дисперсии и СКО.
            double dispersion = MathMethods.Dispersion(differences);
            selectedSko[i] = Math.Sqrt(dispersion);
        }

        // П.3. Вычисляем среднее значение СКО выбранных блоков.
        double averageSelectedSko = MathMethods.Average(selectedSko);

        // П.4. Вычисление оценки шума - формула 13.
        double noiseSko = (Math.Sqrt(105) / 4) * averageSelectedSko;
        return noiseSko;
    }

    #region Helpers

    // Дисперсия прямоугольного участка gimar.
    private static double CalcVariance(byte[,] gimar, int startRow, int startColumn, int height, int width)
    {
        double sum = 0;
        double squaresSum = 0;

        for (int y = startRow; y < startRow + height; y++)
        {
            for (int x = startColumn; x < startColumn + width; x++)
            {
                int value = gimar[y, x];

                sum += value;
                squaresSum += value * value;
            }
        }

        int valuesNumber = height * width;
        double average = sum / valuesNumber;

        return Math.Max(0, squaresSum / valuesNumber - average * average);
    }

    // Применяет линейный оператор A к отрезку строки (только при полной окрестности).
    private static double[] ApplyLinearOperatorA(byte[,] gimar, int rowId, int intervalStart, int intervalLength, double[] mask)
    {
        int radius = mask.Length / 2;
        var smoothed = new double[intervalLength];

        for (int i = 0; i < intervalLength; i++)
        {
            int x = intervalStart + i;
            for (int j = 0; j < mask.Length; j++)
                smoothed[i] += gimar[rowId, x + j - radius] * mask[j];
        }

        return smoothed;
    }

    #endregion
}
