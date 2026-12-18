using System.Diagnostics;
using OrderDb.Api.Common;
using OrderDb.Api.Data;
using OrderDb.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();

builder.Services.AddScoped<QueryCounter>();
builder.Services.AddScoped<QueryCounterInterceptor>();

builder.Services.AddDbContext<AppDbContext>((sp, options) =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"))
        .AddInterceptors(sp.GetRequiredService<QueryCounterInterceptor>()));

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "Order DB (Design & Optimization)", Version = "v1" }));

var app = builder.Build();

// Two CLI-only modes, used once to generate and measure the index benchmark described in the
// README - neither one starts the web server. Everyday `dotnet run` (no arguments) just runs the API.
if (args is ["seed-benchmark", ..])
{
    var customerCount = args.Length > 1 ? int.Parse(args[1]) : 2000;
    var ordersPerCustomer = args.Length > 2 ? int.Parse(args[2]) : 25;

    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
    await DbSeeder.SeedCoreDataAsync(db);
    await DbSeeder.SeedBenchmarkDataAsync(db, customerCount, ordersPerCustomer);
    return;
}

if (args is ["benchmark-query", ..])
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

    var cutoff = DateTime.UtcNow.AddDays(-60);
    const int iterations = 15;
    var times = new List<double>();
    var rowCount = 0;

    for (var i = 0; i < iterations; i++)
    {
        db.ChangeTracker.Clear();
        var sw = Stopwatch.StartNew();
        var results = await db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.Cancelled && o.OrderDate >= cutoff)
            .OrderByDescending(o => o.OrderDate)
            .ToListAsync();
        sw.Stop();
        times.Add(sw.Elapsed.TotalMilliseconds);
        rowCount = results.Count;
    }

    Console.WriteLine($"Query: Cancelled orders in the last 60 days, ordered by date. Row count: {rowCount}");
    Console.WriteLine($"Run 1 (cold): {times[0]:F2} ms");
    Console.WriteLine($"Runs 2-{iterations} (warm) - min: {times.Skip(1).Min():F2} ms, avg: {times.Skip(1).Average():F2} ms, max: {times.Skip(1).Max():F2} ms");
    return;
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.MapControllers();

using (var scope = app.Services.CreateScope())
{
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    try
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Migrations are written for SQL Server specifically. Tests run against SQLite instead
        // (see CustomWebApplicationFactory) - it builds its schema straight from the current model.
        if (db.Database.ProviderName == "Microsoft.EntityFrameworkCore.SqlServer")
        {
            await db.Database.MigrateAsync();
        }
        else
        {
            await db.Database.EnsureCreatedAsync();
        }

        await DbSeeder.SeedCoreDataAsync(db);
    }
    catch (Exception ex)
    {
        logger.LogWarning(ex,
            "Could not migrate/seed the database. The API will still start, but order endpoints will fail " +
            "until a reachable SQL Server connection string is configured and migrations are applied.");
    }
}

app.Run();

public partial class Program;
