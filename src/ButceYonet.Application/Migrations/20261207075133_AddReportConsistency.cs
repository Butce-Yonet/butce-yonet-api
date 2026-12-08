using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace ButceYonet.Application.Migrations
{
    /// <inheritdoc />
    public partial class AddReportConsistency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ReportConsistencyRuns",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    StartedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    FinishedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Mode = table.Column<int>(type: "int", nullable: false),
                    CheckedUserCount = table.Column<int>(type: "int", nullable: false),
                    SkippedUserCount = table.Column<int>(type: "int", nullable: false),
                    MismatchedUserCount = table.Column<int>(type: "int", nullable: false),
                    MismatchedBucketCount = table.Column<int>(type: "int", nullable: false),
                    RepairedBucketCount = table.Column<int>(type: "int", nullable: false),
                    DuplicateBucketCount = table.Column<int>(type: "int", nullable: false),
                    TotalAbsoluteDiff = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    FailedUserCount = table.Column<int>(type: "int", nullable: false),
                    CreateUser = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    ModifyUser = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                    CreateTime = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdateTime = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    IsDeleted = table.Column<bool>(type: "tinyint(1)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReportConsistencyRuns", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ReportConsistencyIssues",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    RunId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    ReportKind = table.Column<int>(type: "int", nullable: false),
                    NotebookV2Id = table.Column<int>(type: "int", nullable: false),
                    UserLabelId = table.Column<int>(type: "int", nullable: true),
                    TransactionType = table.Column<int>(type: "int", nullable: false),
                    CurrencyId = table.Column<int>(type: "int", nullable: false),
                    Term = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ExpectedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ActualAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ActualRowCount = table.Column<int>(type: "int", nullable: false),
                    Repaired = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    CreateUser = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    ModifyUser = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                    CreateTime = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdateTime = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    IsDeleted = table.Column<bool>(type: "tinyint(1)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReportConsistencyIssues", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReportConsistencyIssues_ReportConsistencyRuns_RunId",
                        column: x => x.RunId,
                        principalTable: "ReportConsistencyRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_ReportConsistencyIssues_RunId",
                table: "ReportConsistencyIssues",
                column: "RunId");

            migrationBuilder.CreateIndex(
                name: "IX_ReportConsistencyIssues_UserId_Term",
                table: "ReportConsistencyIssues",
                columns: new[] { "UserId", "Term" });

            migrationBuilder.CreateIndex(
                name: "IX_ReportConsistencyRuns_StartedAt",
                table: "ReportConsistencyRuns",
                column: "StartedAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReportConsistencyIssues");

            migrationBuilder.DropTable(
                name: "ReportConsistencyRuns");
        }
    }
}
