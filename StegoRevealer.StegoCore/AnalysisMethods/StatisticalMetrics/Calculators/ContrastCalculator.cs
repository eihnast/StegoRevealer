using StegoRevealer.StegoCore.CommonLib;
using StegoRevealer.StegoCore.ScMath;

namespace StegoRevealer.StegoCore.AnalysisMethods.StatisticalMetrics.Calculators;

/*
 * Голуб, Ю. И. Исследование локальных оценок контраста цифровых изображений при отсутствии эталона 
 * / Ю. И. Голуб, Ф. В. Старовойтов // Системный анализ. – 2019. – № 2. – С. 4–11.
 * https://cyberleninka.ru/article/n/issledovanie-lokalnyh-otsenok-kontrasta-tsifrovyh-izobrazheniy-pri-otsutstvii-etalona
 */
public class ContrastCalculator
{
    // Меняем единицу измерения Scale, иначе тяжело читать значения
    private const double ScaleMultiplier = 100.0;

    private readonly StatmParameters _params;

    public ContrastCalculator(StatmParameters parameters)
    {
        _params = parameters;
    }

    // Вычисляем локальные контрасты, затем обобщаем их выбранным параметром распределения Вейбулла.
    public double CalcContrast()
    {
        int centerSize = _params.ContrastCalcWindowCenterSize;
        int outerSize = _params.ContrastCalcWindowOuterSize;

        ArgumentOutOfRangeException.ThrowIfLessThan(centerSize, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(outerSize, 1);

        if (centerSize % 2 == 0)
            throw new ArgumentException("Center window size must be odd", nameof(_params.ContrastCalcWindowCenterSize));

        if (outerSize % 2 == 0)
            throw new ArgumentException("Outer window size must be odd", nameof(_params.ContrastCalcWindowOuterSize));
        if (outerSize <= centerSize)
            throw new ArgumentException("Outer window size must be greater than center window size", nameof(_params.ContrastCalcWindowOuterSize));

        using var session = AnalysisSession.Enter(_params.Image);
        var gimar = PixelsTools.ToGrayscale(_params.Image.ImgArray, _params.ContrastCalcUseAveragedGrayscale);

        // Оценки локального контраста по формуле Гордона
        double[] filteredData;
        int count;
        double maximum;

        if (_params.ContrastCalcUseJointWindows)
        {
            (filteredData, count, maximum) = CalculatePositiveLocalContrasts(gimar, centerSize, outerSize);

            // Распределение Вейбулла определено только для x > 0.
            // Для оптимизации отбор положительных значений и поиск максимума перенесены
            // в расчёт локальных контрастов (CalculatePositiveLocalContrasts)
            // var filteredData = PreparePositiveData(localContrasts);
            // double maximum = filteredData.Max();
        }
        else
        {
            var localContrasts = CalculateLocalContrasts(gimar, centerSize, outerSize);
            filteredData = PreparePositiveData(localContrasts);
            count = filteredData.Length;
            maximum = count > 0 ? filteredData.Max() : 0;
        }

        // Если все локальные контрасты нулевые, в режиме Scale возвращаем нулевой контраст
        // (параметр формы у такой выборки определить невозможно)
        if (count == 0)
            return _params.ContrastCalcUseScale ? 0.0 : double.NaN;

        if (count < 2 || !filteredData.AsSpan(0, count).ContainsAnyExcept(filteredData[0]))
            return double.NaN;  // Для недостаточной или одинаковой выборки конечная оценка не определяется.

        var distribution = WeibullEstimator.Estimate(filteredData, count, maximum);
        AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

        double result = distribution.Shape;
        if (_params.ContrastCalcUseScale)
        {
            double originalScale = distribution.Scale * maximum;
            result = originalScale * ScaleMultiplier;
        }

        return double.IsFinite(result) ? result : double.NaN;
    }

    // Локальный контраст - абсолютная разность средних яркостей центра и окружения, делённая на их сумму
    private static double CalculateLocalContrast(long centerSum, long outerSum, long centerCount, long outerCount)
    {
        if (outerCount == 0)
            return 0;  // После обрезки окна окружения может не остаться

        // Внешний квадрат включает центр. Для средней яркости окружения исключаем его
        double p = (double)centerSum / centerCount;
        double a = (double)(outerSum - centerSum) / outerCount;

        return p + a > 0 ? Math.Abs(p - a) / (p + a) : 0;
    }

    private static (double[] Values, int Count, double Maximum) CalculatePositiveLocalContrasts(
        byte[,] source, int centerSize, int outerSize)
    {
        int height = source.GetLength(0);
        int width = source.GetLength(1);
        int centerRadius = centerSize / 2;
        int outerRadius = outerSize / 2;

        var values = GC.AllocateUninitializedArray<double>(height * width);
        var counts = new int[height];
        var maxima = new double[height];

        PixelNeighborhoodTools.DoOnTwoSums(source, centerRadius, outerRadius, (y, centerSums, outerSums) =>
        {
            // Для каждой строки свой участок массива, т.к. строки обрабатываются параллельно
            int start = y * width;
            int count = 0;
            double maximum = 0;
            for (int x = 0; x < width; x++)
            {
                long centerCount = PixelNeighborhoodTools.GetPixelsNum(y, x, height, width, centerRadius);
                long outerCount = PixelNeighborhoodTools.GetPixelsNum(y, x, height, width, outerRadius) - centerCount;

                double contrast = CalculateLocalContrast(centerSums[x], outerSums[x], centerCount, outerCount);
                if (contrast > 0)
                {
                    values[start + count] = contrast;
                    
                    count++;
                    if (contrast > maximum)
                        maximum = contrast;
                }
            }

            counts[y] = count;
            maxima[y] = maximum;
        });

        // Убираем пропуски между строками, сохраняя исходный порядок значений в выборке
        int totalCount = 0;
        for (int y = 0; y < height; y++)
        {
            if (y % 32 == 0)
                AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

            int start = y * width;
            if (start != totalCount && counts[y] > 0)
                Array.Copy(values, start, values, totalCount, counts[y]);

            totalCount += counts[y];
        }

        return (values, totalCount, maxima.Max());
    }

    private static double[,] CalculateLocalContrasts(byte[,] source, int centerSize, int outerSize)
    {
        int height = source.GetLength(0);
        int width = source.GetLength(1);
        int centerRadius = centerSize / 2;
        int outerRadius = outerSize / 2;
        var centerSums = new long[height, width];
        var localContrasts = new double[height, width];

        // Суммы яркостей в центральных областях
        // Скользящие суммы заменяют повторный перебор всех пикселей каждого окна
        PixelNeighborhoodTools.DoOnSums(source, centerRadius, (y, sums) =>
        {
            for (int x = 0; x < width; x++)
                centerSums[y, x] = sums[x];
        });

        // Суммы во внешних квадратах, вычитанием центральной области получаем только окружение
        PixelNeighborhoodTools.DoOnSums(source, outerRadius, (y, sums) =>
        {
            for (int x = 0; x < width; x++)
            {
                long centerCount = PixelNeighborhoodTools.GetPixelsNum(y, x, height, width, centerRadius);
                long outerCount = PixelNeighborhoodTools.GetPixelsNum(y, x, height, width, outerRadius) - centerCount;

                localContrasts[y, x] = CalculateLocalContrast(centerSums[y, x], sums[x], centerCount, outerCount);
            }
        });

        return localContrasts;
    }

    // Подготовка положительной выборки для подгонки распределения
    private static double[] PreparePositiveData(double[,] localContrasts)
    {
        int height = localContrasts.GetLength(0);
        int width = localContrasts.GetLength(1);
        int count = 0;

        for (int y = 0; y < height; y++)
        {
            AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

            for (int x = 0; x < width; x++)
                if (localContrasts[y, x] > 0)
                    count++;
        }

        var filteredData = new double[count];
        int index = 0;

        for (int y = 0; y < height; y++)
        {
            AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

            for (int x = 0; x < width; x++)
                if (localContrasts[y, x] > 0)
                    filteredData[index++] = localContrasts[y, x];
        }

        return filteredData;
    }
}
