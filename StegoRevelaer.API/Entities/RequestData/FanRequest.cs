using StegoRevealer.StegoCore.AnalysisMethods.FanAnalysis;
using StegoRevealer.StegoCore.ImageHandlerLib;

namespace StegoRevelaer.API.Entities.RequestData;

public class FanRequest : BaseAnalysisRequest
{
    public double Threshold { get; set; } = FanParameters.DefaultThreshold;

    public FanParameters CreateParameters(ImageHandler imgHandler)
    {
        var parameters = new FanParameters(imgHandler)
        {
            Threshold = Threshold
        };

        parameters.Validate();
        return parameters;
    }
}
