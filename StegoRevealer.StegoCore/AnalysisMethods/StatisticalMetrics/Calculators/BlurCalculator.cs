using StegoRevealer.StegoCore.CommonLib;

namespace StegoRevealer.StegoCore.AnalysisMethods.StatisticalMetrics.Calculators;

/*
 * Монич, Ю. И. Мера оценки резкости цифрового изображения 
 * / Ю. И. Монич, В. В. Старовойтов // Доклады БГУИР.  – 2011. – Т. 55, № 1. – С. 80–84.
 * https://cyberleninka.ru/article/n/mera-otsenki-rezkosti-tsifrovogo-izobrazheniya
 */
public class BlurCalculator
{
    private readonly StatmParameters _params;

    public BlurCalculator(StatmParameters parameters)
    {
        _params = parameters;
    }

    // Вычисление оценки размытости
    public double CalcBlur()
    {
        int k1 = _params.BlurCalcFilterSizeK1;
        int k2 = _params.BlurCalcFilterSizeK2;

        if (k2 <= k1)
            throw new ArgumentException("Second filter size must be greater than first", nameof(_params.BlurCalcFilterSizeK2));

        using var session = AnalysisSession.Enter(_params.Image);

        var gimar = PixelsTools.ToGrayscale(_params.Image.ImgArray, _params.BlurCalcUseAveragedGrayscale);

        double meanDifference;
        if (_params.BlurCalcUseJointWindows)
        {
            ValidateFilterSize(k1);
            ValidateFilterSize(k2);
            meanDifference = CalculateMeanAbsoluteDifference(gimar, k1, k2);
        }
        else
        {
            var blurredImarB1 = ApplyAverageFilter(gimar, k1);
            var blurredImarB2 = ApplyAverageFilter(gimar, k2);

            meanDifference = CalculateMeanAbsoluteDifference(blurredImarB1, blurredImarB2);
        }

        // Возвращаем обратное: чем выше число, тем больше размытость
        return meanDifference == 0 ? double.PositiveInfinity : 1.0 / meanDifference;
    }

    internal static double[,] ApplyAverageFilter(byte[,] source, int filterSize)
    {
        ValidateFilterSize(filterSize);

        int height = source.GetLength(0);
        int width = source.GetLength(1);
        int radius = filterSize / 2;
        var output = new double[height, width];

        PixelNeighborhoodTools.DoOnSums(source, radius, (y, sums) =>
        {
            for (int x = 0; x < width; x++)
            {
                long pixelsNum = PixelNeighborhoodTools.GetPixelsNum(
                    y, x, height, width, radius);

                output[y, x] = (double)sums[x] / pixelsNum;
            }
        });

        return output;
    }

    private static void ValidateFilterSize(int filterSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(filterSize, 1);

        if (filterSize % 2 == 0)
            throw new ArgumentException("Filter size must be odd", nameof(filterSize));
    }

    // Считаем разность сразу после усреднения яркостей, без сохранения двух размытых изображений
    private static double CalculateMeanAbsoluteDifference(byte[,] source, int k1, int k2)
    {
        int height = source.GetLength(0);
        int width = source.GetLength(1);
        int firstRadius = k1 / 2;
        int secondRadius = k2 / 2;
        var totals = new double[height];

        PixelNeighborhoodTools.DoOnTwoSums(source, firstRadius, secondRadius, (y, firstSums, secondSums) =>
        {
            double total = 0;
            for (int x = 0; x < width; x++)
            {
                long firstCount = PixelNeighborhoodTools.GetPixelsNum(y, x, height, width, firstRadius);
                long secondCount = PixelNeighborhoodTools.GetPixelsNum(y, x, height, width, secondRadius);

                double b1 = (double)firstSums[x] / firstCount;
                double b2 = (double)secondSums[x] / secondCount;
                total += Math.Abs(b1 - b2);
            }

            totals[y] = total;
        });

        double difference = 0;
        foreach (double value in totals)
            difference += value;

        return difference / ((double)height * width);
    }

    private static double CalculateMeanAbsoluteDifference(double[,] first, double[,] second)
    {
        int height = first.GetLength(0);
        int width = first.GetLength(1);
        var totals = new double[height];

        AnalysisParallel.For(0, height, y =>
        {
            double total = 0;
            for (int x = 0; x < width; x++)
                total += Math.Abs(first[y, x] - second[y, x]);

            totals[y] = total;
        });

        double difference = 0;
        foreach (double value in totals)
            difference += value;

        return difference / ((double)height * width);
    }
}
