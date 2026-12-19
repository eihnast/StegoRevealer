using StegoRevealer.StegoCore.CommonLib;

namespace StegoRevealer.StegoCore.AnalysisMethods.StatisticalMetrics.Calculators;

// Вычисляет суммы яркостей в квадратной окрестности и количество пикселей. Для расчёта используется скользящее окно.
internal static class PixelNeighborhoodTools
{
    // Действие над рассчитанными суммами окрестностей для пикселей строки y
    internal delegate void RowAction(int y, ReadOnlySpan<long> sums);

    // Действие над суммами яркостей в двух окнах с общим центром
    internal delegate void TwoWindowsRowAction(int y, ReadOnlySpan<long> firstSums, ReadOnlySpan<long> secondSums);

    // Сумма яркостей в окне радиусом radius (radius = 0 => 1x1, radius = 1 => 3x3)
    internal static void DoOnSums(byte[,] source, int radius, RowAction action)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(radius);

        int height = source.GetLength(0);
        int width = source.GetLength(1);

        AnalysisParallel.ExecuteInParts(height, (start, end) =>
        {
            var sums = new long[width];  // Суммы яркостей в квадратных окрестностях пикселей текущей строки
            var columns = GetInitialColumnSums(source, radius, start);

            for (int y = start; y < end; y++)
            {
                if (y % 32 == 0)
                    AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

                CalculateRowSums(radius, columns, sums);

                // Вызываем внешнее действие над суммами яркостей в окрестности пикселей текущей строки матрицы
                action.Invoke(y, sums);

                MoveWindowDown(source, radius, y, columns);
            }

            return 0;
        });
    }

    // Суммы яркостей сразу для двух размеров окна. К моменту вызова action для строки
    // уже известны обе суммы для каждого её пикселя, хранить их для всего изображения не нужно
    internal static void DoOnTwoSums(byte[,] source, int firstRadius, int secondRadius, TwoWindowsRowAction action)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(firstRadius);
        ArgumentOutOfRangeException.ThrowIfNegative(secondRadius);

        int height = source.GetLength(0);
        int width = source.GetLength(1);

        AnalysisParallel.ExecuteInParts(height, (start, end) =>
        {
            var firstSums = new long[width];
            var secondSums = new long[width];

            var firstColumns = GetInitialColumnSums(source, firstRadius, start);
            var secondColumns = GetInitialColumnSums(source, secondRadius, start);

            for (int y = start; y < end; y++)
            {
                if (y % 32 == 0)
                    AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

                CalculateRowSums(firstRadius, firstColumns, firstSums);
                CalculateRowSums(secondRadius, secondColumns, secondSums);

                action.Invoke(y, firstSums, secondSums);

                MoveWindowDown(source, firstRadius, y, firstColumns);
                MoveWindowDown(source, secondRadius, y, secondColumns);
            }

            return 0;
        });
    }

    private static long[] GetInitialColumnSums(byte[,] source, int radius, int start)
    {
        int height = source.GetLength(0);
        int width = source.GetLength(1);

        var columns = new long[width];

        // Начальные суммы по столбцам в пределах радиуса от первой строки части
        for (int y = Math.Max(0, start - radius); y < Math.Min(height, start + radius + 1); y++)
            for (int x = 0; x < width; x++)
                columns[x] += source[y, x];

        return columns;
    }

    private static void CalculateRowSums(int radius, long[] columns, long[] sums)
    {
        int width = columns.Length;

        // Считаем сумму, складывая значения полученных сумм столбцов в радиусе по строке
        // (итоговая сумма окрестности по первому пикселю в строке)
        long sum = 0;
        for (int x = 0; x < Math.Min(width, radius + 1); x++)
            sum += columns[x];

        // Идём дальше по строке: записываем в массив сумм, потом удаляем суммы столбцов, ушедших из радиуса и добавляем пришедших
        for (int x = 0; x < width; x++)
        {
            sums[x] = sum;
            if (x - radius >= 0)
                sum -= columns[x - radius];  // Вычитаем ушедший столбец
            if (x + radius + 1 < width)
                sum += columns[x + radius + 1];  // Добавляем новый
        }
    }

    private static void MoveWindowDown(byte[,] source, int radius, int y, long[] columns)
    {
        int height = source.GetLength(0);
        int width = source.GetLength(1);

        // Вычитаем из сумм столбцов значения верхних строк, вышедших из радиуса
        if (y - radius >= 0)
            for (int x = 0; x < width; x++)
                columns[x] -= source[y - radius, x];

        // Добавляем в суммы столбцов значения нижних строк, вошедших в радиус
        if (y + radius + 1 < height)
            for (int x = 0; x < width; x++)
                columns[x] += source[y + radius + 1, x];
    }

    // Вычисляет количество пикселей окрестности с учётом краёв и углов
    internal static long GetPixelsNum(int y, int x, int height, int width, int radius) => 
        (long)(Math.Min(height - 1, y + radius) - Math.Max(0, y - radius) + 1) * (Math.Min(width - 1, x + radius) - Math.Max(0, x - radius) + 1);
}
