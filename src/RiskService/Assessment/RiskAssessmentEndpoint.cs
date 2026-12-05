using Grpc.Core;
using Horica.Risk.V1;

namespace RiskService.Assessment;

internal sealed class RiskAssessmentEndpoint : RiskAssessmentService.RiskAssessmentServiceBase
{
    public override Task<EvaluateRiskResponse> EvaluateRisk(
        EvaluateRiskRequest request,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.ClaimId) || request.AnalysisRound <= 0)
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "Provide a claim ID and a positive analysis round."));
        }

        var amount = request.Amount;
        if (amount is null || !amount.HasAmountMinorUnits || amount.AmountMinorUnits <= 0 || amount.CurrencyCode != "EUR")
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "Provide a positive amount in EUR cents."));
        }

        return Task.FromResult(new EvaluateRiskResponse
        {
            Policy = request.Policy,
            Evidence = request.Evidence,
            AutoEligible = false,
            Reasons =
            {
                new RiskReason
                {
                    Code = "ASSESSMENT_NOT_AVAILABLE",
                    Description = "Risk scoring is not available."
                }
            }
        });
    }
}
