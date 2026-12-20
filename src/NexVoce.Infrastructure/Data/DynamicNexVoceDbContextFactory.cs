using Microsoft.EntityFrameworkCore;
using NexVoce.Domain.Contracts;

namespace NexVoce.Infrastructure.Data;

public interface IDynamicDbContextFactory : IDbContextFactory<NexVoceDbContext>
{
    NexVoceDbContext CreateForConfig(DatabaseConfiguration config);
}

public class DynamicNexVoceDbContextFactory(
    IDatabaseConfigStore configStore,
    SqlitePragmaInterceptor sqlitePragmaInterceptor) : IDynamicDbContextFactory
{
    public NexVoceDbContext CreateDbContext() => CreateForConfig(configStore.GetCurrent());

    public NexVoceDbContext CreateForConfig(DatabaseConfiguration config)
    {
        var optionsBuilder = new DbContextOptionsBuilder<NexVoceDbContext>();
        var cs = configStore.BuildConnectionString(config);

        if (config.Provider == DatabaseProviderType.Sqlite)
        {
            var fullPath = Path.GetFullPath(string.IsNullOrWhiteSpace(config.SqlitePath) ? "data/nexvoce.db" : config.SqlitePath);
            var dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);

            optionsBuilder.UseSqlite(cs);
            optionsBuilder.AddInterceptors(sqlitePragmaInterceptor);
        }
        else
        {
            optionsBuilder.UseMySQL(cs);
        }

        return new NexVoceDbContext(optionsBuilder.Options);
    }
}
