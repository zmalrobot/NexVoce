using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NexVoce.Domain.Contracts;
using NexVoce.Domain.Entities;
using NexVoce.Domain.Enums;
using NexVoce.Infrastructure.Data;
using NexVoce.Infrastructure.Security;
using NexVoce.Infrastructure.Services;

namespace NexVoce.Tests;

public class DatabaseMigrationTests
{
    private sealed class FakeSecretProtector : ISecretProtector
    {
        public string Protect(string plainText) => "ENC:" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(plainText));
        public string Unprotect(string protectedText) => protectedText.StartsWith("ENC:")
            ? System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(protectedText[4..]))
            : protectedText;
    }

    [Fact]
    public async Task WipeAndOverwriteMigration_CopiesAllTablesPreservingIdsAndUtcDates()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"nexvoce_dbmig_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);

        try
        {
            var srcPath = Path.Combine(tempRoot, "source.db");
            var dstPath = Path.Combine(tempRoot, "target.db");
            var cfgPath = Path.Combine(tempRoot, "dbconfig.json");

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["NexVoce:DatabasePath"] = srcPath,
                    ["NexVoce:DbConfigPath"] = cfgPath
                })
                .Build();

            var store = new JsonDatabaseConfigStore(config, new FakeSecretProtector());
            var factory = new DynamicNexVoceDbContextFactory(store, new SqlitePragmaInterceptor());
            var migrationSvc = new DatabaseMigrationService(store, factory, NullLogger<DatabaseMigrationService>.Instance);

            // 1. Seed source DB with realistic data including non-sequential IDs and UTC dates
            await using (var srcDb = factory.CreateDbContext())
            {
                await DatabaseSeeder.EnsureDatabaseAndDefaultsAsync(srcDb);

                var utcIssue = new DateTime(2026, 9, 30, 10, 0, 0, DateTimeKind.Utc);
                srcDb.Users.Add(new AppUser
                {
                    Id = 7,
                    Username = "admin",
                    FullName = "Admin Test",
                    Email = "admin@test.local",
                    PasswordHash = "hash",
                    Role = UserRole.Admin,
                    CreatedAtUtc = utcIssue
                });
                srcDb.CompanyProfiles.Add(new CompanyProfile
                {
                    Id = 3,
                    CompanyName = "Trasporti Demo S.r.l.",
                    VatNumber = "12345678901",
                    UpdatedAtUtc = utcIssue
                });
                srcDb.Clients.Add(new Client
                {
                    Id = 12,
                    Name = "Cliente Demo S.p.A.",
                    VatNumber = "98765432109",
                    TimeZoneId = "Europe/Rome",
                    CreatedAtUtc = utcIssue,
                    UpdatedAtUtc = utcIssue
                });
                srcDb.Invoices.Add(new Invoice
                {
                    Id = 42,
                    InvoiceNumber = "09/26",
                    ClientId = 12,
                    IssueDateUtc = utcIssue,
                    Status = InvoiceStatus.Draft,
                    IsAiProcessed = true,
                    TotalAmount = 19918.70m,
                    CreatedAtUtc = utcIssue,
                    UpdatedAtUtc = utcIssue
                });
                srcDb.InvoiceLines.Add(new InvoiceLine
                {
                    Id = 99,
                    InvoiceId = 42,
                    SortOrder = 1,
                    ItemName = "Km",
                    Description = "01/09/2026\nB.N.812624662/63\nPartenza - Macerata",
                    Quantity = 1m,
                    UnitPrice = 1550m,
                    LineTotal = 1550m,
                    TripDateUtc = utcIssue
                });
                srcDb.AiJobs.Add(new AiProcessingJob
                {
                    Id = 55,
                    JobCode = "AI-TEST1",
                    ClientId = 12,
                    InvoiceId = 42,
                    TargetInvoiceNumber = "09/26",
                    Status = AiJobStatus.Completed,
                    CreatedAtUtc = utcIssue
                });
                srcDb.AiJobItems.Add(new AiProcessingJobItem
                {
                    Id = 101,
                    JobId = 55,
                    SortOrder = 1,
                    OriginalFileName = "page1.jpg",
                    StoredFilePath = "/tmp/page1.jpg",
                    Status = AiJobItemStatus.Completed,
                    ProcessedAtUtc = utcIssue
                });
                srcDb.SystemSettings.Add(new SystemSetting
                {
                    Key = "System.Initialized",
                    Value = "true",
                    UpdatedAtUtc = utcIssue
                });
                await srcDb.SaveChangesAsync();
            }

            // 2. Pre-populate target DB with stale data that MUST be completely wiped
            var targetCfg = new DatabaseConfiguration
            {
                Provider = DatabaseProviderType.Sqlite,
                SqlitePath = dstPath
            };
            await using (var staleDst = factory.CreateForConfig(targetCfg))
            {
                await DatabaseSeeder.EnsureDatabaseAndDefaultsAsync(staleDst);
                staleDst.Clients.Add(new Client { Id = 999, Name = "STALE_CLIENT_TO_WIPE" });
                await staleDst.SaveChangesAsync();
            }

            // 3. Run wipe & overwrite migration
            var result = await migrationSvc.MigrateAndSwitchAsync(targetCfg);
            Assert.True(result.Success, result.Message);
            Assert.True(result.TotalRowsCopied > 10);
            Assert.True(File.Exists(cfgPath));
            Assert.Equal(dstPath, store.GetCurrent().SqlitePath);

            // 4. Verify target DB has exact copied IDs, UTC dates, and zero stale records
            await using (var verifyDb = factory.CreateDbContext())
            {
                Assert.False(await verifyDb.Clients.AnyAsync(c => c.Id == 999));
                var client = await verifyDb.Clients.SingleAsync(c => c.Id == 12);
                Assert.Equal("Cliente Demo S.p.A.", client.Name);

                var invoice = await verifyDb.Invoices.Include(i => i.Lines).SingleAsync(i => i.Id == 42);
                Assert.Equal("09/26", invoice.InvoiceNumber);
                Assert.Equal(DateTimeKind.Utc, invoice.IssueDateUtc.Kind);
                Assert.Single(invoice.Lines);
                Assert.Equal(99, invoice.Lines[0].Id);

                var job = await verifyDb.AiJobs.Include(j => j.Items).SingleAsync(j => j.Id == 55);
                Assert.Single(job.Items);
                Assert.Equal(101, job.Items[0].Id);

                // Verify sequence reset allows inserting a new client cleanly (> 12)
                var newClient = new Client { Name = "Post Migration Client", TimeZoneId = "UTC" };
                verifyDb.Clients.Add(newClient);
                await verifyDb.SaveChangesAsync();
                Assert.True(newClient.Id > 12);
            }

            // 5. Verify failed migration to unreachable MySQL does NOT touch active config or source DB
            var badMySql = new DatabaseConfiguration
            {
                Provider = DatabaseProviderType.MySql,
                MySqlHost = "127.0.0.1",
                MySqlPort = 1,
                MySqlDatabase = "nonexistent",
                MySqlUsername = "root",
                MySqlPassword = "wrong"
            };
            var failResult = await migrationSvc.MigrateAndSwitchAsync(badMySql);
            Assert.False(failResult.Success);
            Assert.Equal(DatabaseProviderType.Sqlite, store.GetCurrent().Provider);
            Assert.Equal(dstPath, store.GetCurrent().SqlitePath);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void ConfigStore_PersistsMySqlConfigWithProtectedPassword()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"nexvoce_dbcfg_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        try
        {
            var cfgPath = Path.Combine(tempRoot, "dbconfig.json");
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["NexVoce:DbConfigPath"] = cfgPath })
                .Build();
            var protector = new FakeSecretProtector();

            var store1 = new JsonDatabaseConfigStore(config, protector);
            store1.Save(new DatabaseConfiguration
            {
                Provider = DatabaseProviderType.MySql,
                MySqlHost = "db.local",
                MySqlPort = 3307,
                MySqlDatabase = "nexvoce_prod",
                MySqlUsername = "nexuser",
                MySqlPassword = "SuperSecret!123"
            });

            var rawJson = File.ReadAllText(cfgPath);
            Assert.DoesNotContain("SuperSecret!123", rawJson);
            Assert.Contains("ENC:", rawJson);

            var store2 = new JsonDatabaseConfigStore(config, protector);
            var loaded = store2.GetCurrent();
            Assert.Equal(DatabaseProviderType.MySql, loaded.Provider);
            Assert.Equal("db.local", loaded.MySqlHost);
            Assert.Equal(3307, loaded.MySqlPort);
            Assert.Equal("nexvoce_prod", loaded.MySqlDatabase);
            Assert.Equal("SuperSecret!123", loaded.MySqlPassword);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void MySqlProvider_GeneratesValidSchemaWithDecimalPrecisionAndForeignKeys()
    {
        var options = new DbContextOptionsBuilder<NexVoceDbContext>()
            .UseMySQL("Server=localhost;Port=3306;Database=nexvoce;User ID=root;Password=test;")
            .Options;

        using var db = new NexVoceDbContext(options);
        var ddl = db.Database.GenerateCreateScript();

        Assert.Contains("CREATE TABLE `Invoices`", ddl);
        Assert.Contains("CREATE TABLE `InvoiceLines`", ddl);
        Assert.Contains("CREATE TABLE `AiJobs`", ddl);
        Assert.Contains("CREATE TABLE `AiJobItems`", ddl);
        Assert.Contains("decimal(18,2)", ddl);
        Assert.Contains("decimal(18,4)", ddl);
        Assert.Contains("FOREIGN KEY", ddl);
    }
}
