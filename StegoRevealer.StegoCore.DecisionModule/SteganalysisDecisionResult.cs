namespace StegoRevealer.StegoCore.DecisionModule;

public class SteganalysisDecisionResult
{
    public bool IsHidingDetected { get; set; }
    public double Score { get; set; }
    public double? Probability { get; set; }
}
