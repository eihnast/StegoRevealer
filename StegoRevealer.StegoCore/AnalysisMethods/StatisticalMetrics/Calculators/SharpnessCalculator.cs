using StegoRevealer.StegoCore.AnalysisMethods.StatisticalMetrics.Entities;
using StegoRevealer.StegoCore.CommonLib;

namespace StegoRevealer.StegoCore.AnalysisMethods.StatisticalMetrics.Calculators;

/*
 * Монич, Ю. И. Оценки качества для анализа цифровых изображений 
 * / Ю. И. Монич, В. В. Старовойтов // Искусственный интеллект. – 2008. – № 4. – С. 376–386.
 * https://www.researchgate.net/publication/236593352_Ocenki_kacestva_dla_analiza_cifrovyh_izobrazenij
 */
public class SharpnessCalculator
{
    private readonly StatmParameters _params;

    public SharpnessCalculator(StatmParameters parameters)
    {
        _params = parameters;
    }

    public double CalcSharpness()
    {
        using var session = AnalysisSession.Enter(_params.Image);

        if (_params.SharpnessCalcExtremumsNeighborhoodSize < 1)
            throw new ArgumentOutOfRangeException(nameof(_params.SharpnessCalcExtremumsNeighborhoodSize));

        // П.1. Выделяем краевые пиксели, используя детектор границ.
        var canny = CannyEdgeDetection();
        var edges = canny.EdgePixelsArray;
        var gimar = canny.GrayscaledPixelsArray;
        var directions = canny.SobelOperatorResult.Direction;

        int height = gimar.GetLength(0);
        int width = gimar.GetLength(1);

        var maxima = AnalysisParallel.ExecuteInParts(height, (start, end) =>
        {
            double maximum = 0;

            for (int y = start; y < end; y++)
            {
                if (y % 32 == 0)
                    AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

                for (int x = 0; x < width; x++)
                {
                    if (edges[y, x] == 0)
                        continue;

                    // П.2. Определяем направление градиента краевого пикселя.
                    double vx = Math.Cos(directions[y, x]);
                    double vy = Math.Sin(directions[y, x]);

                    // Ограничиваем профиль квадратной окрестностью заданного размера.
                    int radius = _params.SharpnessCalcExtremumsNeighborhoodSize;
                    double scale = radius / Math.Max(Math.Abs(vx), Math.Abs(vy));
                    int dx = (int)Math.Round(vx * scale);
                    int dy = (int)Math.Round(vy * scale);

                    // П.3-4. Находим ближайшие экстремумы текущего перехода и вычисляем Si.
                    double sharpness = LineSharpness(gimar, y, x, dy, dx);

                    // П.5. Сохраняем максимум по всем краевым пикселям обрабатываемой части.
                    maximum = Math.Max(maximum, sharpness);
                }
            }

            return maximum;
        });

        // П.5. Максимальное значение из всех Si - оценка резкости изображения.
        return maxima.Max();
    }

    private static double LineSharpness(byte[,] gimar, int y, int x, int dy, int dx)
    {
        // Ядра Собеля/Щарра дают направление увеличения яркости.
        // Вдоль градиента ищем максимум, в противоположную сторону - минимум.
        var max = FindNearestExtremum(gimar, y, x, dy, dx, findMaximum: true);
        var min = FindNearestExtremum(gimar, y, x, -dy, -dx, findMaximum: false);

        double distanceX = max.X - min.X;
        double distanceY = max.Y - min.Y;
        double distance = Math.Sqrt(distanceX * distanceX + distanceY * distanceY);  // w

        return distance == 0 ? 0 : (max.Value - min.Value) / distance;
    }

