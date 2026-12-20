using Microsoft.EntityFrameworkCore;
using NexVoce.Domain.Contracts;
using NexVoce.Domain.Entities;
using NexVoce.Domain.Services;
using NexVoce.Infrastructure.Data;
using NexVoce.Infrastructure.Security;
using NexVoce.Infrastructure.Services;

namespace NexVoce.Tests;

public class EmailTemplateTests
{
    private sealed class TestDbFactory(DbContextOptions<NexVoceDbContext> options) : IDbContextFactory<NexVoceDbContext>
    {
        public NexVoceDbContext CreateDbContext() => new(options);
    }

    private sealed class FakeProtector : ISecretProtector
    {
        public string Protect(string plainText) => "ENC:" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(plainText));
        public string Unprotect(string protectedText) => protectedText.StartsWith("ENC:")
            ? System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(protectedText[4..]))
            : protectedText;
    }

    [Fact]
    public void EmailTemplateRenderer_ReplacesAllInvoicePlaceholders()
    {
        var company = new CompanyProfile { CompanyName = "Trasporti Demo S.r.l." };
        var client = new Client { Name = "Cliente Demo S.p.A.", TimeZoneId = "Europe/Rome" };
        var invoice = new Invoice
        {
            InvoiceNumber = "09/26",
            OrderNumber = "4502148009",
            IssueDateUtc = new DateTime(2026, 9, 30, 12, 0, 0, DateTimeKind.Utc),
            DueDateUtc = new DateTime(2026, 10, 30, 12, 0, 0, DateTimeKind.Utc),
            Client = client,
            CurrencyCode = "EUR",
            DiscountPercent = 2m,
            VatRatePercent = 22m,
            Lines =
            [
                new InvoiceLine { Quantity = 1m, UnitPrice = 16660m, LineTotal = 16660m }
            ]
        };
        InvoiceCalculator.Calculate(invoice);

        var subject = EmailTemplateRenderer.Render(EmailSettings.DefaultSubjectTemplate, invoice, company);
        var body = EmailTemplateRenderer.Render(EmailSettings.DefaultBodyTemplate, invoice, company);

        Assert.Equal("Fattura n. 09/26 del 30/09/2026 — Trasporti Demo S.r.l.", subject);
        Assert.Contains("Gentile Cliente Demo S.p.A.", body);
        Assert.Contains("4502148009", body);
        Assert.Contains("16.326,80", body);
        Assert.Contains("3.591,90", body);
        Assert.Contains("19.918,70", body);
    }

    [Fact]
    public async Task SystemSettings_PersistsEmailSettingsWithEncryptedSmtpPassword()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"nexvoce_mail_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var options = new DbContextOptionsBuilder<NexVoceDbContext>()
                .UseSqlite($"Data Source={Path.Combine(tempDir, "test.db")}")
                .Options;
            var factory = new TestDbFactory(options);
            await using (var db = factory.CreateDbContext())
                await DatabaseSeeder.EnsureDatabaseAndDefaultsAsync(db);

            var svc = new SystemSettingsService(factory, new FakeProtector());
            await svc.SaveEmailSettingsAsync(new EmailSettings
            {
                Enabled = true,
                SmtpHost = "smtp.gmail.com",
                SmtpPort = 587,
                SecurityMode = SmtpSecurityMode.StartTls,
                SmtpUsername = "user@example.com",
                SmtpPassword = "AppPassword!99",
                FromEmail = "user@example.com",
                FromName = "Trasporti Demo S.r.l.",
                DefaultCc = "cc@example.com",
                SubjectTemplate = "Fattura {NumeroFattura}",
                BodyTemplate = "Totale {Totale}"
            });

            await using (var db = factory.CreateDbContext())
            {
                var rawPwd = await db.SystemSettings.FirstAsync(s => s.Key == "Email:SmtpPassword");
                Assert.True(rawPwd.IsEncrypted);
                Assert.DoesNotContain("AppPassword!99", rawPwd.Value);
            }

            var loaded = await svc.GetEmailSettingsAsync();
            Assert.True(loaded.Enabled);
            Assert.Equal("smtp.gmail.com", loaded.SmtpHost);
            Assert.Equal(587, loaded.SmtpPort);
            Assert.Equal("AppPassword!99", loaded.SmtpPassword);
            Assert.Equal("Fattura {NumeroFattura}", loaded.SubjectTemplate);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }
}
