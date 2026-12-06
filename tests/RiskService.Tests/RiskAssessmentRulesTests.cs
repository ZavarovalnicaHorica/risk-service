using Google.Protobuf;
using Horica.Risk.V1;
using RiskService.Assessment;
using Xunit;

namespace RiskService.Tests;

public sealed class RiskAssessmentRulesTests
{
    [Theory]
    [InlineData(12000L)]
    [InlineData(30000L)]
    public void Evaluate_AllChecksPass_IsAdvisoryEligible(long amountMinorUnits)
    {
        var request = CreateRequest(amountMinorUnits: amountMinorUnits);

        AssertEvaluation(request, 5, true, "ALL_CHECKS_PASSED");
    }

    [Theory]
    [InlineData(30001L)]
    [InlineData(long.MaxValue)]
    public void Evaluate_AmountOverLimit_AddsAmountPenalty(long amountMinorUnits)
    {
        var request = CreateRequest(amountMinorUnits: amountMinorUnits);

        AssertEvaluation(request, 30, false, "AMOUNT_ABOVE_LIMIT");
    }

    [Theory]
    [InlineData(false, "POLICY_INVALID")]
    [InlineData(null, "POLICY_VALIDITY_UNKNOWN")]
    public void Evaluate_UnconfirmedPolicyValidity_AddsPolicyPenalty(bool? policyValid, string reason)
    {
        var request = CreateRequest(policyValid: policyValid);

        AssertEvaluation(request, 60, false, reason);
    }

    [Theory]
    [InlineData(false, "POLICY_NOT_COVERED")]
    [InlineData(null, "POLICY_COVERAGE_UNKNOWN")]
    public void Evaluate_UnconfirmedPolicyCoverage_AddsPolicyPenalty(bool? covered, string reason)
    {
        var request = CreateRequest(covered: covered);

        AssertEvaluation(request, 60, false, reason);
    }

    [Fact]
    public void Evaluate_BothPolicyChecksFail_AddsPolicyPenaltyOnceAndReturnsBothReasons()
    {
        var request = CreateRequest(policyValid: false, covered: false);

        AssertEvaluation(request, 60, false, "POLICY_INVALID", "POLICY_NOT_COVERED");
    }

    [Theory]
    [InlineData(null, true, "EVIDENCE_PRESENCE_UNKNOWN")]
    [InlineData(true, null, "EVIDENCE_COMPLETENESS_UNKNOWN")]
    public void Evaluate_MissingPrerequisite_AddsEvidencePenaltyWithoutConflict(
        bool? evidencePresent, bool? documentsComplete, string reason)
    {
        var request = CreateRequest(evidencePresent: evidencePresent, documentsComplete: documentsComplete);

        AssertEvaluation(request, 35, false, reason);
    }

    [Theory]
    [MemberData(nameof(ContradictoryEvidence))]
    public void Evaluate_ContradictoryEvidence_KeepsRawFactsAndAppendsConflictReason(
        bool? evidencePresent, bool? documentsComplete, bool evidenceVerified, string[] reasonCodes)
    {
        var request = CreateRequest(
            evidencePresent: evidencePresent,
            documentsComplete: documentsComplete,
            evidenceVerified: evidenceVerified);

        AssertEvaluation(request, 35, false, reasonCodes);
    }

    public static TheoryData<bool?, bool?, bool, string[]> ContradictoryEvidence => new()
    {
        { false, true, false, ["EVIDENCE_MISSING", "EVIDENCE_NOT_VERIFIED", "EVIDENCE_FACTS_INCONSISTENT"] },
        { false, null, true, ["EVIDENCE_MISSING", "EVIDENCE_COMPLETENESS_UNKNOWN", "EVIDENCE_FACTS_INCONSISTENT"] },
        { true, false, true, ["DOCUMENTS_INCOMPLETE", "EVIDENCE_FACTS_INCONSISTENT"] }
    };

    [Fact]
    public void Evaluate_OverlappingContradictions_AppendOneConflictReason()
    {
        var request = CreateRequest(evidencePresent: false, documentsComplete: true, evidenceVerified: true);

        AssertEvaluation(request, 35, false, "EVIDENCE_MISSING", "EVIDENCE_FACTS_INCONSISTENT");
    }

    [Theory]
    [InlineData(false, "EVIDENCE_NOT_VERIFIED")]
    [InlineData(null, "EVIDENCE_VERIFICATION_UNKNOWN")]
    public void Evaluate_UnconfirmedVerification_ReachesRiskLimitWithoutEligibility(bool? evidenceVerified, string reason)
    {
        var request = CreateRequest(evidenceVerified: evidenceVerified);

        AssertEvaluation(request, 20, false, reason);
    }

    [Fact]
    public void Evaluate_AllEvidenceChecksFail_CountsOnlyPresenceOrCompletenessPenalty()
    {
        var request = CreateRequest(evidencePresent: false, documentsComplete: false, evidenceVerified: false);

        AssertEvaluation(request, 35, false, "EVIDENCE_MISSING", "DOCUMENTS_INCOMPLETE", "EVIDENCE_NOT_VERIFIED");
    }

    [Fact]
    public void Evaluate_EntireFactGroupsMissing_KeepsGroupsAbsentAndTreatsFactsAsUnknown()
    {
        var request = CreateRequest();
        request.Policy = null;
        request.Evidence = null;

        AssertEvaluation(
            request, 90, false,
            "POLICY_VALIDITY_UNKNOWN", "POLICY_COVERAGE_UNKNOWN", "EVIDENCE_PRESENCE_UNKNOWN",
            "EVIDENCE_COMPLETENESS_UNKNOWN", "EVIDENCE_VERIFICATION_UNKNOWN");
    }