    // Идём от краевого пикселя по одной стороне профиля до первого разворота яркости.
    // При равных значениях сохраняем ближайшую к краевому пикселю точку плато.
    // Если разворота нет, возвращаем достигнутый экстремум в пределах радиуса и изображения
    private static (int Y, int X, int Value) FindNearestExtremum(
        byte[,] gimar, int y, int x, int offsetY, int offsetX, bool findMaximum)
    {
        int height = gimar.GetLength(0);
        int width = gimar.GetLength(1);
        var extremum = (Y: y, X: x, Value: (int)gimar[y, x]);

        int dx = Math.Abs(offsetX);
        int dy = -Math.Abs(offsetY);
        int stepX = offsetX > 0 ? 1 : -1;
        int stepY = offsetY > 0 ? 1 : -1;
        int steps = Math.Max(dx, -dy);
        long error = (long)dx + dy;

        // Алгоритм Брезенхэма. Начинаем с центрального пикселя и двигаемся наружу,
        // поэтому обрезка у границы изображения не меняет направление профиля.
        for (int i = 0; i < steps; i++)
        {
            long twice = 2 * error;

            if (twice >= dy)
            {
                error += dy;
                x += stepX;
            }

            if (twice <= dx)
            {
                error += dx;
                y += stepY;
            }

            if (y < 0 || y >= height || x < 0 || x >= width)
                break;

            int value = gimar[y, x];

            if (findMaximum ? value < extremum.Value : value > extremum.Value)
                break;

            if (findMaximum ? value > extremum.Value : value < extremum.Value)
                extremum = (y, x, value);
        }

        return extremum;
    }

    // Детектор границ Канни.
    public CannyEdgeDetectionResult CannyEdgeDetection()
    {
        using var session = AnalysisSession.Enter(_params.Image);

        var imar = _params.Image.ImgArray;
        var gimar = PixelsTools.ToGrayscale(imar, _params.SharpnessCalcUseAveragedGrayscale);

        // Noise Reduction. Применение нормированного фильтра Гаусса.
        var blurredImar = GaussianFilter(gimar, _params.SharpnessCalcGuassianKernelSize, _params.SharpnessCalcGuassianKernelSigma);

        // Gradient Calculation.
        var sobelResult = ApplySobelOperator(blurredImar, _params.SharpnessCalcUseScharrOperator);

        // Non-Maximum Suppression. Оставляем локальные максимумы вдоль направления градиента.
        var (suppressedImar, maxMagnitude) = NonMaximumSuppression(sobelResult.Magnitude, sobelResult.Direction);

        // Double threshold.
        // SharpnessCalcCannyUpThreshold - доля максимального градиента для верхнего порога.
        // SharpnessCalcCannyDownThreshold - доля верхнего порога для нижнего порога.
        double highThresholdRatio = _params.SharpnessCalcCannyUpThreshold;
        double lowToHighThresholdRatio = _params.SharpnessCalcCannyDownThreshold;
        var processedImar = DoubleThreshold(suppressedImar, maxMagnitude, highThresholdRatio, lowToHighThresholdRatio);

        // Edge Tracking by Hysteresis. Прослеживаем все слабые пиксели, связанные с сильными.
        var finalImar = ApplyHysteresis(processedImar);

        // Байтовая матрица силы градиента нужна только для отображения
        var sobelOperatorResult = new SobelOperatorResult { Direction = sobelResult.Direction };
        if (_params.SharpnessCalcIntensity)
            sobelOperatorResult.Intensity = PixelsTools.DoubleToByteMatrix(sobelResult.Magnitude);

        return new CannyEdgeDetectionResult
        {
            EdgePixelsArray = finalImar,
            GrayscaledPixelsArray = gimar,
            SobelOperatorResult = sobelOperatorResult
        };
    }

    internal static byte[,] GaussianFilter(byte[,] source, int size, double sigma)
    {
        if (size < 1 || size % 2 == 0)
            throw new ArgumentOutOfRangeException(nameof(size), "Gaussian kernel size must be positive and odd.");

        if (!double.IsFinite(sigma) || sigma <= 0)
            throw new ArgumentOutOfRangeException(nameof(sigma));

        int height = source.GetLength(0);
        int width = source.GetLength(1);
        int radius = size / 2;
        var kernel = new double[size];
        double kernelSum = 0;

        for (int i = 0; i < size; i++)
        {
            double distance = (i - radius) / sigma;

            kernel[i] = Math.Exp(-distance * distance / 2);
            kernelSum += kernel[i];
        }

        for (int i = 0; i < size; i++)
            kernel[i] /= kernelSum;

        var temporary = new double[height, width];
        var result = new byte[height, width];

        // Горизонтальный проход. У границ учитываем только существующих соседей
        // и нормируем по сумме фактически использованных коэффициентов.
        AnalysisParallel.For(0, height, y =>
        {
            for (int x = 0; x < width; x++)
            {
                double value = 0;
                double weightsSum = 0;

                for (int k = 0; k < size; k++)
                {
                    int pixelX = x + k - radius;

                    if (pixelX < 0 || pixelX >= width)
                        continue;

                    value += source[y, pixelX] * kernel[k];
                    weightsSum += kernel[k];
                }

                temporary[y, x] = value / weightsSum;
            }
        });

        // Вертикальный проход. Дробные значения сохраняются до окончательного результата.
        AnalysisParallel.For(0, height, y =>
        {
            for (int x = 0; x < width; x++)
            {
                double value = 0;
                double weightsSum = 0;

                for (int k = 0; k < size; k++)
                {
                    int pixelY = y + k - radius;

                    if (pixelY < 0 || pixelY >= height)
                        continue;

                    value += temporary[pixelY, x] * kernel[k];
                    weightsSum += kernel[k];
                }

                // Округляем один раз при переходе к восьмибитной яркости.
                result[y, x] = PixelsTools.ToLimitedByte(Math.Round(value / weightsSum));
            }
        });

        return result;
    }

