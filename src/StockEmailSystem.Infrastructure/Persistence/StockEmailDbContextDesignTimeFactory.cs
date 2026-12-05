using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace StockEmailSystem.Infrastructure.Persistence;

/// <summary>
/// Allows standalone `dotnet ef` commands against StockEmailSystem.Infrastructure without depending on a web host project.
/// </summary>
public sealed class StockEmailDbContextDesignTimeFactory : IDesignTimeDbContextFactory<StockEmailDbContext>
{
    public StockEmailDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("POSTGRES_TEST_CONNECTION_STRING")
            ?? Environment.GetEnvironmentVariable("POSTGRES_CONNECTION_STRING")
            ?? "Host=localhost;Port=5433;Database=stock_email_system;Username=postgres;Password=postgres";

        var optionsBuilder = new DbContextOptionsBuilder<StockEmailDbContext>();
        optionsBuilder.UseNpgsql(connectionString);

        return new StockEmailDbContext(optionsBuilder.Options);
    }
}
