using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MySql.Data.MySqlClient;
using NexVoce.Domain.Contracts;
using NexVoce.Domain.Entities;

namespace NexVoce.Infrastructure.Data;

public interface IDatabaseMigrationService
{
    Task<DbConnectionTestResult> TestConnectionAsync(DatabaseConfiguration config, CancellationToken ct = default);
    Task<DbMigrationResult> MigrateAndSwitchAsync(
        DatabaseConfiguration targetConfig,
        IProgress<DbMigrationProgress>? progress = null,
        CancellationToken ct = default);
}

public class DatabaseMigrationService(
    IDatabaseConfigStore configStore,
    IDynamicDbContextFactory dbFactory,
    ILogger<DatabaseMigrationService> logger) : IDatabaseMigrationService
{
    private static readonly string[] IntPkTables =
    [
        "Currencies",
        "CompanyProfiles",
        "Users",
        "Clients",
        "Products",
        "InvoiceComponents",
        "Invoices",
        "InvoiceLines",
        "AiJobs",
        "AiJobItems",
        "FlatRateExpenseSummaries",
        "FlatRateExpenseLines"
    ];

    public async Task<DbConnectionTestResult> TestConnectionAsync(DatabaseConfiguration config, CancellationToken ct = default)
    {
        try
        {
            if (config.Provider == DatabaseProviderType.Sqlite)
            {
                if (string.IsNullOrWhiteSpace(config.SqlitePath))
                    return new DbConnectionTestResult(false, "Il percorso del file SQLite è obbligatorio.");

                var fullPath = Path.GetFullPath(config.SqlitePath.Trim());
                var dir = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrWhiteSpace(dir))
                    Directory.CreateDirectory(dir);

                var cs = configStore.BuildConnectionString(config);
                await using var conn = new SqliteConnection(cs);
                await conn.OpenAsync(ct);
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT sqlite_version();";
                var version = (await cmd.ExecuteScalarAsync(ct))?.ToString() ?? "OK";
                return new DbConnectionTestResult(true, $"Connessione SQLite riuscita (v{version}, {fullPath}).");
            }
            else
            {
                if (string.IsNullOrWhiteSpace(config.MySqlHost))
                    return new DbConnectionTestResult(false, "L'host MySQL è obbligatorio.");
                if (string.IsNullOrWhiteSpace(config.MySqlDatabase))
                    return new DbConnectionTestResult(false, "Il nome del database MySQL è obbligatorio.");
                if (string.IsNullOrWhiteSpace(config.MySqlUsername))
                    return new DbConnectionTestResult(false, "Lo username MySQL è obbligatorio.");

                var cs = configStore.BuildConnectionString(config);
                await using var conn = new MySqlConnection(cs);
                await conn.OpenAsync(ct);
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT VERSION();";
                var version = (await cmd.ExecuteScalarAsync(ct))?.ToString() ?? "OK";
                return new DbConnectionTestResult(true, $"Connessione MySQL riuscita ({config.MySqlHost}:{config.MySqlPort}/{config.MySqlDatabase}, v{version}).");
            }
        }
        catch (Exception ex)
        {
            return new DbConnectionTestResult(false, $"Errore connessione: {ex.Message}");
        }
    }

    public async Task<DbMigrationResult> MigrateAndSwitchAsync(
        DatabaseConfiguration targetConfig,
        IProgress<DbMigrationProgress>? progress = null,
        CancellationToken ct = default)
    {
        var sourceConfig = configStore.GetCurrent();
        if (IsSameTarget(sourceConfig, targetConfig))
        {
            return new DbMigrationResult(false, "Il database di destinazione coincide con quello attualmente attivo.", 0);
        }

        progress?.Report(new DbMigrationProgress(5, "Verifica connessione al database di destinazione..."));
        var test = await TestConnectionAsync(targetConfig, ct);
        if (!test.Success)
        {
            return new DbMigrationResult(false, test.Message, 0);
        }

        try
        {
            progress?.Report(new DbMigrationProgress(15, "Lettura dati dal database sorgente..."));
            var snapshot = await ReadAllDataAsync(sourceConfig, ct);

            progress?.Report(new DbMigrationProgress(35, "Pulizia completa e creazione schema sul database di destinazione..."));
            await WipeAndCreateSchemaAsync(targetConfig, ct);

            progress?.Report(new DbMigrationProgress(55, $"Copia di {snapshot.TotalRows} record preservando ID e relazioni..."));
            await WriteAllDataAsync(targetConfig, snapshot, progress, ct);

            progress?.Report(new DbMigrationProgress(95, "Attivazione nuova configurazione database..."));
            configStore.Save(targetConfig);

            progress?.Report(new DbMigrationProgress(100, "Migrazione completata con successo."));
            return new DbMigrationResult(
                true,
                $"Migrazione completata ({snapshot.TotalRows} record copiati su {targetConfig.Provider}). Il nuovo database è ora attivo.",
                snapshot.TotalRows);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Database migration failed from {Source} to {Target}", sourceConfig.Provider, targetConfig.Provider);
            return new DbMigrationResult(
                false,
                $"Migrazione fallita (il database sorgente non è stato modificato): {ex.Message}",
                0);
        }
    }

    private async Task<DatabaseSnapshot> ReadAllDataAsync(DatabaseConfiguration sourceConfig, CancellationToken ct)
    {
        await using var src = dbFactory.CreateForConfig(sourceConfig);

        var settings = await src.SystemSettings.AsNoTracking().ToListAsync(ct);
        var currencies = await src.Currencies.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);
        var companies = await src.CompanyProfiles.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);
        var users = await src.Users.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);
        var clients = await src.Clients.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);
        var products = await src.Products.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);
        var components = await src.InvoiceComponents.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);
        var invoices = await src.Invoices.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);
        var invoiceLines = await src.InvoiceLines.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);
        var aiJobs = await src.AiJobs.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);
        var aiJobItems = await src.AiJobItems.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);
        var flatRateSummaries = await src.FlatRateExpenseSummaries.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);
        var flatRateLines = await src.FlatRateExpenseLines.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);

        // Normalize all DateTime properties to UTC and detach navigation references
        foreach (var s in settings) s.UpdatedAtUtc = EnsureUtc(s.UpdatedAtUtc);
        foreach (var c in companies) c.UpdatedAtUtc = EnsureUtc(c.UpdatedAtUtc);
        foreach (var u in users) u.CreatedAtUtc = EnsureUtc(u.CreatedAtUtc);
        foreach (var c in clients)
        {
            c.CreatedAtUtc = EnsureUtc(c.CreatedAtUtc);
            c.UpdatedAtUtc = EnsureUtc(c.UpdatedAtUtc);
        }
        foreach (var p in products) p.CreatedAtUtc = EnsureUtc(p.CreatedAtUtc);
        foreach (var inv in invoices)
        {
            inv.IssueDateUtc = EnsureUtc(inv.IssueDateUtc);
            inv.DueDateUtc = EnsureUtcNullable(inv.DueDateUtc);
            inv.CreatedAtUtc = EnsureUtc(inv.CreatedAtUtc);
            inv.UpdatedAtUtc = EnsureUtc(inv.UpdatedAtUtc);
            inv.Client = null!;
            inv.Lines = [];
        }
        foreach (var l in invoiceLines)
        {
            l.TripDateUtc = EnsureUtcNullable(l.TripDateUtc);
            l.Invoice = null!;
        }
        foreach (var j in aiJobs)
        {
            j.CreatedAtUtc = EnsureUtc(j.CreatedAtUtc);
            j.StartedAtUtc = EnsureUtcNullable(j.StartedAtUtc);
            j.CompletedAtUtc = EnsureUtcNullable(j.CompletedAtUtc);
            j.Client = null!;
            j.Invoice = null;
            j.Items = [];
        }
        foreach (var item in aiJobItems)
        {
            item.ProcessedAtUtc = EnsureUtcNullable(item.ProcessedAtUtc);
            item.Job = null!;
        }
        foreach (var summary in flatRateSummaries)
        {
            summary.CreatedAtUtc = EnsureUtc(summary.CreatedAtUtc);
            summary.UpdatedAtUtc = EnsureUtc(summary.UpdatedAtUtc);
            summary.Client = null;
            summary.Lines = [];
        }
        foreach (var line in flatRateLines)
        {
            line.TripDateUtc = EnsureUtc(line.TripDateUtc);
            line.Summary = null;
        }

        return new DatabaseSnapshot(
            settings, currencies, companies, users, clients,
            products, components, invoices, invoiceLines, aiJobs, aiJobItems,
            flatRateSummaries, flatRateLines);
    }

    private async Task WipeAndCreateSchemaAsync(DatabaseConfiguration targetConfig, CancellationToken ct)
    {
        if (targetConfig.Provider == DatabaseProviderType.Sqlite)
        {
            SqliteConnection.ClearAllPools();
            var fullPath = Path.GetFullPath(targetConfig.SqlitePath.Trim());
            var dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);

            foreach (var f in new[] { fullPath, fullPath + "-wal", fullPath + "-shm" })
            {
                if (File.Exists(f))
                    File.Delete(f);
            }

            await using var target = dbFactory.CreateForConfig(targetConfig);
            await target.Database.MigrateAsync(ct);
        }
        else
        {
            var cs = configStore.BuildConnectionString(targetConfig);
            await using (var conn = new MySqlConnection(cs))
            {
                await conn.OpenAsync(ct);
                var existingTables = new List<string>();
                await using (var listCmd = conn.CreateCommand())
                {
                    listCmd.CommandText = "SHOW TABLES;";
                    await using var reader = await listCmd.ExecuteReaderAsync(ct);
                    while (await reader.ReadAsync(ct))
                    {
                        if (!reader.IsDBNull(0))
                            existingTables.Add(reader.GetString(0));
                    }
                }

                if (existingTables.Count > 0)
                {
                    await using var fkOff = conn.CreateCommand();
                    fkOff.CommandText = "SET FOREIGN_KEY_CHECKS = 0;";
                    await fkOff.ExecuteNonQueryAsync(ct);

                    foreach (var tbl in existingTables)
                    {
                        var safeTbl = tbl.Replace("`", "``");
                        await using var dropCmd = conn.CreateCommand();
                        dropCmd.CommandText = $"DROP TABLE IF EXISTS `{safeTbl}`;";
                        await dropCmd.ExecuteNonQueryAsync(ct);
                    }

                    await using var fkOn = conn.CreateCommand();
                    fkOn.CommandText = "SET FOREIGN_KEY_CHECKS = 1;";
                    await fkOn.ExecuteNonQueryAsync(ct);
                }
            }

            await using var target = dbFactory.CreateForConfig(targetConfig);
            await target.Database.EnsureCreatedAsync(ct);
        }
    }

    private async Task WriteAllDataAsync(
        DatabaseConfiguration targetConfig,
        DatabaseSnapshot s,
        IProgress<DbMigrationProgress>? progress,
        CancellationToken ct)
    {
        await using var target = dbFactory.CreateForConfig(targetConfig);
        await using var tx = await target.Database.BeginTransactionAsync(ct);

        if (s.SystemSettings.Count > 0) target.SystemSettings.AddRange(s.SystemSettings);
        if (s.Currencies.Count > 0) target.Currencies.AddRange(s.Currencies);
        if (s.CompanyProfiles.Count > 0) target.CompanyProfiles.AddRange(s.CompanyProfiles);
        if (s.Users.Count > 0) target.Users.AddRange(s.Users);
        if (s.Clients.Count > 0) target.Clients.AddRange(s.Clients);
        if (s.Products.Count > 0) target.Products.AddRange(s.Products);
        if (s.InvoiceComponents.Count > 0) target.InvoiceComponents.AddRange(s.InvoiceComponents);
        await target.SaveChangesAsync(ct);
        progress?.Report(new DbMigrationProgress(72, "Copia fatture e righe..."));

        if (s.Invoices.Count > 0) target.Invoices.AddRange(s.Invoices);
        await target.SaveChangesAsync(ct);

        if (s.InvoiceLines.Count > 0) target.InvoiceLines.AddRange(s.InvoiceLines);
        await target.SaveChangesAsync(ct);
        progress?.Report(new DbMigrationProgress(84, "Copia job AI e pagine elaborate..."));

        if (s.AiJobs.Count > 0) target.AiJobs.AddRange(s.AiJobs);
        await target.SaveChangesAsync(ct);

        if (s.AiJobItems.Count > 0) target.AiJobItems.AddRange(s.AiJobItems);
        await target.SaveChangesAsync(ct);
        progress?.Report(new DbMigrationProgress(90, "Copia riassunti spese forfettarie..."));

        if (s.FlatRateExpenseSummaries.Count > 0) target.FlatRateExpenseSummaries.AddRange(s.FlatRateExpenseSummaries);
        await target.SaveChangesAsync(ct);

        if (s.FlatRateExpenseLines.Count > 0) target.FlatRateExpenseLines.AddRange(s.FlatRateExpenseLines);
        await target.SaveChangesAsync(ct);

        await tx.CommitAsync(ct);

        // Reset sequences / AUTO_INCREMENT AFTER commit (MySQL ALTER TABLE is DDL and implicitly commits transactions)
        await ResetSequencesAsync(target, targetConfig.Provider, ct);
    }

    private static async Task ResetSequencesAsync(NexVoceDbContext target, DatabaseProviderType provider, CancellationToken ct)
    {
        var conn = target.Database.GetDbConnection();
        if (conn.State != System.Data.ConnectionState.Open)
            await conn.OpenAsync(ct);

        foreach (var table in IntPkTables)
        {
            await using var maxCmd = conn.CreateCommand();
            maxCmd.CommandText = provider == DatabaseProviderType.Sqlite
                ? $"SELECT COALESCE(MAX(\"Id\"), 0) FROM \"{table}\";"
                : $"SELECT COALESCE(MAX(`Id`), 0) FROM `{table}`;";

            var maxObj = await maxCmd.ExecuteScalarAsync(ct);
            var maxId = maxObj is null or DBNull ? 0L : Convert.ToInt64(maxObj);
            if (maxId <= 0) continue;

            if (provider == DatabaseProviderType.Sqlite)
            {
                await using var seqCmd = conn.CreateCommand();
                seqCmd.CommandText = $"UPDATE sqlite_sequence SET seq = {maxId} WHERE name = '{table}';";
                await seqCmd.ExecuteNonQueryAsync(ct);
            }
            else
            {
                await using var aiCmd = conn.CreateCommand();
                aiCmd.CommandText = $"ALTER TABLE `{table}` AUTO_INCREMENT = {maxId + 1};";
                await aiCmd.ExecuteNonQueryAsync(ct);
            }
        }
    }

    private static bool IsSameTarget(DatabaseConfiguration a, DatabaseConfiguration b)
    {
        if (a.Provider != b.Provider) return false;
        if (a.Provider == DatabaseProviderType.Sqlite)
        {
            var pa = Path.GetFullPath(string.IsNullOrWhiteSpace(a.SqlitePath) ? "data/nexvoce.db" : a.SqlitePath.Trim());
            var pb = Path.GetFullPath(string.IsNullOrWhiteSpace(b.SqlitePath) ? "data/nexvoce.db" : b.SqlitePath.Trim());
            return string.Equals(pa, pb, StringComparison.Ordinal);
        }

        return string.Equals(a.MySqlHost?.Trim(), b.MySqlHost?.Trim(), StringComparison.OrdinalIgnoreCase)
            && a.MySqlPort == b.MySqlPort
            && string.Equals(a.MySqlDatabase?.Trim(), b.MySqlDatabase?.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static DateTime EnsureUtc(DateTime dt) =>
        dt.Kind == DateTimeKind.Utc ? dt : DateTime.SpecifyKind(dt, DateTimeKind.Utc);

    private static DateTime? EnsureUtcNullable(DateTime? dt) =>
        dt.HasValue ? EnsureUtc(dt.Value) : null;

    private sealed record DatabaseSnapshot(
        List<SystemSetting> SystemSettings,
        List<Currency> Currencies,
        List<CompanyProfile> CompanyProfiles,
        List<AppUser> Users,
        List<Client> Clients,
        List<ProductService> Products,
        List<InvoiceComponent> InvoiceComponents,
        List<Invoice> Invoices,
        List<InvoiceLine> InvoiceLines,
        List<AiProcessingJob> AiJobs,
        List<AiProcessingJobItem> AiJobItems,
        List<FlatRateExpenseSummary> FlatRateExpenseSummaries,
        List<FlatRateExpenseLine> FlatRateExpenseLines)
    {
        public int TotalRows =>
            SystemSettings.Count + Currencies.Count + CompanyProfiles.Count + Users.Count +
            Clients.Count + Products.Count + InvoiceComponents.Count + Invoices.Count +
            InvoiceLines.Count + AiJobs.Count + AiJobItems.Count +
            FlatRateExpenseSummaries.Count + FlatRateExpenseLines.Count;
    }
}
