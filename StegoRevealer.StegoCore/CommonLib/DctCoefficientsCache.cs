using System.Collections.Concurrent;
using StegoRevealer.StegoCore.CommonLib.ScTypes;
using StegoRevealer.StegoCore.ImageHandlerLib;
using StegoRevealer.StegoCore.ScMath;

namespace StegoRevealer.StegoCore.CommonLib;

// Кэш коэффициентов матриц ДКП (хранит только запрошенные коэффициенты)
internal sealed class DctCoefficientsCache
{
    private readonly ImageHandler _image;

    internal DctCoefficientsCache(ImageHandler image)
    {
        _image = image;
    }

    private readonly object _cacheLock = new();
    private readonly ConcurrentDictionary<(int Channel, int Y, int X), double[]> _cachedValues = new();
    // Y, X - индексы в блоке ДКП, в массиве последовательно по блокам храним значения

    internal int BlocksInRow => _image.Width / 8;
    internal int BlocksCount => BlocksInRow * (_image.Height / 8);

    internal static DctCoefficientsCache GetOrCreate(ImageHandler image) => 
        AnalysisSession.GetOrCreateCachedValue(image.GetScImage(), "dct8", () => new DctCoefficientsCache(image));

    internal void Enrich(IEnumerable<ImgChannel> channels, IEnumerable<ScIndexPair> pairs)
    {
        var coords = pairs.SelectMany(p => new[] { (Y: p.FirstIndex, X: p.SecondIndex), (Y: p.SecondIndex, X: p.FirstIndex) }).Distinct().ToArray();

        if (coords.Any(p => p.Y < 0 || p.Y >= 8 || p.X < 0 || p.X >= 8))
            throw new ArgumentOutOfRangeException(nameof(pairs));

        lock (_cacheLock)
        {
            foreach (var channel in channels)
            {
                // Проверяем, есть ли уже в кэше
                var missingInCache = coords.Where(p => !_cachedValues.ContainsKey(((int)channel, p.Y, p.X))).ToArray();
                if (missingInCache.Length == 0)
                    continue;

                var output = missingInCache.Select(_ => new double[BlocksCount]).ToArray();
                AnalysisParallel.ExecuteInParts(_image.Height / 8, (start, end) =>
                {
                    // Идём по строчкам матрицы блоков
                    var block = new double[8, 8];
                    for (int by = start; by < end; by++)
                    {
                        AnalysisSession.CancellationToken.ThrowIfCancellationRequested();
                        for (int bx = 0; bx < BlocksInRow; bx++)
                        {
                            // Вытаскиваем значения самого блока
                            for (int y = 0; y < 8; y++)
                            {
                                var row = _image.GetScImage().GetPixelRow(by * 8 + y);
                                for (int x = 0; x < 8; x++)
                                {
                                    int value = row[bx * 8 + x][(int)channel];
                                    block[y, x] = value;
                                }
                            }

                            MathMethods.Dct(block);
                            for (int k = 0; k < missingInCache.Length; k++)
                                output[k][by * BlocksInRow + bx] = block[missingInCache[k].Y, missingInCache[k].X];
                        }
                    }

                    return 0;  // Пишем сразу в output
                }, minPartSize: 1);

                for (int k = 0; k < missingInCache.Length; k++)
                    _cachedValues[((int)channel, missingInCache[k].Y, missingInCache[k].X)] = output[k];
            }
        }
    }

    // Возвращает сохранённые значения коэффициентов
    internal (double First, double Second) GetPairValues(int channel, int linearBlockIndex, ScIndexPair pair)
    {
        double first = _cachedValues[(channel, pair.FirstIndex, pair.SecondIndex)][linearBlockIndex];
        double second = _cachedValues[(channel, pair.SecondIndex, pair.FirstIndex)][linearBlockIndex];
        return (first, second);
    }
}
