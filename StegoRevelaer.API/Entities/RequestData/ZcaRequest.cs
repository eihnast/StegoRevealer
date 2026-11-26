using StegoRevealer.StegoCore.AnalysisMethods.ZhilkinCompressionAnalysis;
using StegoRevealer.StegoCore.ImageHandlerLib;

namespace StegoRevelaer.API.Entities.RequestData;

public class ZcaRequest : BaseAnalysisRequest
{
    public bool UseAutomaticBlockSize { get; set; } = true;
    public int AutomaticTargetBlockCount { get; set; } = 1024;
    public int MinimumAutomaticBlockSize { get; set; } = 16;
    public int MaximumAutomaticBlockSize { get; set; } = 64;

    public ImgChannel[] Channels { get; set; }
        = new ImgChannel[] { ImgChannel.Red, ImgChannel.Green, ImgChannel.Blue };
    public double CompressionDifferenceThreshold { get; set; } = 0.024;
    public bool CombineChannels { get; set; } = true;
    public CompressingAlgorithm CompressingAlgorithm { get; set; } = CompressingAlgorithm.ZIP;
    public int? RandomSeed { get; set; }
    public int? BlockWidth { get; set; }
    public int? BlockHeight { get; set; }

    public ZcaParameters CreateParameters(ImageHandler imgHandler)
    {
        var parameters = new ZcaParameters(imgHandler)
        {
            UseAutomaticBlockSize = UseAutomaticBlockSize,
            AutomaticTargetBlockCount = AutomaticTargetBlockCount,
            MinimumAutomaticBlockSize = MinimumAutomaticBlockSize,
            MaximumAutomaticBlockSize = MaximumAutomaticBlockSize,
            CompressionDifferenceThreshold = CompressionDifferenceThreshold,
            CombineChannels = CombineChannels,
            CompressingAlgorithm = CompressingAlgorithm,
            RandomSeed = RandomSeed
        };

        parameters.Channels.Clear();
        if (Channels is null)
            throw new ArgumentNullException(nameof(Channels));

        parameters.Channels.AddRange(Channels);

        parameters.BlockWidth = BlockWidth ?? 16;
        parameters.BlockHeight = BlockHeight ?? 16;

        parameters.Validate();

        return parameters;
    }
}
