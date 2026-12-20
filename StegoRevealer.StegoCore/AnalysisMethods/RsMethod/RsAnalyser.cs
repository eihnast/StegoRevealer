using System.Diagnostics;
using StegoRevealer.StegoCore.CommonLib;
using StegoRevealer.StegoCore.CommonLib.Exceptions;
using StegoRevealer.StegoCore.ImageHandlerLib;

namespace StegoRevealer.StegoCore.AnalysisMethods.RsMethod;

/*
 * Fridrich, J. Reliable detection of LSB steganography in color and grayscale images 
 * / J. Fridrich, M. Goljan, R. Du // ACM International Multimedia Conference and Exhibition: 
 * Материалы конференции, New York, 2001. – New York: ACM Press. – 2001. – С. 27-30.
 * https://ws2.binghamton.edu/fridrich/Research/acmwrkshp_version.pdf
 */
public class RsAnalyser
{
    /// <summary>Параметры метода</summary>
    public RsParameters Params { get; set; }

    public RsAnalyser(ImageHandler image)
    {
        Params = new RsParameters(image);
    }

    public RsAnalyser(RsParameters parameters)
    {
        Params = parameters;
    }

    public RsResult Analyse(bool verboseLog = false)
    {
        var timer = Stopwatch.StartNew();
        var result = new RsResult();

        try
        {
            using var session = AnalysisSession.Enter(Params.Image);
            result.LogInfo($"Started RS for '{Params.Image.ImgName}'");
            AnalyseInner(result, verboseLog);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            result.MessageRelativeVolume = double.NaN;
            result.LogError($"RS: [{ex.GetType().Name}] {ex.Message}");
            result.MethodSuccessful = false;
        }
        finally
        {
            timer.Stop();
            result.ElapsedTime = timer.ElapsedMilliseconds;
            result.LogInfo($"RS ended for {result.ElapsedTime} ms");
        }

        return result;
    }

    private void AnalyseInner(RsResult result, bool verboseLog)
    {
        result.MessageRelativeVolume = double.NaN;
        result.MessageRelativeVolumesByChannels.Clear();

        var channels = Params.Channels.Select(c => (int)c).ToArray();
        if (channels.Length == 0)
            throw new ArgumentException("No channels selected.");

        // По умолчанию всем результатам проставляем NaN - этот результат останется только при неразрешимой проблеме в вычислениях
        foreach (int channel in channels)
            result.MessageRelativeVolumesByChannels[(ImgChannel)channel] = double.NaN;

        int groupLength = Convert.ToInt32((long)Params.BlockWidth * Params.BlockHeight);  // n: Размер неперсекающих групп пикселей
        var mask = (int[])Params.FlippingMask.Clone();  // M: Маска флиппинга должна по размеру соответствовать размеру группы

        if (mask.Length != groupLength || mask.Any(m => m is < -1 or > 1))
            throw new ArgumentException("Invalid flipping mask.");

        var image = Params.Image.GetScImage();

        // Параллельно анализируем блоки
        var parts = IsStandardGroup(mask)
            ? CalculateStandardGroups(image)
            : CalculateGroups(channels, groupLength, image, mask);

        var totals = Enumerable.Range(0, channels.Length * 2).Select(_ => new RsGroupsCalcResult()).ToArray();

        // Суммируем результаты подсчёта групп
        foreach (var part in parts)
        {
            for (int i = 0; i < totals.Length; i++)
            {
                totals[i].Regulars += part[i].Regulars;
                totals[i].Singulars += part[i].Singulars;
                totals[i].RegularsWithInvertedMask += part[i].RegularsWithInvertedMask;
                totals[i].SingularsWithInvertedMask += part[i].SingularsWithInvertedMask;
                totals[i].GroupsNumber += part[i].GroupsNumber;
            }
        }

        // Для каждого цветового канала считаем отдельно
        bool allChannelsSuccessful = true;
        for (int ch = 0; ch < channels.Length; ch++)
        {
            var channel = (ImgChannel)channels[ch];

            try
            {
                result.MessageRelativeVolumesByChannels[channel] = CalculatePValue(
                    totals[ch * 2], 
                    totals[ch * 2 + 1],
                    message => result.LogInfo($"RS [{channel}]: {message}"), verboseLog);
            }
            catch (CalculationException ex)
            {
                allChannelsSuccessful = false;
                result.LogError($"RS [{channel}]: {ex.Message}");
            }
        }

        result.MethodSuccessful = allChannelsSuccessful;
        result.MessageRelativeVolume = allChannelsSuccessful
            ? result.MessageRelativeVolumesByChannels.Values.Average()
            : double.NaN;
    }

