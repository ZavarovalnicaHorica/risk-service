using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace RiskService.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialRiskAssessmentStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "risk_assessments",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    claim_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    analysis_round = table.Column<int>(type: "integer", nullable: false),
                    rules_version = table.Column<string>(type: "text", nullable: false),
                    input_fingerprint = table.Column<byte[]>(type: "bytea", nullable: false),
                    input_facts = table.Column<string>(type: "jsonb", nullable: false),
                    score_hundredths = table.Column<int>(type: "integer", nullable: false),
                    auto_eligible = table.Column<bool>(type: "boolean", nullable: false),
                    reasons = table.Column<string>(type: "jsonb", nullable: false),
                    evaluated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_risk_assessments", x => x.id);
                    table.CheckConstraint("ck_risk_assessments_round", "analysis_round > 0");
                    table.CheckConstraint("ck_risk_assessments_score", "score_hundredths BETWEEN 0 AND 100");
                });

            migrationBuilder.CreateIndex(
                name: "ux_risk_assessments_input",
                table: "risk_assessments",
                columns: new[] { "claim_id", "analysis_round", "rules_version", "input_fingerprint" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "risk_assessments");
        }
    }
}
