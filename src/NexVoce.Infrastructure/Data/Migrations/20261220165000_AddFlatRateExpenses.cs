using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexVoce.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261220165000_AddFlatRateExpenses : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "BusinessRegistryNumber",
            table: "CompanyProfiles",
            type: "TEXT",
            maxLength: 128,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "FlatRateExpenseSummaries",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Year = table.Column<int>(type: "INTEGER", nullable: false),
                ClientId = table.Column<int>(type: "INTEGER", nullable: false),
                VersionLabel = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                Notes = table.Column<string>(type: "TEXT", nullable: true),
                DepartureLocation = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                IncludeDraftInvoices = table.Column<bool>(type: "INTEGER", nullable: false),
                RateMode = table.Column<int>(type: "INTEGER", nullable: false),
                DailyRate = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                BorderingRegionDailyRate = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                CurrencyCode = table.Column<string>(type: "TEXT", maxLength: 8, nullable: false),
                UsedAiEnrichment = table.Column<bool>(type: "INTEGER", nullable: false),
                AiProviderInfo = table.Column<string>(type: "TEXT", maxLength: 160, nullable: true),
                AiWarning = table.Column<string>(type: "TEXT", nullable: true),
                TotalTrips = table.Column<int>(type: "INTEGER", nullable: false),
                TotalDays = table.Column<int>(type: "INTEGER", nullable: false),
                TotalDeduction = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                CreatedByUserId = table.Column<int>(type: "INTEGER", nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FlatRateExpenseSummaries", x => x.Id);
                table.ForeignKey(
                    name: "FK_FlatRateExpenseSummaries_Clients_ClientId",
                    column: x => x.ClientId,
                    principalTable: "Clients",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "FlatRateExpenseLines",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                SummaryId = table.Column<int>(type: "INTEGER", nullable: false),
                SourceInvoiceId = table.Column<int>(type: "INTEGER", nullable: true),
                SourceInvoiceLineId = table.Column<int>(type: "INTEGER", nullable: true),
                SourceInvoiceNumber = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                Month = table.Column<int>(type: "INTEGER", nullable: false),
                SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                TripDateUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                Destination = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                Province = table.Column<string>(type: "TEXT", maxLength: 8, nullable: false),
                ArrivalNote = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                Days = table.Column<int>(type: "INTEGER", nullable: false),
                ZoneTier = table.Column<int>(type: "INTEGER", nullable: false),
                DailyRateApplied = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                DeductionAmount = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                DeliveryNoteNumber = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                RawRoute = table.Column<string>(type: "TEXT", nullable: true),
                IsAiEstimated = table.Column<bool>(type: "INTEGER", nullable: false),
                AiNotes = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FlatRateExpenseLines", x => x.Id);
                table.ForeignKey(
                    name: "FK_FlatRateExpenseLines_FlatRateExpenseSummaries_SummaryId",
                    column: x => x.SummaryId,
                    principalTable: "FlatRateExpenseSummaries",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_FlatRateExpenseLines_SummaryId_Month_SortOrder",
            table: "FlatRateExpenseLines",
            columns: new[] { "SummaryId", "Month", "SortOrder" });

        migrationBuilder.CreateIndex(
            name: "IX_FlatRateExpenseSummaries_ClientId",
            table: "FlatRateExpenseSummaries",
            column: "ClientId");

        migrationBuilder.CreateIndex(
            name: "IX_FlatRateExpenseSummaries_Year_ClientId",
            table: "FlatRateExpenseSummaries",
            columns: new[] { "Year", "ClientId" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "FlatRateExpenseLines");

        migrationBuilder.DropTable(
            name: "FlatRateExpenseSummaries");

        migrationBuilder.DropColumn(
            name: "BusinessRegistryNumber",
            table: "CompanyProfiles");
    }
}
