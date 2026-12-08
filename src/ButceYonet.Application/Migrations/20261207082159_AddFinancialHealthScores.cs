using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace ButceYonet.Application.Migrations
{
    /// <inheritdoc />
    public partial class AddFinancialHealthScores : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FinancialHealthScores",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    Period = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CurrencyId = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Score = table.Column<int>(type: "int", nullable: true),
                    Band = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: true),
                    ComponentsJson = table.Column<string>(type: "longtext", nullable: false),
                    ActionsJson = table.Column<string>(type: "longtext", nullable: false),
                    CalculationVersion = table.Column<int>(type: "int", nullable: false),
                    CalculatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    NotifiedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ViewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreateUser = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    ModifyUser = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                    CreateTime = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdateTime = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    IsDeleted = table.Column<bool>(type: "tinyint(1)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancialHealthScores", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinancialHealthScores_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id");
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialHealthScores_CurrencyId",
                table: "FinancialHealthScores",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialHealthScores_Period_Status_NotifiedAt",
                table: "FinancialHealthScores",
                columns: new[] { "Period", "Status", "NotifiedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_FinancialHealthScores_UserId_Period",
                table: "FinancialHealthScores",
                columns: new[] { "UserId", "Period" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FinancialHealthScores");
        }
    }
}
