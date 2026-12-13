using StegoRevealer.StegoCore.AnalysisMethods.ZhilkinCompressionAnalysis;
using StegoRevealer.StegoCore.CommonLib.ScTypes;
using StegoRevealer.StegoCore.ImageHandlerLib;
using StegoRevealer.UI.Lib.ParamsHelpers;

namespace StegoRevealer.UI.Lib.MethodsHelper;

/// <summary>
/// DTO для параметров стегоаналитического ZCA: 
/// <see cref="ZcaParameters"/>
/// </summary>
public class ZcaParamsDto : IParamsDto<ZcaParameters>
{
    public double CompressionDifferenceThreshold { get; set; } = 0.008;

    public bool CombineChannels { get; set; } = true;

    public CompressingAlgorithm CompressingAlgorithm { get; set; } = CompressingAlgorithm.ZIP;

    public UniqueList<ImgChannel> Channels { get; set; }
        = new UniqueList<ImgChannel> { ImgChannel.Red, ImgChannel.Green, ImgChannel.Blue };

    public bool UseAutomaticBlockSize { get; set; } = false;

    public int AutomaticTargetBlockCount { get; set; } = 1024;

    public int MinimumAutomaticBlockSize { get; set; } = 16;

    public int MaximumAutomaticBlockSize { get; set; } = 64;

    public int? RandomSeed { get; set; }

    public int BlockWidth { get; set; } = 16;
    public int BlockHeight { get; set; } = 16;

    public ZcaParamsDto() { }

    public ZcaParamsDto(ZcaParameters parameters)
    {
        Channels = new();
        foreach (var channel in parameters.Channels)
            Channels.Add(channel);

        BlockHeight = parameters.BlockHeight;
        BlockWidth = parameters.BlockWidth;

        CompressionDifferenceThreshold = parameters.CompressionDifferenceThreshold;
        CombineChannels = parameters.CombineChannels;
        CompressingAlgorithm = parameters.CompressingAlgorithm;

        UseAutomaticBlockSize = parameters.UseAutomaticBlockSize;
        AutomaticTargetBlockCount = parameters.AutomaticTargetBlockCount;
        MinimumAutomaticBlockSize = parameters.MinimumAutomaticBlockSize;
        MaximumAutomaticBlockSize = parameters.MaximumAutomaticBlockSize;
        RandomSeed = parameters.RandomSeed;
    }

    /// <inheritdoc/>
    public void FillParameters(ref ZcaParameters parameters)
    {
        if (parameters is null)
            return;

        parameters.Channels.Clear();
        foreach (var channel in Channels)
            parameters.Channels.Add(channel);

        parameters.BlockHeight = BlockHeight;
        parameters.BlockWidth = BlockWidth;

        parameters.CompressionDifferenceThreshold = CompressionDifferenceThreshold;
        parameters.CombineChannels = CombineChannels;
        parameters.CompressingAlgorithm = CompressingAlgorithm;

        parameters.UseAutomaticBlockSize = UseAutomaticBlockSize;
        parameters.AutomaticTargetBlockCount = AutomaticTargetBlockCount;
        parameters.MinimumAutomaticBlockSize = MinimumAutomaticBlockSize;
        parameters.MaximumAutomaticBlockSize = MaximumAutomaticBlockSize;
        parameters.RandomSeed = RandomSeed;

    }
}
