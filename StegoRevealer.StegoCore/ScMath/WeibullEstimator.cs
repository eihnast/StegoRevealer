using System.Runtime.Intrinsics;
using StegoRevealer.StegoCore.CommonLib;

namespace StegoRevealer.StegoCore.ScMath;

// Оценка параметров распределения Вейбулла по положительным значениям локального контраста
// Метод Qiao и Tsokos, как в MathNet.Numerics.Distributions.Weibull.Estimate
internal static class WeibullEstimator
{
    private const int PartSize = 8192;  // Количество значений в одной части выборки
    private const double ShapeAccuracy = 0.0001;
    private const int MaxIterations = 1000;

    // В начале массива values записаны count положительных значений локального контраста
    // Нормируем выборку на максимум для устойчивости расчётов. Scale вернётся в этом же масштабе
    // В самом массиве оставляем логарифмы нормированных значений, т.к. они нужны на каждой итерации
    internal static (double Shape, double Scale) Estimate(double[] values, int count, double maximum)
    {
        int partsNum = (count - 1) / PartSize + 1;
        var logSums = new double[partsNum];
        var sums = new (double Powers, double WeightedLogs)[partsNum];

        AnalysisParallel.For(0, partsNum, i =>
        {
            int start = i * PartSize;
            int end = start + Math.Min(PartSize, count - start);
            logSums[i] = CalculateLogSum(values, start, end, maximum);
        });

        double logSum = logSums.Sum();
        double n = count;
        double shape = 10;  // Начальное приближение параметра формы

        for (int iteration = 0; iteration < MaxIterations; iteration++)
        {
            var totals = CalculateSums(values, count, shape, sums);

            double denominator = n * totals.WeightedLogs - logSum * totals.Powers;
            if (denominator <= 0)
                return (double.NaN, double.NaN);

            double nextShape = (shape + n * totals.Powers / denominator) / 2;
            if (!double.IsFinite(nextShape))
                return (double.NaN, double.NaN);

            if (Math.Abs(nextShape - shape) < ShapeAccuracy)
            {
                // На последней итерации суммы посчитаны для предыдущего значения Shape
                double powersSum = CalculateSums(values, count, nextShape, sums).Powers;
                double scale = Math.Pow(powersSum / n, 1 / nextShape);
                return (nextShape, scale);
            }

            shape = nextShape;
        }

        return (double.NaN, double.NaN);  // Не удалось получить оценку с заданной точностью
    }

    // Сумма ln(x) не зависит от параметра формы, считаем её один раз
    private static double CalculateLogSum(double[] values, int start, int end, double maximum)
    {
        double sum = 0;
        int i = start;

        if (Vector256.IsHardwareAccelerated)
        {
            var vectorSum = Vector256<double>.Zero;
            for (; i <= end - Vector256<double>.Count; i += Vector256<double>.Count)
            {
                var valuesVector = Vector256.Create(values, i);
                var logs = Vector256.Log(valuesVector / maximum);
                logs.CopyTo(values, i);
                vectorSum += logs;
            }

            sum = Vector256.Sum(vectorSum);
        }

        // Оставшиеся элементы (или вся часть, если нет аппаратного ускорения)
        for (; i < end; i++)
        {
            values[i] = Math.Log(values[i] / maximum);
            sum += values[i];
        }

        return sum;
    }

    // Для текущего c (Shape) нужны суммы x^c и x^c * ln(x)
    // Вместо повторного возведения в степень вычисляем exp(c * ln(x)) один раз для обеих сумм
    private static (double Powers, double WeightedLogs) CalculateSums(double[] logs, int count, double shape,
        (double Powers, double WeightedLogs)[] sums)
    {
        AnalysisParallel.For(0, sums.Length, part =>
        {
            int start = part * PartSize;
            int end = start + Math.Min(PartSize, count - start);
            double powersSum = 0;
            double weightedSum = 0;
            int i = start;

            if (Vector256.IsHardwareAccelerated)
            {
                var powersVectorSum = Vector256<double>.Zero;
                var weightedVectorSum = Vector256<double>.Zero;

                for (; i <= end - Vector256<double>.Count; i += Vector256<double>.Count)
                {
                    var logsVector = Vector256.Create(logs, i);
                    var powers = Vector256.Exp(logsVector * shape);
                    powersVectorSum += powers;
                    weightedVectorSum += powers * logsVector;
                }

                powersSum = Vector256.Sum(powersVectorSum);
                weightedSum = Vector256.Sum(weightedVectorSum);
            }

            for (; i < end; i++)
            {
                double power = Math.Exp(logs[i] * shape);
                powersSum += power;
                weightedSum += power * logs[i];
            }

            sums[part] = (powersSum, weightedSum);
        });

        // Складываем в порядке частей, чтобы результат не зависел от очерёдности завершения потоков
        double totalPowers = 0;
        double totalWeightedLogs = 0;
        foreach (var sum in sums)
        {
            totalPowers += sum.Powers;
            totalWeightedLogs += sum.WeightedLogs;
        }

        return (totalPowers, totalWeightedLogs);
    }
}