    // Детектор границ Собеля.
    public byte[,] SobelEdgeDetection()
    {
        using var session = AnalysisSession.Enter(_params.Image);

        var imar = _params.Image.ImgArray;
        var gimar = PixelsTools.ToGrayscale(imar, _params.SharpnessCalcUseAveragedGrayscale);
        var sobelResult = ApplySobelOperator(gimar, _params.SharpnessCalcUseScharrOperator);

        return PixelsTools.DoubleToByteMatrix(sobelResult.Magnitude);
    }

    #region Operator kernels

    // Ядра ориентированы в сторону увеличения яркости:
    // положительный Gx направлен вправо, положительный Gy - вниз по матрице изображения.
    private static readonly double[,] xSobel = new double[,]
    {
        { -1, 0, 1 },
        { -2, 0, 2 },
        { -1, 0, 1 }
    };

    private static readonly double[,] ySobel = new double[,]
    {
        { -1, -2, -1 },
        {  0,  0,  0 },
        {  1,  2,  1 }
    };

    private static readonly double[,] xScharr = new double[,]
    {
        {  -3, 0,  3 },
        { -10, 0, 10 },
        {  -3, 0,  3 }
    };

    private static readonly double[,] yScharr = new double[,]
    {
        { -3, -10, -3 },
        {  0,   0,  0 },
        {  3,  10,  3 }
    };

    #endregion

    // Применяет оператор Собеля/Щарра и возвращает силу градиента и его направление.
    private static (double[,] Magnitude, double[,] Direction) ApplySobelOperator(byte[,] pixelsMatrix, bool useScharrOperator)
    {
        int height = pixelsMatrix.GetLength(0);
        int width = pixelsMatrix.GetLength(1);
        var magnitudes = new double[height, width];
        var directions = new double[height, width];

        if (height < 3 || width < 3)
            return (magnitudes, directions);

        double[,] yKernel = useScharrOperator ? yScharr : ySobel;
        double[,] xKernel = useScharrOperator ? xScharr : xSobel;

        // Градиент определяем только при наличии полной окрестности 3x3.
        AnalysisParallel.For(1, height - 1, y =>
        {
            for (int x = 1; x < width - 1; x++)
            {
                double gx = 0;
                double gy = 0;

                for (int kernelY = -1; kernelY <= 1; kernelY++)
                    for (int kernelX = -1; kernelX <= 1; kernelX++)
                    {
                        int value = pixelsMatrix[y + kernelY, x + kernelX];

                        gx += value * xKernel[kernelY + 1, kernelX + 1];
                        gy += value * yKernel[kernelY + 1, kernelX + 1];
                    }

                magnitudes[y, x] = Math.Sqrt(gx * gx + gy * gy);
                directions[y, x] = Math.Atan2(gy, gx);
            }
        });

        return (magnitudes, directions);
    }

    // "Сжатие границ": оставляем локальные максимумы силы градиента вдоль его направления.
    private static (double[,] Suppressed, double MaxMagnitude) NonMaximumSuppression(
        double[,] magnitudes, double[,] directions)
    {
        int height = magnitudes.GetLength(0);
        int width = magnitudes.GetLength(1);
        var suppressed = new double[height, width];

        if (height < 3 || width < 3)
            return (suppressed, 0);

        var maxima = new double[height];
        AnalysisParallel.For(1, height - 1, y =>
        {
            double maximum = 0;
            for (int x = 1; x < width - 1; x++)
            {
                double angle = directions[y, x] * (180 / Math.PI);

                if (angle < 0)
                    angle += 180;

                double first;
                double second;

                if (angle < 22.5 || angle >= 157.5)
                {
                    first = magnitudes[y, x - 1];
                    second = magnitudes[y, x + 1];
                }
                else if (angle < 67.5)
                {
                    first = magnitudes[y - 1, x - 1];
                    second = magnitudes[y + 1, x + 1];
                }
                else if (angle < 112.5)
                {
                    first = magnitudes[y - 1, x];
                    second = magnitudes[y + 1, x];
                }
                else
                {
                    first = magnitudes[y - 1, x + 1];
                    second = magnitudes[y + 1, x - 1];
                }

                if (magnitudes[y, x] >= first && magnitudes[y, x] >= second)
                {
                    suppressed[y, x] = magnitudes[y, x];
                    maximum = Math.Max(maximum, magnitudes[y, x]);  // Для двойной пороговой фильтрации
                }
            }

            maxima[y] = maximum;
        });

        return (suppressed, maxima.Max());
    }