    [Fact]
    public void Evaluate_CombinedPenalties_CapsScoreAndReturnsReasonsInOrder()
    {
        var request = CreateRequest(
            amountMinorUnits: 30001,
            policyValid: false,
            covered: null,
            evidencePresent: null,
            documentsComplete: false,
            evidenceVerified: null);

        AssertEvaluation(
            request, 100, false,
            "POLICY_INVALID", "POLICY_COVERAGE_UNKNOWN", "AMOUNT_ABOVE_LIMIT", "EVIDENCE_PRESENCE_UNKNOWN",
            "DOCUMENTS_INCOMPLETE", "EVIDENCE_VERIFICATION_UNKNOWN");
    }

    [Fact]
    public void Evaluate_EquivalentInputs_ProduceIdenticalResponsesWithoutChangingInputs()
    {
        var original = CreateRequest(amountMinorUnits: 30001, covered: null, documentsComplete: false);
        var firstInput = original.Clone();
        var secondInput = original.Clone();

        var first = RiskAssessmentRules.Evaluate(firstInput);
        var second = RiskAssessmentRules.Evaluate(secondInput);

        Assert.Equal(first, second);
        Assert.Equal(original, firstInput);
        Assert.Equal(original, secondInput);
    }

    [Fact]
    public void Evaluate_ProtobufRoundTrip_PreservesExactScoreAndOptionalFactPresence()
    {
        var request = CreateRequest(policyValid: false, covered: null, evidencePresent: null);
        var response = RiskAssessmentRules.Evaluate(request);

        var decoded = EvaluateRiskResponse.Parser.ParseFrom(response.ToByteArray());

        Assert.Equal(7, EvaluateRiskResponse.ScoreHundredthsFieldNumber);
        Assert.Equal(8, EvaluateRiskResponse.RecommendationFieldNumber);
        Assert.Equal(response, decoded);
        Assert.True(decoded.HasScoreHundredths);
        Assert.Equal(90u, decoded.ScoreHundredths);
        Assert.True(decoded.HasScore);
        Assert.Equal(0.90, decoded.Score);
        Assert.Equal(RiskRecommendation.ManualReview, decoded.Recommendation);
        Assert.True(decoded.HasAutoEligible);
        Assert.False(decoded.AutoEligible);
        Assert.True(decoded.Policy.HasPolicyValid);
        Assert.False(decoded.Policy.PolicyValid);
        Assert.False(decoded.Policy.HasCovered);
        Assert.False(decoded.Evidence.HasEvidencePresent);
    }

    [Fact]
    public void ScoreHundredths_ProtobufRoundTrip_DistinguishesZeroFromOmission()
    {
        var noExactScore = new EvaluateRiskResponse();
        var exactZero = new EvaluateRiskResponse { ScoreHundredths = 0 };

        var decodedOmission = EvaluateRiskResponse.Parser.ParseFrom(noExactScore.ToByteArray());
        var decodedZero = EvaluateRiskResponse.Parser.ParseFrom(exactZero.ToByteArray());

        Assert.False(decodedOmission.HasScoreHundredths);
        Assert.True(decodedZero.HasScoreHundredths);
        Assert.Equal(0u, decodedZero.ScoreHundredths);
    }

    private static void AssertEvaluation(
        EvaluateRiskRequest request, uint scoreHundredths, bool autoEligible, params string[] reasonCodes)
    {
        var response = RiskAssessmentRules.Evaluate(request);

        Assert.True(response.HasScoreHundredths);
        Assert.Equal(scoreHundredths, response.ScoreHundredths);
        Assert.True(response.HasScore);
        Assert.Equal(scoreHundredths / 100d, response.Score);
        Assert.True(response.HasAutoEligible);
        Assert.Equal(autoEligible, response.AutoEligible);
        Assert.Equal(autoEligible ? RiskRecommendation.AutoEligible : RiskRecommendation.ManualReview, response.Recommendation);
        Assert.True(response.HasRulesVersion);
        Assert.Equal("risk-v2", response.RulesVersion);
        Assert.Equal(reasonCodes, response.Reasons.Select(reason => reason.Code));
        Assert.All(response.Reasons, reason => Assert.False(string.IsNullOrWhiteSpace(reason.Description)));
        Assert.Equal(request.Policy, response.Policy);
        Assert.Equal(request.Evidence, response.Evidence);
    }

    private static EvaluateRiskRequest CreateRequest(
        long amountMinorUnits = 12000,
        bool? policyValid = true,
        bool? covered = true,
        bool? evidencePresent = true,
        bool? documentsComplete = true,
        bool? evidenceVerified = true)
    {
        var policy = new PolicyFacts();
        if (policyValid.HasValue)
        {
            policy.PolicyValid = policyValid.Value;
        }

        if (covered.HasValue)
        {
            policy.Covered = covered.Value;
        }

        var evidence = new EvidenceFacts();
        if (evidencePresent.HasValue)
        {
            evidence.EvidencePresent = evidencePresent.Value;
        }

        if (documentsComplete.HasValue)
        {
            evidence.DocumentsComplete = documentsComplete.Value;
        }

        if (evidenceVerified.HasValue)
        {
            evidence.EvidenceVerified = evidenceVerified.Value;
        }

        return new EvaluateRiskRequest
        {
            ClaimId = "RISK-LOCAL-001",
            AnalysisRound = 1,
            Amount = new ClaimAmount { AmountMinorUnits = amountMinorUnits, CurrencyCode = "EUR" },
            Policy = policy,
            Evidence = evidence
        };
    }
}
