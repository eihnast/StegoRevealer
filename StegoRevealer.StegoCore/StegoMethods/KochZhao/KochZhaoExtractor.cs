using System.Collections;
using StegoRevealer.StegoCore.CommonLib;
using StegoRevealer.StegoCore.ImageHandlerLib;
using StegoRevealer.StegoCore.ImageHandlerLib.Blocks;
using StegoRevealer.StegoCore.ScMath;

namespace StegoRevealer.StegoCore.StegoMethods.KochZhao;

/// <summary>
/// Извлечение информации, скрытой по методу Коха-Жао
/// </summary>
public class KochZhaoExtractor : IExtractor
{
    /// <summary>
    /// Параметры метода Коха-Жао
    /// </summary>
    public KochZhaoParameters Params { get; set; }



    public KochZhaoExtractor(KochZhaoParameters kzParams)
    {
        Params = kzParams;
        Params.StegoOperation = StegoOperationType.Extracting;
    }

    public KochZhaoExtractor(ImageHandler img, int? seed = null, TraverseType traverseType = TraverseType.Horizontal, int threshold = 70)
    {
        Params = new KochZhaoParameters(img);
        Params.StegoOperation = StegoOperationType.Extracting;
        Params.Seed = seed;
        Params.TraverseType = traverseType;
        Params.Threshold = threshold;
    }


    /// <inheritdoc/>
    public IExtractResult Extract() => ExtractAlgorithm();

    /// <inheritdoc/>
    public IExtractResult Extract(IParams parameters)
    {
        KochZhaoExtractResult result = new();

        KochZhaoParameters? kzParams = parameters as KochZhaoParameters;
        if (kzParams is null)  // Не удалось привести к KochZhaoParameters
        {
            result.LogError("kzParams является null");
            return result;
        }

        // Замена параметров на переданные
        var oldKzParams = Params;
        Params = kzParams;

        try
        {
            return ExtractAlgorithm();
        }
        finally
        {
            Params = oldKzParams;  // Возврат параметров
        }
    }

    // Логика метода с текущими параметрами
    private KochZhaoExtractResult ExtractAlgorithm()
    {
        KochZhaoExtractResult result = new();
        result.LogInfo($"Запущен процесс извлечения из {Params.Image.ImgName}");

        List<bool> dataBitArray = new();  // Массив извлечённых данных

        // Доопределение параметров извлечения
        bool isRandomHiding = Params.Seed is not null;  // Вид скрытия: последовательный или псевдослучайный
        int usedBlocksNum = Params.ToExtractBitLength;  // Количество извлекаемых бит => блоков
        result.LogInfo($"Установлены параметры:\n\t" +
            $"isRandomHiding = {isRandomHiding}\n\tusedBlocksNum = {usedBlocksNum}");

        // Выбор типа итерации в зависимости от метода скрытия (последовательное / псевдослучайное)
        Func<ImageBlocks, BlocksTraverseOptions, int?, IEnumerable<byte[,]>> iterator
            = isRandomHiding ? BlocksTraverseHelper.GetForRandomAccessOneChannelBlocks : BlocksTraverseHelper.GetForLinearAccessOneChannelBlocks;

        int brokenBitsNum = 0;

        // Осуществление извлечения
        result.LogInfo("Запущен цикл извлечения");
        var traversalOptions = new BlocksTraverseOptions(Params);
        foreach (var block in iterator(Params.ImgBlocks, traversalOptions, usedBlocksNum))
        {
            var dctBlock = FrequencyViewTools.DctBlock(block, Params.BlockSize);
            bool? extractedBit = ExtractBitFromDctBlock(dctBlock);
            if (extractedBit.HasValue)
                dataBitArray.Add(extractedBit.Value);
            else
                brokenBitsNum++;
        }
        result.LogInfo("Завершён цикл извлечения");

        if (brokenBitsNum > 0)
        {
            result.LogInfo($"Блоков, из которых не удалось извлечь бит: {brokenBitsNum}");
            result.LogWarning("Не из всех блоков удалось успешно извлечь информацию");
        }

        // Преобразование извлечённых бит в текст
        result.ResultData = StringBitsTools.BitArrayToString(new BitArray(dataBitArray.ToArray()), linearBitArrays: true);
        result.LogInfo($"Объём извлечённой информации: {result.ResultData.Length} символов");

        result.LogInfo("Процесс извлечения завершён");
        return result;
    }

    /// <summary>
    /// Извлекает бит информации из блока ДКП
    /// </summary>
    /// <param name="dctBlock">Блок ДКП</param>
    private bool? ExtractBitFromDctBlock(double[,] dctBlock)
    {
        var coefValues = FrequencyViewTools.GetBlockCoeffs(dctBlock, Params.HidingCoeffs);  // Значения коэффициентов
        var difference = MathMethods.GetModulesDiff(coefValues);  // Разница коэффициентов

        // Извлечение бита
        bool? bit = null;  // Извлечение бита может быть неудачным
        if (difference > 0)
            bit = true;
        else if (difference < 0)
            bit = false;

        return bit;
    }
}
