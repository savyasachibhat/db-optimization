using OrderDb.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace OrderDb.Tests.Integration;

// Swaps SQL Server for a SQLite in-memory database per factory instance. Program.cs's startup
// seeder runs against it exactly like it does in production, so every test gets the same known
// small demo dataset (5 categories, 50 products, 1 demo customer).
//
// This project specifically needs a *real* relational engine, not EF Core's InMemory provider:
// InMemory doesn't support transactions (BeginTransactionAsync throws) and doesn't execute real
// ADO.NET commands (so the query-counting interceptor never fires) - both of which are exactly
// what this project's tests need to prove. SQLite's in-memory mode gives genuine transaction and
// command-execution behavior without needing SQL Server.
public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public CustomWebApplicationFactory() => _connection.Open();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.AddDbContext<AppDbContext>((sp, options) =>
                options.UseSqlite(_connection).AddInterceptors(sp.GetRequiredService<OrderDb.Api.Common.QueryCounterInterceptor>()));
        });
    }

    protected override void Dispose(bool disposing)
    {
        _connection.Dispose();
        base.Dispose(disposing);
    }
}
