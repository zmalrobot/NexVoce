namespace NexVoce.Domain.Contracts;

public enum DatabaseProviderType
{
    Sqlite = 0,
    MySql = 1
}

public class DatabaseConfiguration
{
    public DatabaseProviderType Provider { get; set; } = DatabaseProviderType.Sqlite;

    // SQLite settings
    public string SqlitePath { get; set; } = "data/nexvoce.db";

    // MySQL settings
    public string MySqlHost { get; set; } = "localhost";
    public int MySqlPort { get; set; } = 3306;
    public string MySqlDatabase { get; set; } = "nexvoce";
    public string MySqlUsername { get; set; } = "nexvoce";
    public string MySqlPassword { get; set; } = string.Empty;
    public string MySqlSslMode { get; set; } = "Preferred";

    public DatabaseConfiguration Clone() => new()
    {
        Provider = Provider,
        SqlitePath = SqlitePath,
        MySqlHost = MySqlHost,
        MySqlPort = MySqlPort,
        MySqlDatabase = MySqlDatabase,
        MySqlUsername = MySqlUsername,
        MySqlPassword = MySqlPassword,
        MySqlSslMode = MySqlSslMode
    };
}

public record DbConnectionTestResult(bool Success, string Message);

public record DbMigrationProgress(int Percent, string Stage);

public record DbMigrationResult(bool Success, string Message, int TotalRowsCopied);