    /// <summary>
    /// Разделяет пиксели на сильные, слабые и фон по силе градиента.
    /// </summary>
    /// <param name="magnitudes">Силы градиента после подавления немаксимумов</param>
    /// <param name="maxMagnitude">Максимальная сила градиента после подавления немаксимумов</param>
    /// <param name="highThresholdRatio">Доля максимального градиента для верхнего порога, (0; 1].</param>
    /// <param name="lowToHighThresholdRatio">Доля верхнего порога для нижнего порога, (0; 1].</param>
    private byte[,] DoubleThreshold(double[,] magnitudes, double maxMagnitude, double highThresholdRatio,
        double lowToHighThresholdRatio)
    {
        if (!double.IsFinite(highThresholdRatio) || highThresholdRatio <= 0 || highThresholdRatio > 1)
            throw new ArgumentOutOfRangeException(nameof(highThresholdRatio));

        if (!double.IsFinite(lowToHighThresholdRatio) || lowToHighThresholdRatio <= 0 || lowToHighThresholdRatio > 1)
            throw new ArgumentOutOfRangeException(nameof(lowToHighThresholdRatio));

        int height = magnitudes.GetLength(0);
        int width = magnitudes.GetLength(1);
        var result = new byte[height, width];

        // Для оптимизации поиск максимума перенесён в подавление немаксимумов (NonMaximumSuppression),
        // чтобы не обходить матрицу ещё раз перед вычислением порогов
        // double maximum = 0;
        // foreach (double value in magnitudes)
        //     maximum = Math.Max(maximum, value);

        if (maxMagnitude == 0)
            return result;

        double highThreshold = maxMagnitude * highThresholdRatio;
        double lowThreshold = highThreshold * lowToHighThresholdRatio;

        AnalysisParallel.For(0, height, y =>
        {
            for (int x = 0; x < width; x++)
            {
                if (magnitudes[y, x] >= highThreshold)
                    result[y, x] = _params.SharpnessCalcStrongPixel;
                else if (magnitudes[y, x] >= lowThreshold)
                    result[y, x] = _params.SharpnessCalcWeakPixel;
            }
        });

        return result;
    }

    // Гистерезис: сохраняем слабые пиксели, связанные с сильными через цепочку соседей.
    private byte[,] ApplyHysteresis(byte[,] pixelsArray)
    {
        int height = pixelsArray.GetLength(0);
        int width = pixelsArray.GetLength(1);
        byte strong = _params.SharpnessCalcStrongPixel;
        byte weak = _params.SharpnessCalcWeakPixel;

        if (strong == 0 || weak == 0 || strong == weak)
            throw new ArgumentException("Edge markers must be distinct and nonzero.");

        var result = (byte[,])pixelsArray.Clone();
        var pending = new Queue<int>();

        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                if (result[y, x] == strong)
                    pending.Enqueue(y * width + x);

        int processed = 0;

        while (pending.TryDequeue(out int point))
        {
            if ((processed++ & 4095) == 0)
                AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

            int y = point / width;
            int x = point % width;

            for (int yy = Math.Max(0, y - 1); yy <= Math.Min(height - 1, y + 1); yy++)
                for (int xx = Math.Max(0, x - 1); xx <= Math.Min(width - 1, x + 1); xx++)
                    if (result[yy, xx] == weak)
                    {
                        result[yy, xx] = strong;
                        pending.Enqueue(yy * width + xx);
                    }
        }

        AnalysisParallel.For(0, height, y =>
        {
            for (int x = 0; x < width; x++)
                if (result[y, x] == weak)
                    result[y, x] = 0;
        });

        return result;
    }
}
