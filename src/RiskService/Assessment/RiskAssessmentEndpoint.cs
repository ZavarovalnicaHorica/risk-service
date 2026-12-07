using Grpc.Core;
using Horica.Risk.V1;
using Npgsql;
using RiskService.Persistence;

namespace RiskService.Assessment;

internal sealed class RiskAssessmentEndpoint(
    RiskDbContext assessments,
    ILogger<RiskAssessmentEndpoint> logger) : RiskAssessmentService.RiskAssessmentServiceBase
{
    public override async Task<EvaluateRiskResponse> EvaluateRisk(
        EvaluateRiskRequest request,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.ClaimId) ||
            request.ClaimId.Length > RiskAssessmentRecord.MaxClaimIdLength ||
            request.ClaimId.Contains('\0') ||
            request.AnalysisRound <= 0)
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "Provide a valid claim ID of at most 128 characters and a positive analysis round."));
        }

        var amount = request.Amount;
        if (amount is null || !amount.HasAmountMinorUnits || amount.AmountMinorUnits <= 0 || amount.CurrencyCode != "EUR")
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "Provide a positive amount in EUR cents."));
        }

        var response = RiskAssessmentRules.Evaluate(request);
        try
        {
            await assessments.RecordAsync(request, response, context.CancellationToken);
        }
        catch (Exception exception) when (
            (exception is NpgsqlException or TimeoutException) && !context.CancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Could not record a risk assessment.");
            throw new RpcException(new Status(StatusCode.Unavailable, "Risk assessment storage is unavailable."));
        }

        return response;
    }
}
