namespace RiskService.Persistence;

internal sealed class RiskAssessmentRecord
{
    public const int MaxClaimIdLength = 128;

    public long Id { get; init; }
    public required string ClaimId { get; init; }
    public int AnalysisRound { get; init; }
    public required string RulesVersion { get; init; }
    public required byte[] InputFingerprint { get; init; }
    public required string InputFacts { get; init; }
    public int ScoreHundredths { get; init; }
    public bool AutoEligible { get; init; }
    public required string Reasons { get; init; }
    public DateTimeOffset EvaluatedAt { get; init; }
}
