using Horica.Risk.V1;

namespace RiskService.Assessment;

internal static class RiskAssessmentRules
{
    private const int BasePoints = 5;
    private const int PolicyPenalty = 55;
    private const int AmountPenalty = 25;
    private const int IncompleteEvidencePenalty = 30;
    private const int UnverifiedEvidencePenalty = 15;
    private const int PointsPerUnit = 100;
    private const int AutomaticRiskLimit = 20;
    private const long AutomaticAmountLimitInCents = 30_000;
    private const string RulesVersion = "risk-v2";

    public static EvaluateRiskResponse Evaluate(EvaluateRiskRequest request)
    {
        var response = new EvaluateRiskResponse
        {
            Policy = request.Policy,
            Evidence = request.Evidence,
            RulesVersion = RulesVersion
        };

        var points = BasePoints;
        points += EvaluatePolicy(request.Policy, response.Reasons);
        points += EvaluateAmount(request.Amount.AmountMinorUnits, response.Reasons);
        points += EvaluateEvidence(request.Evidence, response.Reasons);
        points = Math.Clamp(points, 0, PointsPerUnit);

        response.ScoreHundredths = (uint)points;
        response.Score = response.ScoreHundredths / (double)PointsPerUnit;
        response.AutoEligible = response.Reasons.Count == 0 && points <= AutomaticRiskLimit;
        response.Recommendation = response.AutoEligible
            ? RiskRecommendation.AutoEligible
            : RiskRecommendation.ManualReview;
        if (response.AutoEligible)
        {
            response.Reasons.Add(new RiskReason
            {
                Code = "ALL_CHECKS_PASSED",
                Description = "All risk checks passed."
            });
        }

        return response;
    }

    private static int EvaluatePolicy(PolicyFacts? policy, ICollection<RiskReason> reasons)
    {
        var valid = Confirm(
            policy?.HasPolicyValid == true ? policy.PolicyValid : null,
            reasons,
            "POLICY_INVALID", "The policy was not valid on the incident date.",
            "POLICY_VALIDITY_UNKNOWN", "Policy validity on the incident date is unknown.");
        var covered = Confirm(
            policy?.HasCovered == true ? policy.Covered : null,
            reasons,
            "POLICY_NOT_COVERED", "The policy does not cover the incident.",
            "POLICY_COVERAGE_UNKNOWN", "Coverage for the incident is unknown.");

        return valid && covered ? 0 : PolicyPenalty;
    }

    private static int EvaluateAmount(long amountInCents, ICollection<RiskReason> reasons)
    {
        if (amountInCents <= AutomaticAmountLimitInCents)
        {
            return 0;
        }

        reasons.Add(new RiskReason
        {
            Code = "AMOUNT_ABOVE_LIMIT",
            Description = "The claim amount exceeds EUR 300."
        });
        return AmountPenalty;
    }

    private static int EvaluateEvidence(EvidenceFacts? evidence, ICollection<RiskReason> reasons)
    {
        bool? presentFact = evidence?.HasEvidencePresent == true ? evidence.EvidencePresent : null;
        bool? completeFact = evidence?.HasDocumentsComplete == true ? evidence.DocumentsComplete : null;
        bool? verifiedFact = evidence?.HasEvidenceVerified == true ? evidence.EvidenceVerified : null;

        var present = Confirm(
            presentFact,
            reasons,
            "EVIDENCE_MISSING", "Required evidence is absent.",
            "EVIDENCE_PRESENCE_UNKNOWN", "Evidence presence is unknown.");
        var complete = Confirm(
            completeFact,
            reasons,
            "DOCUMENTS_INCOMPLETE", "Required documents are incomplete.",
            "EVIDENCE_COMPLETENESS_UNKNOWN", "Document completeness is unknown.");
        var verified = Confirm(
            verifiedFact,
            reasons,
            "EVIDENCE_NOT_VERIFIED", "Evidence has not been verified.",
            "EVIDENCE_VERIFICATION_UNKNOWN", "Evidence verification is unknown.");

        if ((presentFact == false && (completeFact == true || verifiedFact == true)) ||
            (completeFact == false && verifiedFact == true))
        {
            reasons.Add(new RiskReason
            {
                Code = "EVIDENCE_FACTS_INCONSISTENT",
                Description = "Evidence facts contradict one another."
            });
        }

        if (!present || !complete)
        {
            return IncompleteEvidencePenalty;
        }

        return verified ? 0 : UnverifiedEvidencePenalty;
    }

    private static bool Confirm(
        bool? fact,
        ICollection<RiskReason> reasons,
        string failedCode,
        string failedDescription,
        string unknownCode,
        string unknownDescription)
    {
        if (fact == true)
        {
            return true;
        }

        reasons.Add(fact == false
            ? new RiskReason { Code = failedCode, Description = failedDescription }
            : new RiskReason { Code = unknownCode, Description = unknownDescription });
        return false;
    }
}
