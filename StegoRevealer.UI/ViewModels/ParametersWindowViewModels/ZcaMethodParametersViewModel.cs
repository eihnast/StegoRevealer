using ReactiveUI;
using StegoRevealer.StegoCore.AnalysisMethods.ZhilkinCompressionAnalysis;
using StegoRevealer.StegoCore.ImageHandlerLib;
using StegoRevealer.UI.Lib.Interfaces;
using StegoRevealer.UI.Lib.MethodsHelper;
using StegoRevealer.UI.Tools.MvvmTools;
using StegoRevealer.UI.ViewModels.BaseViewModels;
using System.Reactive;

namespace StegoRevealer.UI.ViewModels.ParametersWindowViewModels;

public class ZcaMethodParametersViewModel : ParametersWindowViewModelBaseChild, IParametersViewModel
{
    public ZcaMethodParametersViewModel(ParametersWindowViewModel rootViewModel, InstancesListAccessor viewModelsList) : base(rootViewModel, viewModelsList) { }

    [Experimental]
    public ZcaMethodParametersViewModel() : base() { }

    private ZcaParamsDto _parameters = new ZcaParamsDto();

    public void SetParameters(object parameters)
    {
        var zcaParameters = parameters as ZcaParameters;
        if (zcaParameters is null)
            return;

        ZcaParamsDto zcaParamsDto = new ZcaParamsDto(zcaParameters);

        _parameters = zcaParamsDto;
        UseAutomaticBlockSize = zcaParamsDto.UseAutomaticBlockSize;

        CompressionDifferenceThresholdValue = zcaParamsDto.CompressionDifferenceThreshold;

        ChannelRedChecked = zcaParamsDto.Channels.Contains(ImgChannel.Red);
        ChannelGreenChecked = zcaParamsDto.Channels.Contains(ImgChannel.Green);
        ChannelBlueChecked = zcaParamsDto.Channels.Contains(ImgChannel.Blue);

        BlockWidthValue = zcaParamsDto.BlockWidth;
        BlockHeightValue = zcaParamsDto.BlockHeight;

        CompressingAlgorithmZip = zcaParamsDto.CompressingAlgorithm is CompressingAlgorithm.ZIP;
        CompressingAlgorithmBZip2 = zcaParamsDto.CompressingAlgorithm is CompressingAlgorithm.BZIP2;
        CompressingAlgorithmGZip = zcaParamsDto.CompressingAlgorithm is CompressingAlgorithm.GZIP;

        CombineChannels = zcaParamsDto.CombineChannels;
    }

    public object CollectParameters()
    {
        ZcaParamsDto result = new ZcaParamsDto
        {
            UseAutomaticBlockSize = UseAutomaticBlockSize,
            AutomaticTargetBlockCount = _parameters.AutomaticTargetBlockCount,
            MinimumAutomaticBlockSize = _parameters.MinimumAutomaticBlockSize,
            MaximumAutomaticBlockSize = _parameters.MaximumAutomaticBlockSize,
            RandomSeed = _parameters.RandomSeed
        };

        result.CompressionDifferenceThreshold = CompressionDifferenceThresholdValue;

        result.Channels = new();
        if (ChannelRedChecked)
            result.Channels.Add(ImgChannel.Red);
        if (ChannelGreenChecked)
            result.Channels.Add(ImgChannel.Green);
        if (ChannelBlueChecked)
            result.Channels.Add(ImgChannel.Blue);

        result.BlockWidth = BlockWidthValue;
        result.BlockHeight = BlockHeightValue;

        result.CombineChannels = CombineChannels;

        result.CompressingAlgorithm = CompressingAlgorithm.ZIP;
        if (!CompressingAlgorithmZip && !CompressingAlgorithmGZip && CompressingAlgorithmBZip2)
            result.CompressingAlgorithm = CompressingAlgorithm.BZIP2;
        else if (!CompressingAlgorithmZip && !CompressingAlgorithmBZip2 && CompressingAlgorithmGZip)
            result.CompressingAlgorithm = CompressingAlgorithm.GZIP;

        return result;
    }


    // Поля - параметры

    private bool _channelRedChecked = true;
    public bool ChannelRedChecked
    {
        get => _channelRedChecked;
        set => this.RaiseAndSetIfChanged(ref _channelRedChecked, value);
    }

    private bool _channelGreenChecked = true;
    public bool ChannelGreenChecked
    {
        get => _channelGreenChecked;
        set => this.RaiseAndSetIfChanged(ref _channelGreenChecked, value);
    }

    private bool _channelBlueChecked = true;
    public bool ChannelBlueChecked
    {
        get => _channelBlueChecked;
        set => this.RaiseAndSetIfChanged(ref _channelBlueChecked, value);
    }

    private bool _useAutomaticBlockSize = false;
    public bool UseAutomaticBlockSize
    {
        get => _useAutomaticBlockSize;
        set
        {
            this.RaiseAndSetIfChanged(ref _useAutomaticBlockSize, value);
            this.RaisePropertyChanged(nameof(IsManualBlockSize));
        }
    }

    public bool IsManualBlockSize => !UseAutomaticBlockSize;

    private int _blockWidthValue = 16;
    public int BlockWidthValue
    {
        get => _blockWidthValue;
        set => this.RaiseAndSetIfChanged(ref _blockWidthValue, value);
    }

    private int _blockHeightValue = 16;
    public int BlockHeightValue
    {
        get => _blockHeightValue;
        set => this.RaiseAndSetIfChanged(ref _blockHeightValue, value);
    }

    private double _compressionDifferenceThresholdValue = 0.008;
    public double CompressionDifferenceThresholdValue
    {
        get => _compressionDifferenceThresholdValue;
        set => this.RaiseAndSetIfChanged(ref _compressionDifferenceThresholdValue, value);
    }

    private bool _compressingAlgorithmZip = true;
    public bool CompressingAlgorithmZip
    {
        get => _compressingAlgorithmZip;
        set => this.RaiseAndSetIfChanged(ref _compressingAlgorithmZip, value);
    }

    private bool _compressingAlgorithmBZip2 = false;
    public bool CompressingAlgorithmBZip2
    {
        get => _compressingAlgorithmBZip2;
        set => this.RaiseAndSetIfChanged(ref _compressingAlgorithmBZip2, value);
    }

    private bool _compressingAlgorithmGZip = false;
    public bool CompressingAlgorithmGZip
    {
        get => _compressingAlgorithmGZip;
        set => this.RaiseAndSetIfChanged(ref _compressingAlgorithmGZip, value);
    }

    private bool _combineChannels = true;
    public bool CombineChannels
    {
        get => _combineChannels;
        set => this.RaiseAndSetIfChanged(ref _combineChannels, value);
    }
}
