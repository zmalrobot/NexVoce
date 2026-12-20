using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexVoce.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261220104550_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Clients",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                VatNumber = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                TaxCode = table.Column<string>(type: "TEXT", nullable: true),
                SdiCode = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                PecEmail = table.Column<string>(type: "TEXT", nullable: true),
                AddressLine1 = table.Column<string>(type: "TEXT", nullable: false),
                AddressLine2 = table.Column<string>(type: "TEXT", nullable: true),
                City = table.Column<string>(type: "TEXT", nullable: false),
                Province = table.Column<string>(type: "TEXT", nullable: false),
                PostalCode = table.Column<string>(type: "TEXT", nullable: false),
                Country = table.Column<string>(type: "TEXT", nullable: false),
                Phone = table.Column<string>(type: "TEXT", nullable: true),
                Email = table.Column<string>(type: "TEXT", nullable: true),
                TimeZoneId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                DefaultCurrencyCode = table.Column<string>(type: "TEXT", maxLength: 8, nullable: false),
                DefaultDiscountPercent = table.Column<decimal>(type: "TEXT", nullable: true),
                DefaultOrderNumber = table.Column<string>(type: "TEXT", nullable: true),
                Notes = table.Column<string>(type: "TEXT", nullable: true),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Clients", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "CompanyProfiles",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                CompanyName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                VatNumber = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                TaxCode = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                RegimeFiscale = table.Column<string>(type: "TEXT", maxLength: 8, nullable: false),
                AddressLine1 = table.Column<string>(type: "TEXT", nullable: false),
                AddressLine2 = table.Column<string>(type: "TEXT", nullable: true),
                City = table.Column<string>(type: "TEXT", nullable: false),
                Province = table.Column<string>(type: "TEXT", nullable: false),
                PostalCode = table.Column<string>(type: "TEXT", nullable: false),
                Country = table.Column<string>(type: "TEXT", maxLength: 4, nullable: false),
                Phone = table.Column<string>(type: "TEXT", nullable: true),
                Email = table.Column<string>(type: "TEXT", nullable: true),
                PecEmail = table.Column<string>(type: "TEXT", nullable: true),
                Iban = table.Column<string>(type: "TEXT", nullable: true),
                PaymentMethodCode = table.Column<string>(type: "TEXT", nullable: false),
                PaymentMethodDescription = table.Column<string>(type: "TEXT", nullable: false),
                LogoPath = table.Column<string>(type: "TEXT", nullable: true),
                DefaultCurrencyCode = table.Column<string>(type: "TEXT", maxLength: 8, nullable: false),
                DefaultVatRate = table.Column<decimal>(type: "TEXT", nullable: false),
                DefaultDiscountPercent = table.Column<decimal>(type: "TEXT", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CompanyProfiles", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Currencies",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Code = table.Column<string>(type: "TEXT", maxLength: 8, nullable: false),
                Symbol = table.Column<string>(type: "TEXT", maxLength: 8, nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                DecimalSeparator = table.Column<string>(type: "TEXT", nullable: false),
                ThousandsSeparator = table.Column<string>(type: "TEXT", nullable: false),
                IsDefault = table.Column<bool>(type: "INTEGER", nullable: false),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Currencies", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "InvoiceComponents",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Name = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                Type = table.Column<int>(type: "INTEGER", nullable: false),
                Value = table.Column<decimal>(type: "TEXT", nullable: false),
                VatNature = table.Column<string>(type: "TEXT", maxLength: 16, nullable: true),
                Description = table.Column<string>(type: "TEXT", nullable: true),
                IsDefault = table.Column<bool>(type: "INTEGER", nullable: false),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_InvoiceComponents", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Products",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Name = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                Family = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                Unit = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                BasePrice = table.Column<decimal>(type: "TEXT", nullable: false),
                DescriptionTemplate = table.Column<string>(type: "TEXT", nullable: true),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Products", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "SystemSettings",
            columns: table => new
            {
                Key = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                Value = table.Column<string>(type: "TEXT", nullable: false),
                IsEncrypted = table.Column<bool>(type: "INTEGER", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SystemSettings", x => x.Key);
            });

        migrationBuilder.CreateTable(
            name: "Users",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Username = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                FullName = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                Email = table.Column<string>(type: "TEXT", maxLength: 160, nullable: false),
                PasswordHash = table.Column<string>(type: "TEXT", nullable: false),
                Role = table.Column<int>(type: "INTEGER", nullable: false),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                PreferredLanguage = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                PreferredDarkMode = table.Column<bool>(type: "INTEGER", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                LastLoginAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Users", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Invoices",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                InvoiceNumber = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                OrderNumber = table.Column<string>(type: "TEXT", nullable: true),
                ClientId = table.Column<int>(type: "INTEGER", nullable: false),
                IssueDateUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                DueDateUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                Status = table.Column<int>(type: "INTEGER", nullable: false),
                IsAiProcessed = table.Column<bool>(type: "INTEGER", nullable: false),
                IsCourtesyCopy = table.Column<bool>(type: "INTEGER", nullable: false),
                CurrencyCode = table.Column<string>(type: "TEXT", maxLength: 8, nullable: false),
                DiscountPercent = table.Column<decimal>(type: "TEXT", nullable: false),
                DiscountAmount = table.Column<decimal>(type: "TEXT", nullable: false),
                RoundingEuro = table.Column<decimal>(type: "TEXT", nullable: false),
                SurchargeDescription = table.Column<string>(type: "TEXT", nullable: true),
                SurchargeValue = table.Column<decimal>(type: "TEXT", nullable: false),
                SurchargePercent = table.Column<decimal>(type: "TEXT", nullable: false),
                VatRatePercent = table.Column<decimal>(type: "TEXT", nullable: false),
                VatNature = table.Column<string>(type: "TEXT", nullable: true),
                PaymentMethodCode = table.Column<string>(type: "TEXT", nullable: false),
                PaymentMethodDescription = table.Column<string>(type: "TEXT", nullable: true),
                Iban = table.Column<string>(type: "TEXT", nullable: true),
                Notes = table.Column<string>(type: "TEXT", nullable: true),
                Subtotal = table.Column<decimal>(type: "TEXT", nullable: false),
                DiscountValueCalculated = table.Column<decimal>(type: "TEXT", nullable: false),
                DiscountedSubtotal = table.Column<decimal>(type: "TEXT", nullable: false),
                SurchargePercentCalculated = table.Column<decimal>(type: "TEXT", nullable: false),
                TaxableFinal = table.Column<decimal>(type: "TEXT", nullable: false),
                VatAmount = table.Column<decimal>(type: "TEXT", nullable: false),
                TotalAmount = table.Column<decimal>(type: "TEXT", nullable: false),
                MonthlySummaryExpectedCount = table.Column<int>(type: "INTEGER", nullable: true),
                MonthlySummaryExpectedSubtotal = table.Column<decimal>(type: "TEXT", nullable: true),
                MonthlySummaryWarning = table.Column<string>(type: "TEXT", nullable: true),
                SourceJobId = table.Column<int>(type: "INTEGER", nullable: true),
                CreatedByUserId = table.Column<int>(type: "INTEGER", nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Invoices", x => x.Id);
                table.ForeignKey(
                    name: "FK_Invoices_Clients_ClientId",
                    column: x => x.ClientId,
                    principalTable: "Clients",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "AiJobs",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                JobCode = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                ClientId = table.Column<int>(type: "INTEGER", nullable: false),
                InvoiceId = table.Column<int>(type: "INTEGER", nullable: true),
                TargetInvoiceNumber = table.Column<string>(type: "TEXT", nullable: false),
                TargetOrderNumber = table.Column<string>(type: "TEXT", nullable: true),
                ProviderType = table.Column<int>(type: "INTEGER", nullable: false),
                ModelName = table.Column<string>(type: "TEXT", nullable: false),
                Status = table.Column<int>(type: "INTEGER", nullable: false),
                TotalItems = table.Column<int>(type: "INTEGER", nullable: false),
                ProcessedItems = table.Column<int>(type: "INTEGER", nullable: false),
                FailedItems = table.Column<int>(type: "INTEGER", nullable: false),
                IgnoredItems = table.Column<int>(type: "INTEGER", nullable: false),
                ThumbnailPath = table.Column<string>(type: "TEXT", nullable: true),
                ErrorMessage = table.Column<string>(type: "TEXT", nullable: true),
                CreatedByUserId = table.Column<int>(type: "INTEGER", nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                StartedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                CompletedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AiJobs", x => x.Id);
                table.ForeignKey(
                    name: "FK_AiJobs_Clients_ClientId",
                    column: x => x.ClientId,
                    principalTable: "Clients",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_AiJobs_Invoices_InvoiceId",
                    column: x => x.InvoiceId,
                    principalTable: "Invoices",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "InvoiceLines",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                InvoiceId = table.Column<int>(type: "INTEGER", nullable: false),
                SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                ProductServiceId = table.Column<int>(type: "INTEGER", nullable: true),
                ItemName = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                Description = table.Column<string>(type: "TEXT", nullable: false),
                Quantity = table.Column<decimal>(type: "TEXT", nullable: false),
                Unit = table.Column<string>(type: "TEXT", nullable: true),
                UnitPrice = table.Column<decimal>(type: "TEXT", nullable: false),
                LineTotal = table.Column<decimal>(type: "TEXT", nullable: false),
                TripDateUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                DeliveryNotesRaw = table.Column<string>(type: "TEXT", nullable: true),
                DeliveryNotesExpanded = table.Column<string>(type: "TEXT", nullable: true),
                RouteText = table.Column<string>(type: "TEXT", nullable: true),
                SourceImagePath = table.Column<string>(type: "TEXT", nullable: true),
                SourceJobItemId = table.Column<int>(type: "INTEGER", nullable: true),
                AiConfidence = table.Column<double>(type: "REAL", nullable: true),
                AiNotes = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_InvoiceLines", x => x.Id);
                table.ForeignKey(
                    name: "FK_InvoiceLines_Invoices_InvoiceId",
                    column: x => x.InvoiceId,
                    principalTable: "Invoices",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AiJobItems",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                JobId = table.Column<int>(type: "INTEGER", nullable: false),
                SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                OriginalFileName = table.Column<string>(type: "TEXT", maxLength: 260, nullable: false),
                StoredFilePath = table.Column<string>(type: "TEXT", nullable: false),
                MimeType = table.Column<string>(type: "TEXT", nullable: false),
                Status = table.Column<int>(type: "INTEGER", nullable: false),
                Classification = table.Column<int>(type: "INTEGER", nullable: false),
                RetryCount = table.Column<int>(type: "INTEGER", nullable: false),
                RawAiResponse = table.Column<string>(type: "TEXT", nullable: true),
                ExtractedJson = table.Column<string>(type: "TEXT", nullable: true),
                ErrorMessage = table.Column<string>(type: "TEXT", nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                ProcessedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AiJobItems", x => x.Id);
                table.ForeignKey(
                    name: "FK_AiJobItems_AiJobs_JobId",
                    column: x => x.JobId,
                    principalTable: "AiJobs",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AiJobItems_JobId_Status",
            table: "AiJobItems",
            columns: new[] { "JobId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_AiJobs_ClientId",
            table: "AiJobs",
            column: "ClientId");

        migrationBuilder.CreateIndex(
            name: "IX_AiJobs_InvoiceId",
            table: "AiJobs",
            column: "InvoiceId");

        migrationBuilder.CreateIndex(
            name: "IX_AiJobs_JobCode",
            table: "AiJobs",
            column: "JobCode",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AiJobs_Status",
            table: "AiJobs",
            column: "Status");

        migrationBuilder.CreateIndex(
            name: "IX_Clients_Name",
            table: "Clients",
            column: "Name");

        migrationBuilder.CreateIndex(
            name: "IX_Currencies_Code",
            table: "Currencies",
            column: "Code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_InvoiceLines_InvoiceId_SortOrder",
            table: "InvoiceLines",
            columns: new[] { "InvoiceId", "SortOrder" });

        migrationBuilder.CreateIndex(
            name: "IX_Invoices_ClientId",
            table: "Invoices",
            column: "ClientId");

        migrationBuilder.CreateIndex(
            name: "IX_Invoices_InvoiceNumber",
            table: "Invoices",
            column: "InvoiceNumber");

        migrationBuilder.CreateIndex(
            name: "IX_Invoices_IssueDateUtc",
            table: "Invoices",
            column: "IssueDateUtc");

        migrationBuilder.CreateIndex(
            name: "IX_Invoices_Status",
            table: "Invoices",
            column: "Status");

        migrationBuilder.CreateIndex(
            name: "IX_Users_Email",
            table: "Users",
            column: "Email",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Users_Username",
            table: "Users",
            column: "Username",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AiJobItems");

        migrationBuilder.DropTable(
            name: "CompanyProfiles");

        migrationBuilder.DropTable(
            name: "Currencies");

        migrationBuilder.DropTable(
            name: "InvoiceComponents");

        migrationBuilder.DropTable(
            name: "InvoiceLines");

        migrationBuilder.DropTable(
            name: "Products");

        migrationBuilder.DropTable(
            name: "SystemSettings");

        migrationBuilder.DropTable(
            name: "Users");

        migrationBuilder.DropTable(
            name: "AiJobs");

        migrationBuilder.DropTable(
            name: "Invoices");

        migrationBuilder.DropTable(
            name: "Clients");
    }
}
