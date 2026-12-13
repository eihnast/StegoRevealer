using StegoRevealer.StegoCore.CommonLib;

namespace StegoRevealer.StegoCore.AnalysisMethods.StatisticalMetrics.Calculators;

// Вычисляет суммы яркостей в квадратной окрестности и количество пикселей. Для расчёта используется скользящее окно.
internal static class PixelNeighborhoodTools
{
    // Действие над рассчитанными суммами окрестностей для пикселей строки y
    internal delegate void RowAction(int y, ReadOnlySpan<long> sums);

    // Сумма яркостей в окне радиусом radius (radius = 0 => 1x1, radius = 1 => 3x3)
    internal static void DoOnSums(byte[,] source, int radius, RowAction action)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(radius);

        int height = source.GetLength(0);
        int width = source.GetLength(1);

        AnalysisParallel.ExecuteInParts(height, (start, end) =>
        {
            // Обходим построчно - т.е. расчёт для каждого пикселя строки

            var columns = new long[width];  // Суммы по вертикальном участку слобца x
            var sums = new long[width];  // Сумма квадратной окресности пикселя в строке

            // Начальные суммы для пикселей строки по столбцам (т.е. сумма по столбцу в радиусе к каждому пикселю первой строки)
            for (int y = Math.Max(0, start - radius); y < Math.Min(height, start + radius + 1); y++)
                for (int x = 0; x < width; x++)
                    columns[x] += source[y, x];

            for (int y = start; y < end; y++)
            {
                if (y % 32 == 0)
                    AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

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

                // Вызываем внешнее действие над суммами яркостей в окрестности пикселей текущей строки матрицы
                action.Invoke(y, sums);

                // Вычитаем из сумм столбцов значения верхних строк, вышедших из радиуса
                if (y - radius >= 0)
                    for (int x = 0; x < width; x++)
                        columns[x] -= source[y - radius, x];

                // Добавляем в суммы столбцов значения нижних строк, вошедших в радиус
                if (y + radius + 1 < height)
                    for (int x = 0; x < width; x++)
                        columns[x] += source[y + radius + 1, x];
            }

            return 0;
        });
    }

    // Вычисляет количество пикселей окрестности с учётом краёв и углов
    internal static long GetPixelsNum(int y, int x, int height, int width, int radius) => 
        (long)(Math.Min(height - 1, y + radius) - Math.Max(0, y - radius) + 1) * (Math.Min(width - 1, x + radius) - Math.Max(0, x - radius) + 1);
}
