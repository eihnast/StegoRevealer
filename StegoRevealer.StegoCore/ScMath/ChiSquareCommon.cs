using MathNet.Numerics;

namespace StegoRevealer.StegoCore.ScMath;

internal class ChiSquareCommon
{
    public static (double Statistic, double PValue) ChiSquareTest(
        List<double> expected, 
        List<double> observed,
        int? degreesOfFreedom = null, 
        bool normalizeExpectedFrequencies = false)
    {
        if (expected.Count == 0 || expected.Count != observed.Count)
            throw new ArgumentException("Expected and observed counts must be nonempty and equally sized.");

        int degrees = degreesOfFreedom ?? Math.Max(1, expected.Count - 1);

        if (degrees < 1)
            throw new ArgumentOutOfRangeException(nameof(degrees));

        double sumExpected = 0;
        double sumObserved = 0;

        // Проверяем частоты. Если нужна нормировка, заодно собираем суммы.
        for (int i = 0; i < expected.Count; i++)
        {
            if (!double.IsFinite(expected[i]) || expected[i] <= 0 || !double.IsFinite(observed[i]) || observed[i] < 0)
                throw new ArgumentException("Invalid expected or observed count.");

            if (normalizeExpectedFrequencies)
            {
                sumExpected += expected[i];
                sumObserved += observed[i];
            }
        }

        double expectedScale = 1;
        if (normalizeExpectedFrequencies)
        {
            if (!double.IsFinite(sumExpected) || !double.IsFinite(sumObserved) || sumObserved <= 0)
                throw new ArgumentException("Frequency totals must be finite and positive for normalization.");

            // Домножаем каждую ожидаемую частоту на один и тот же коэффициент.
            // Сумма ожидаемых частот станет равна сумме наблюдаемых.
            expectedScale = sumObserved / sumExpected;
            if (!double.IsFinite(expectedScale) || expectedScale <= 0)
                throw new ArgumentException("The expected-frequency normalization coefficient must be finite and positive.");
        }

        double statistic = 0;

        for (int i = 0; i < expected.Count; i++)
        {
            // Нормируем только локальное значение: исходный список не меняется.
            double expectedValue = expected[i] * expectedScale;
            if (normalizeExpectedFrequencies && (!double.IsFinite(expectedValue) || expectedValue <= 0))
                throw new ArgumentException("A normalized expected frequency is not finite and positive.");

            double delta = observed[i] - expectedValue;
            statistic += delta * delta / expectedValue;
        }

        return (statistic, Math.Clamp(SpecialFunctions.GammaUpperRegularized(degrees / 2.0, statistic / 2), 0, 1));
    }
}
