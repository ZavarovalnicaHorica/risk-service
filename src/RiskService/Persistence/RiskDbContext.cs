using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Horica.Risk.V1;
using Microsoft.EntityFrameworkCore;

namespace RiskService.Persistence;

internal sealed class RiskDbContext(DbContextOptions<RiskDbContext> options) : DbContext(options)
{
    private static readonly JsonSerializerOptions AuditJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    public Task<int> RecordAsync(
        EvaluateRiskRequest request,
        EvaluateRiskResponse response,
        CancellationToken cancellationToken)
    {
        var inputFacts = JsonSerializer.Serialize(new
        {
            request.Amount.AmountMinorUnits,
            request.Amount.CurrencyCode,
            Policy = request.Policy is { } policy ? new
            {
                PolicyValid = policy.HasPolicyValid ? (bool?)policy.PolicyValid : null,
                Covered = policy.HasCovered ? (bool?)policy.Covered : null
            } : null,
            Evidence = request.Evidence is { } evidence ? new
            {
                EvidencePresent = evidence.HasEvidencePresent ? (bool?)evidence.EvidencePresent : null,
                DocumentsComplete = evidence.HasDocumentsComplete ? (bool?)evidence.DocumentsComplete : null,
                EvidenceVerified = evidence.HasEvidenceVerified ? (bool?)evidence.EvidenceVerified : null
            } : null
        }, AuditJson);
        var fingerprint = SHA256.HashData(Encoding.UTF8.GetBytes(inputFacts));
        var reasons = JsonSerializer.Serialize(
            response.Reasons.Select(reason => new { reason.Code, reason.Description }),
            AuditJson);

        return Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO risk_assessments
                (claim_id, analysis_round, rules_version, input_fingerprint, input_facts,
                 score_hundredths, auto_eligible, reasons)
            VALUES
                ({request.ClaimId}, {request.AnalysisRound}, {response.RulesVersion}, {fingerprint},
                 CAST({inputFacts} AS jsonb), {(int)response.ScoreHundredths}, {response.AutoEligible},
                 CAST({reasons} AS jsonb))
            ON CONFLICT (claim_id, analysis_round, rules_version, input_fingerprint) DO NOTHING
            """, cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var assessment = modelBuilder.Entity<RiskAssessmentRecord>();
        assessment.ToTable("risk_assessments", table =>
        {
            table.HasCheckConstraint("ck_risk_assessments_round", "analysis_round > 0");
            table.HasCheckConstraint("ck_risk_assessments_score", "score_hundredths BETWEEN 0 AND 100");
        });
        assessment.HasKey(row => row.Id);
        assessment.Property(row => row.Id).HasColumnName("id");
        assessment.Property(row => row.ClaimId).HasColumnName("claim_id").HasMaxLength(RiskAssessmentRecord.MaxClaimIdLength);
        assessment.Property(row => row.AnalysisRound).HasColumnName("analysis_round");
        assessment.Property(row => row.RulesVersion).HasColumnName("rules_version");
        assessment.Property(row => row.InputFingerprint).HasColumnName("input_fingerprint").HasColumnType("bytea");
        assessment.Property(row => row.InputFacts).HasColumnName("input_facts").HasColumnType("jsonb");
        assessment.Property(row => row.ScoreHundredths).HasColumnName("score_hundredths");
        assessment.Property(row => row.AutoEligible).HasColumnName("auto_eligible");
        assessment.Property(row => row.Reasons).HasColumnName("reasons").HasColumnType("jsonb");
        assessment.Property(row => row.EvaluatedAt).HasColumnName("evaluated_at").HasDefaultValueSql("CURRENT_TIMESTAMP");
        assessment.HasIndex(row => new { row.ClaimId, row.AnalysisRound, row.RulesVersion, row.InputFingerprint })
            .IsUnique()
            .HasDatabaseName("ux_risk_assessments_input");
    }
}
