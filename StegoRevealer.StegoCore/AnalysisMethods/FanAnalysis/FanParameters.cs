using StegoRevealer.StegoCore.ImageHandlerLib;

namespace StegoRevealer.StegoCore.AnalysisMethods.FanAnalysis;

/// <summary>
/// Параметры стегоанализа FAN по совместным гистограммам RGB
/// </summary>
public class FanParameters
{
    /// <summary>
    /// Порог на основе данных обучения.
    /// </summary>
    public static double DefaultThreshold => FanTrainingModel.DefaultThreshold;

    /// <summary>
    /// Изображение
    /// </summary>
    public ImageHandler Image { get; set; }

    /// <summary>
    /// Порог отношения p(COM|stego) / p(COM|cover).
    /// При 1 классы имеют равные вероятности; больший порог уменьшает число обнаружений.
    /// </summary>
    public double Threshold { get; set; } = DefaultThreshold;

    public FanParameters(ImageHandler image)
    {
        ArgumentNullException.ThrowIfNull(image);
        Image = image;
    }

    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Image);
        if (!double.IsFinite(Threshold) || Threshold <= 0)
            throw new ArgumentOutOfRangeException(nameof(Threshold), "The likelihood ratio threshold must be finite and positive.");
    }
}
