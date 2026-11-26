using StegoRevealer.StegoCore.AnalysisMethods.KochZhaoAnalysis;
using StegoRevealer.StegoCore.CommonLib;
using StegoRevealer.StegoCore.CommonLib.ScTypes;
using StegoRevealer.StegoCore.ImageHandlerLib;
using StegoRevealer.StegoCore.StegoMethods.KochZhao;
using StegoRevealer.UI.Lib.ParamsHelpers;
using System.Collections.Generic;

namespace StegoRevealer.UI.Lib.MethodsHelper;

/// <summary>
/// DTO для параметров алгоритма стегоанализа метода Коха-Жао: 
/// <see cref="KzhaParameters"/>
/// </summary>
public class KzhaParamsDto : IParamsDto<KzhaParameters>
{
    public UniqueList<ImgChannel> Channels { get; set; } = new UniqueList<ImgChannel> { ImgChannel.Blue };

    public double Threshold { get; set; } = 20;

    public KzhaSearchMethod SearchMethod { get; set; } = KzhaSearchMethod.Hybrid;

    public double CutCoefficient { get; set; } = 0.35;

    public List<ScIndexPair> AnalysisCoeffs { get; set; } = new()
    {
        HidingCoefficients.Coeff34,
        HidingCoefficients.Coeff35,
        HidingCoefficients.Coeff45
    };

    public bool TryToExtract { get; set; } = true;

    public TraverseType TraverseType { get; set; } = TraverseType.Horizontal;


    public KzhaParamsDto() { }

    public KzhaParamsDto(KzhaParameters parameters)
    {
        Channels = new();
        foreach (var channel in parameters.Channels)
            Channels.Add(channel);

        SearchMethod = parameters.SearchMethod;
        Threshold = parameters.Threshold;
        CutCoefficient = parameters.CutCoefficient;

        AnalysisCoeffs = new();
        foreach (var coeff in parameters.AnalysisCoeffs)
            AnalysisCoeffs.Add(coeff);

        TryToExtract = parameters.TryToExtract;
        TraverseType = parameters.TraverseType;
    }

    /// <inheritdoc/>
    public void FillParameters(ref KzhaParameters parameters)
    {
        if (parameters is null)
            return;

        parameters.Channels.Clear();
        foreach (var channel in Channels)
            parameters.Channels.Add(channel);

        parameters.SearchMethod = SearchMethod;
        parameters.Threshold = Threshold;
        parameters.CutCoefficient = CutCoefficient;

        parameters.AnalysisCoeffs = new();
        foreach (var coeff in AnalysisCoeffs)
            parameters.AnalysisCoeffs.Add(coeff);

        parameters.TryToExtract = TryToExtract;
        parameters.TraverseType = TraverseType;
    }
}
