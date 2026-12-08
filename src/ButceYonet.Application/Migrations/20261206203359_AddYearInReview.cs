using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace ButceYonet.Application.Migrations
{
    /// <inheritdoc />
    public partial class AddYearInReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "YearInReviews",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    Year = table.Column<int>(type: "int", nullable: false),
                    CurrencyId = table.Column<int>(type: "int", nullable: true),
                    IsEligible = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Persona = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: true),
                    PayloadJson = table.Column<string>(type: "longtext", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    GeneratedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    NotifiedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ViewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ShareToken = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: true),
                    CreateUser = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    ModifyUser = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                    CreateTime = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdateTime = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    IsDeleted = table.Column<bool>(type: "tinyint(1)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_YearInReviews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_YearInReviews_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id");
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_YearInReviews_CurrencyId",
                table: "YearInReviews",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_YearInReviews_ShareToken",
                table: "YearInReviews",
                column: "ShareToken",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_YearInReviews_UserId_Year",
                table: "YearInReviews",
                columns: new[] { "UserId", "Year" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_YearInReviews_Year_IsEligible_NotifiedAt",
                table: "YearInReviews",
                columns: new[] { "Year", "IsEligible", "NotifiedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "YearInReviews");
        }
    }
}
