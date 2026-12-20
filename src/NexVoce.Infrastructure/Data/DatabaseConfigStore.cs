using System.Text.Json;
using Microsoft.Extensions.Configuration;
using MySql.Data.MySqlClient;
using NexVoce.Domain.Contracts;
using NexVoce.Infrastructure.Security;

namespace NexVoce.Infrastructure.Data;

public interface IDatabaseConfigStore
{
    string ConfigFilePath { get; }
    bool HasSavedConfigFile { get; }
    DatabaseConfiguration GetCurrent();
    void Save(DatabaseConfiguration config);
    string BuildConnectionString(DatabaseConfiguration config);
}

public class JsonDatabaseConfigStore : IDatabaseConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly object _lock = new();
    private readonly ISecretProtector _protector;
    private DatabaseConfiguration _current;

    public string ConfigFilePath { get; }

    public bool HasSavedConfigFile => File.Exists(ConfigFilePath);

    public JsonDatabaseConfigStore(IConfiguration configuration, ISecretProtector protector)
    {
        _protector = protector;
        var defaultDbPath = configuration.GetValue<string>("NexVoce:DatabasePath") ?? "data/nexvoce.db";
        var configuredPath = configuration.GetValue<string>("NexVoce:DbConfigPath");
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            ConfigFilePath = Path.GetFullPath(configuredPath);
        }
        else
        {
            var dbDir = Path.GetDirectoryName(Path.GetFullPath(defaultDbPath)) ?? Directory.GetCurrentDirectory();
            ConfigFilePath = Path.Combine(dbDir, "dbconfig.json");
        }

        _current = LoadFromDiskOrDefault(defaultDbPath);
    }

    public DatabaseConfiguration GetCurrent()
    {
        lock (_lock)
        {
            return _current.Clone();
        }
    }

    public void Save(DatabaseConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(config);

        var normalized = Normalize(config);
        var persisted = new PersistedDbConfig
        {
            Provider = normalized.Provider.ToString(),
            SqlitePath = normalized.SqlitePath,
            MySqlHost = normalized.MySqlHost,
            MySqlPort = normalized.MySqlPort,
            MySqlDatabase = normalized.MySqlDatabase,
            MySqlUsername = normalized.MySqlUsername,
            MySqlPasswordProtected = string.IsNullOrEmpty(normalized.MySqlPassword)
                ? string.Empty
                : _protector.Protect(normalized.MySqlPassword),
            MySqlSslMode = normalized.MySqlSslMode
        };

        var dir = Path.GetDirectoryName(ConfigFilePath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(persisted, JsonOptions);
        var tempPath = ConfigFilePath + ".tmp";

        lock (_lock)
        {
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, ConfigFilePath, overwrite: true);
            _current = normalized.Clone();
        }
    }

    public string BuildConnectionString(DatabaseConfiguration config)
    {
        if (config.Provider == DatabaseProviderType.Sqlite)
        {
            var path = string.IsNullOrWhiteSpace(config.SqlitePath) ? "data/nexvoce.db" : config.SqlitePath.Trim();
            return $"Data Source={path};Cache=Shared;Mode=ReadWriteCreate;Pooling=True;";
        }

        var builder = new MySqlConnectionStringBuilder
        {
            Server = string.IsNullOrWhiteSpace(config.MySqlHost) ? "localhost" : config.MySqlHost.Trim(),
            Port = (uint)(config.MySqlPort is > 0 and <= 65535 ? config.MySqlPort : 3306),
            Database = config.MySqlDatabase?.Trim() ?? string.Empty,
            UserID = config.MySqlUsername?.Trim() ?? string.Empty,
            Password = config.MySqlPassword ?? string.Empty,
            CharacterSet = "utf8mb4",
            ConnectionTimeout = 10,
            DefaultCommandTimeout = 60,
            SslMode = Enum.TryParse<MySqlSslMode>(config.MySqlSslMode, true, out var ssl)
                ? ssl
                : MySqlSslMode.Preferred
        };

        return builder.ConnectionString;
    }

    private DatabaseConfiguration LoadFromDiskOrDefault(string defaultSqlitePath)
    {
        if (!File.Exists(ConfigFilePath))
        {
            return new DatabaseConfiguration
            {
                Provider = DatabaseProviderType.Sqlite,
                SqlitePath = defaultSqlitePath
            };
        }

        try
        {
            var json = File.ReadAllText(ConfigFilePath);
            var persisted = JsonSerializer.Deserialize<PersistedDbConfig>(json, JsonOptions);
            if (persisted is null)
            {
                return new DatabaseConfiguration { Provider = DatabaseProviderType.Sqlite, SqlitePath = defaultSqlitePath };
            }

            var provider = Enum.TryParse<DatabaseProviderType>(persisted.Provider, true, out var parsed)
                ? parsed
                : DatabaseProviderType.Sqlite;

            return Normalize(new DatabaseConfiguration
            {
                Provider = provider,
                SqlitePath = string.IsNullOrWhiteSpace(persisted.SqlitePath) ? defaultSqlitePath : persisted.SqlitePath,
                MySqlHost = persisted.MySqlHost ?? "localhost",
                MySqlPort = persisted.MySqlPort is > 0 and <= 65535 ? persisted.MySqlPort : 3306,
                MySqlDatabase = persisted.MySqlDatabase ?? "nexvoce",
                MySqlUsername = persisted.MySqlUsername ?? "nexvoce",
                MySqlPassword = string.IsNullOrEmpty(persisted.MySqlPasswordProtected)
                    ? string.Empty
                    : _protector.Unprotect(persisted.MySqlPasswordProtected),
                MySqlSslMode = string.IsNullOrWhiteSpace(persisted.MySqlSslMode) ? "Preferred" : persisted.MySqlSslMode
            });
        }
        catch
        {
            return new DatabaseConfiguration
            {
                Provider = DatabaseProviderType.Sqlite,
                SqlitePath = defaultSqlitePath
            };
        }
    }

    private static DatabaseConfiguration Normalize(DatabaseConfiguration c) => new()
    {
        Provider = c.Provider,
        SqlitePath = string.IsNullOrWhiteSpace(c.SqlitePath) ? "data/nexvoce.db" : c.SqlitePath.Trim(),
        MySqlHost = string.IsNullOrWhiteSpace(c.MySqlHost) ? "localhost" : c.MySqlHost.Trim(),
        MySqlPort = c.MySqlPort is > 0 and <= 65535 ? c.MySqlPort : 3306,
        MySqlDatabase = c.MySqlDatabase?.Trim() ?? string.Empty,
        MySqlUsername = c.MySqlUsername?.Trim() ?? string.Empty,
        MySqlPassword = c.MySqlPassword ?? string.Empty,
        MySqlSslMode = string.IsNullOrWhiteSpace(c.MySqlSslMode) ? "Preferred" : c.MySqlSslMode.Trim()
    };

    private sealed class PersistedDbConfig
    {
        public string Provider { get; set; } = "Sqlite";
        public string? SqlitePath { get; set; }
        public string? MySqlHost { get; set; }
        public int MySqlPort { get; set; } = 3306;
        public string? MySqlDatabase { get; set; }
        public string? MySqlUsername { get; set; }
        public string? MySqlPasswordProtected { get; set; }
        public string? MySqlSslMode { get; set; }
    }
}
