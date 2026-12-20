using StegoRevealer.StegoCore.CommonLib;
using StegoRevealer.StegoCore.CommonLib.ScTypes;
using StegoRevealer.StegoCore.ImageHandlerLib;
using StegoRevealer.StegoCore.StegoMethods.KochZhao;

namespace StegoRevealer.StegoCore.AnalysisMethods.KochZhaoAnalysis;

/// <summary>
/// Параметры стегоанализа метода Коха-Жао
/// </summary>
public class KzhaParameters
{
    /// <summary>
    /// Изображение
    /// </summary>
    public ImageHandler Image { get; set; }

    /// <summary>
    /// Способ поиска ступенчатой области
    /// </summary>
    public KzhaSearchMethod SearchMethod { get; set; } = KzhaSearchMethod.Hybrid;

    /// <summary>
    /// Анализируемые каналы
    /// </summary>
    public UniqueList<ImgChannel> Channels { get; }
        = new UniqueList<ImgChannel> { ImgChannel.Blue };

    /// <summary>
    /// Минимальный порог разницы коэффициентов скрытия, превышение которого будет считаться сигналом о наличии скрытой информации
    /// </summary>
    public double Threshold { get; set; } = 20;

    /// <summary>
    /// Порог отсечки для массива значений разности между dct-коэффициентами<br/>
    /// (домножается на максимальное значение из последовательности C, что служит порогом определения подозрительной последовательности)<br/>
    /// Используется в StegAnalyzer и Hybrid (после медианы)
    /// </summary>
    public double CutCoefficient { get; set; } = 0.35;

    /// <summary>
    /// Анализируемые коэффициенты матрицы ДКП
    /// </summary>
    public List<ScIndexPair> AnalysisCoeffs { get; set; } = new()
    {
        HidingCoefficients.Coeff34,
        HidingCoefficients.Coeff35,
        HidingCoefficients.Coeff45
    };

    /// <summary>
    /// Вычислять все 64 коэффициента ДКП блока<br/>
    /// Если отключено - вычисляются только коэффициенты для пар из AnalysisCoeffs и их симметричные
    /// </summary>
    public bool CalculateAllDctCoeffs { get; set; } = false;

    /// <summary>
    /// Возвращает линейный размер блока матрицы ДКП
    /// </summary>
    public int BlockSize { get; } = 8;

    /// <summary>
    /// Пробовать извлечь информацию автоматически
    /// </summary>
    public bool TryToExtract { get; set; } = true;

    /// <summary>
    /// Включить логирование полных последовательностей cSequence
    /// </summary>
    public bool LoggingCSequences { get; set; } = false;

    /// <summary>
    /// Тип обхода матрицы блоков
    /// </summary>
    public TraverseType TraverseType { get; set; } = TraverseType.Horizontal;


    public KzhaParameters(ImageHandler image)
    {
        Image = image;
    }

    /// <summary>Совпадают ли параметры поиска и извлечения для совместного анализа</summary>
    internal bool HasSameSettings(KzhaParameters other)
    {
        return ReferenceEquals(Image.GetScImage(), other.Image.GetScImage()) &&
            Channels.SequenceEqual(other.Channels) && Threshold == other.Threshold &&
            CutCoefficient == other.CutCoefficient && SearchMethod == other.SearchMethod &&
            TraverseType == other.TraverseType && CalculateAllDctCoeffs == other.CalculateAllDctCoeffs &&
            TryToExtract == other.TryToExtract && LoggingCSequences == other.LoggingCSequences &&
            AnalysisCoeffs.Select(p => (p.FirstIndex, p.SecondIndex)).SequenceEqual(
                other.AnalysisCoeffs.Select(p => (p.FirstIndex, p.SecondIndex)));
    }
}
