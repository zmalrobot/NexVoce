using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace NexVoce.Infrastructure.Data;

public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<NexVoceDbContext>
{
    public NexVoceDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<NexVoceDbContext>();
        optionsBuilder.UseSqlite("Data Source=data/nexvoce.db");
        return new NexVoceDbContext(optionsBuilder.Options);
    }
}