    // Для стандартных параметров можно вычислять изменение регулярности сразу по четырём пикселям
    private bool IsStandardGroup(int[] mask)
    {
        return Params.BlockWidth == 4 && Params.BlockHeight == 1 && Params.TraverseType == TraverseType.Horizontal &&
            Params.Channels is [ImgChannel.Red, ImgChannel.Green, ImgChannel.Blue] && mask is [1, 0, 0, 1] &&
            Params.RegularityFunction == RsHelper.DefaultRegularityFunction &&
            Params.FlipDirect == RsHelper.DefaultFlipDirect && Params.FlipBack == RsHelper.DefaultFlipBack &&
            Params.FlipNone == RsHelper.DefaultFlipNone;
    }

    private static RsGroupsCalcResult[][] CalculateStandardGroups(ScImage image)
    {
        return AnalysisParallel.ExecuteInParts(image.Height, (start, end) =>
        {
            // Для каждого канала по два счётчика - для исходных пикселей и для пикселей с инвертированными НЗБ
            var counters = Enumerable.Range(0, 3 * 2).Select(_ => new RsGroupsCalcResult()).ToArray();

            for (int y = start; y < end; y++)
            {
                AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

                var row = image.GetPixelRow(y);
                for (int x = 0; x <= row.Length - 4; x += 4)  // Только полные группы в пределах строки
                {
                    var first = row[x];
                    var second = row[x + 1];
                    var third = row[x + 2];
                    var fourth = row[x + 3];

                    AccumulateStandardGroup(first.Red, second.Red, third.Red, fourth.Red, counters[0], counters[1]);
                    AccumulateStandardGroup(first.Green, second.Green, third.Green, fourth.Green, counters[2], counters[3]);
                    AccumulateStandardGroup(first.Blue, second.Blue, third.Blue, fourth.Blue, counters[4], counters[5]);
                }
            }

            return counters;
        });
    }

    private static void AccumulateStandardGroup(int a, int b, int c, int d, RsGroupsCalcResult original, RsGroupsCalcResult inverted)
    {
        Accumulate(a, b, c, d, original);
        Accumulate(a ^ 1, b ^ 1, c ^ 1, d ^ 1, inverted);  // Инвертируем НЗБ всех пикселей группы
    }

    // Для группы (a, b, c, d) и маски (1, 0, 0, 1) слагаемое |b - c| не изменяется
    // при обоих вариантах флиппинга, поэтому при сравнении регулярностей его можно не учитывать
    // G=(a,b,c,d); M=(1,0,0,1); f(G)=|a-b|+|b-c|+|c-d|;
    // f(F_M(G))=|F(a)-b|+|b-c|+|c-F(d)|
    // S_0=|a-b|+|c-d|; S_+=|F_+(a)-b|+|c-F_+(d)|; S_-=|F_-(a)-b|+|c-F_-(d)|
    private static void Accumulate(int a, int b, int c, int d, RsGroupsCalcResult count)
    {
        int flippedA = a ^ 1;
        int flippedD = d ^ 1;

        // При обратном флиппинге значение меняется на единицу в противоположную сторону.
        // Не ограничиваем диапазоном байта, т.к. возможны значения -1 и 256
        int flippedInvMaskA = 2 * a - flippedA;
        int flippedInvMaskD = 2 * d - flippedD;

        int regularityBefore = Math.Abs(a - b) + Math.Abs(c - d);
        int regularityAfter = Math.Abs(flippedA - b) + Math.Abs(c - flippedD);
        int regularityAfterInvMask = Math.Abs(flippedInvMaskA - b) + Math.Abs(c - flippedInvMaskD);

        CountGroup(count, regularityBefore, regularityAfter, regularityAfterInvMask);
    }

    private RsGroupsCalcResult[][] CalculateGroups(int[] channels, int groupLength, ScImage image, int[] mask)
    {
        return AnalysisParallel.ExecuteInParts(Params.ImgBlocks.BlocksNum, (start, end) =>
        {
            var counters = Enumerable.Range(0, channels.Length * 2).Select(_ => new RsGroupsCalcResult()).ToArray();  // Метрики групп текущего блока
            var pixels = channels.Select(_ => new int[groupLength]).ToArray();  // Для каждого канала массив цветовых байт пикселя

            var flipped = new int[groupLength];  // После флиппинга группы по выбранной маске
            var flippedInvMask = new int[groupLength];  // После флиппинга группы по инверсной маске

            // Идём по блокам части
            for (int index = start; index < end; index++)
            {
                if (index % 1024 == 0)
                    AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

                // Получили блок
                var block = Params.ImgBlocks[index / Params.ImgBlocks.BlocksInRow, index % Params.ImgBlocks.BlocksInRow];
                int offset = 0;

                for (int y = block.Lt.Y; y <= block.Rd.Y; y++)
                {
                    var row = image.GetPixelRow(y);  // В строке блока
                    for (int x = block.Lt.X; x <= block.Rd.X; x++, offset++)
                    {
                        var p = row[x];
                        for (int ch = 0; ch < channels.Length; ch++)
                            pixels[ch][offset] = p[channels[ch]];
                    }
                }

                for (int ch = 0; ch < channels.Length; ch++)
                {
                    Accumulate(pixels[ch], flipped, flippedInvMask, mask, counters[ch * 2]);  // Собираем метрики для обычного

                    PixelsTools.InvertLsb(pixels[ch].AsSpan());
                    Accumulate(pixels[ch], flipped, flippedInvMask, mask, counters[ch * 2 + 1]);  // Метрики для версии с инвертированными НЗБ
                }
            }

            return counters;
        }, minPartSize: 256);
    }

