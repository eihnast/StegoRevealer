using MathNet.Numerics.Distributions;
using StegoRevealer.StegoCore.CommonLib;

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
        var localContrasts = CalculateLocalContrasts(gimar, centerSize, outerSize);

        // Предварительная обработка данных
        // Убедимся, что все значения данных строго положительны,
        // так как распределение Вейбулла определено только для x > 0
        var filteredData = PreparePositiveData(localContrasts);

        // Если все локальные контрасты нулевые, в режиме Scale возвращаем нулевой контраст
        // (параметр формы у такой выборки определить невозможно)
        if (filteredData.Length == 0)
            return _params.ContrastCalcUseScale ? 0.0 : double.NaN;

        if (filteredData.Length < 2 || filteredData.All(value => value == filteredData[0]))
            return double.NaN;  // Для недостаточной или одинаковой выборки конечная оценка не определяется.

        // Нормировка на максимум улучшает устойчивость вычисления в Weibull.Estimate
        double maximum = filteredData.Max();
        for (int i = 0; i < filteredData.Length; i++)
            filteredData[i] /= maximum;

        // Оценка обоих параметров распределения, затем выбираем нужный для результата
        AnalysisSession.CancellationToken.ThrowIfCancellationRequested();
        try
        {
            var distribution = Weibull.Estimate(filteredData);  // Т.е. синхронный, не принимает токен, проверяется до и после
            AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

            double result = distribution.Shape;
            if (_params.ContrastCalcUseScale)
            {
                double originalScale = distribution.Scale * maximum;
                result = originalScale * ScaleMultiplier;
            }

            return double.IsFinite(result) ? result : double.NaN;
        }
        catch (ArgumentException)
        {
            AnalysisSession.CancellationToken.ThrowIfCancellationRequested();
            return double.NaN;
        }
    }

    // Локальный контраст: абсолютная разность средних яркостей центра и окружения, делённая на их сумму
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

                if (outerCount == 0)
                    continue;  // После обрезки окна окружения может не остаться

                // Средние яркости вычисляем без усечения дробной части
                double p = (double)centerSums[y, x] / centerCount;
                double a = (double)(sums[x] - centerSums[y, x]) / outerCount;

                if (p + a > 0)
                    localContrasts[y, x] = Math.Abs(p - a) / (p + a);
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
