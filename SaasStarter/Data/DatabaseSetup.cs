using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SaasStarter.Data;

public static class DatabaseSetup
{
    /// <summary>
    /// Registers ApplicationDbContext using the provider named by "Database:Provider" (Sqlite or SqlServer).
    /// </summary>
    public static IServiceCollection AddApplicationDatabase(this IServiceCollection services, IConfiguration config)
    {
        var provider = config["Database:Provider"] ?? "Sqlite";

        if (provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            var cs = config.GetConnectionString("SqlServer")
                ?? throw new InvalidOperationException("Connection string 'SqlServer' not found.");
            services.AddDbContext<ApplicationDbContext, SqlServerDbContext>(o =>
                o.UseSqlServer(cs, sql => sql.MigrationsAssembly(typeof(SqlServerDbContext).Assembly.FullName)));
        }
        else if (provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase))
        {
            var cs = config.GetConnectionString("Sqlite") ?? "Data Source=App_Data/saasstarter.db";
            EnsureSqliteFolder(cs);
            services.AddDbContext<ApplicationDbContext, SqliteDbContext>(o => o.UseSqlite(cs));
        }
        else
        {
            throw new InvalidOperationException($"Unknown Database:Provider '{provider}'. Use 'Sqlite' or 'SqlServer'.");
        }

        return services;
    }

    private static void EnsureSqliteFolder(string connectionString)
    {
        var builder = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(connectionString);
        var dir = Path.GetDirectoryName(Path.GetFullPath(builder.DataSource));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
    }
}

// Design-time factories used by `dotnet ef` so each provider's migrations can be generated independently.
public class SqliteDesignTimeFactory : IDesignTimeDbContextFactory<SqliteDbContext>
{
    public SqliteDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<SqliteDbContext>().UseSqlite("Data Source=App_Data/saasstarter.db").Options);
}

public class SqlServerDesignTimeFactory : IDesignTimeDbContextFactory<SqlServerDbContext>
{
    public SqlServerDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<SqlServerDbContext>()
            .UseSqlServer("Server=(localdb)\\mssqllocaldb;Database=SaasStarter;Trusted_Connection=True;TrustServerCertificate=True")
            .Options);
}