    private void Accumulate(int[] pixels, int[] flipped, int[] flippedInvMask, int[] mask, RsGroupsCalcResult count)
    {
        int regularityBefore = Params.RegularityFunction(pixels);  // Значение регулярности до флиппинга

        // Применение флиппинга (по прямой и инверсной маске)
        for (int i = 0; i < pixels.Length; i++)
        {
            int v = pixels[i];
            int m = mask[i];

            flipped[i] = (m == 0 ? Params.FlipNone : m == 1 ? Params.FlipDirect : Params.FlipBack)(v);
            flippedInvMask[i] = (m == 0 ? Params.FlipNone : m == -1 ? Params.FlipDirect : Params.FlipBack)(v);  // В инверсной маске 1 заменяется на -1
        }

        int regularityAfter = Params.RegularityFunction(flipped);  // Значение регулярности после флиппинга (прямого)
        int regularityAfterInvMask = Params.RegularityFunction(flippedInvMask);  // Значение регулярности после флиппинга (с инверсной маской)

        CountGroup(count, regularityBefore, regularityAfter, regularityAfterInvMask);
    }

    private static void CountGroup(RsGroupsCalcResult count, int regularityBefore,
        int regularityAfter, int regularityAfterInvMask)
    {
        // Регулярность после флиппинга больше - группа обычная. Меньше - необычная. Равно - непригодная.
        count.Regulars += regularityAfter > regularityBefore ? 1 : 0;
        count.Singulars += regularityAfter < regularityBefore ? 1 : 0;
        count.RegularsWithInvertedMask += regularityAfterInvMask > regularityBefore ? 1 : 0;
        count.SingularsWithInvertedMask += regularityAfterInvMask < regularityBefore ? 1 : 0;

        count.GroupsNumber++;
    }

    // Решение RS-диаграммы
    internal static double CalculatePValue(RsGroupsCalcResult original, RsGroupsCalcResult inverted, Action<string>? writeToLog = null, bool verboseLog = false)
    {
        if (original.GroupsNumber <= 0 || inverted.GroupsNumber <= 0)
            throw new CalculationException("No complete pixel groups are available for RS estimation.");
        if (original.GroupsNumber != inverted.GroupsNumber)
            throw new CalculationException("Original and inverted RS group counts differ.");

        double d0 = original.Regulars - original.Singulars;
        double d0i = original.RegularsWithInvertedMask - original.SingularsWithInvertedMask;
        double d1 = inverted.Regulars - inverted.Singulars;
        double d1i = inverted.RegularsWithInvertedMask - inverted.SingularsWithInvertedMask;

        double a = 2 * (d1 + d0);
        double b = d0i - d1i - d1 - 3 * d0;
        double c = d0 - d0i;
        double discriminant = b * b - 4 * a * c;

        if (a == 0 && b == 0)
            throw new CalculationException(c == 0
                ? "RS equation is indeterminate: all coefficients are zero."
                : "RS equation has no solution: only a nonzero constant remains.");

        // При отрицательном дискриминанте считаем за 100%
        if (a != 0 && discriminant < 0)
        {
            writeToLog?.Invoke($"Negative discriminant ({discriminant}); relative message volume is estimated as 1.");
            return 1;
        }

        double root = SmallestRoot(a, b, c);

        if (verboseLog)
            writeToLog?.Invoke($"Groups={original.GroupsNumber}; d0={d0}; d0i={d0i}; d1={d1}; d1i={d1i}; root={root}");
        if (!double.IsFinite(root))
            throw new CalculationException("RS equation does not define a finite root.");
        if (root == .5)
            throw new CalculationException("RS message volume is undefined at root 0.5.");

        double volume = root / (root - .5);

        if (!double.IsFinite(volume))
            throw new CalculationException("RS message volume is not finite.");
        return Math.Clamp(volume, 0, 1);
    }

    internal static double SmallestRoot(double a, double b, double c)
    {
        if (!double.IsFinite(a) || !double.IsFinite(b) || !double.IsFinite(c))
            return double.NaN;
        if (a == 0)
            return b == 0 ? double.NaN : -c / b;

        double d = b * b - 4 * a * c;

        if (!double.IsFinite(d) || d < 0)
            return double.NaN;
        if (d == 0)
            return -b / (2 * a);

        double q = -.5 * (b + Math.CopySign(Math.Sqrt(d), b));
        double first = q / a;
        double second = c / q;

        return Math.Abs(first) < Math.Abs(second) ? first : second;
    }
}
