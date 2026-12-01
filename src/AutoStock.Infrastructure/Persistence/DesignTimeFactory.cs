using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AutoStock.Infrastructure.Persistence;

/// <summary>Para "dotnet ef migrations add": no necesita la API ni una base real.</summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<AutoStockDbContext>
{
    public AutoStockDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("ConnectionStrings__Default") ?? "Host=localhost;Database=autostock;Username=autostock;Password=autostock";
        var options = new DbContextOptionsBuilder<AutoStockDbContext>()
            .UseNpgsql(cs, o => o.MigrationsHistoryTable("__ef_migrations", "public"))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new AutoStockDbContext(options);
    }
}
