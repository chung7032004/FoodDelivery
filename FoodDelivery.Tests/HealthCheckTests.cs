using System.Text.Json;
using FoodDelivery.Common.HealthChecks;
using FoodDelivery.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FoodDelivery.Tests;

public class HealthCheckTests
{
    [Fact]
    public async Task PostgresDatabaseHealthCheck_ReturnsHealthy_WhenDatabaseIsReachable()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
            .UseSqlite(connection)
            .Options);
        await context.Database.EnsureCreatedAsync();

        var healthCheck = new PostgresDatabaseHealthCheck(context);
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task PostgresDatabaseHealthCheck_ReturnsUnhealthy_WhenDatabaseIsUnreachable()
    {
        await using var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=invalid_db;Username=invalid;Password=invalid;Timeout=1")
            .Options);

        var healthCheck = new PostgresDatabaseHealthCheck(context);
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.DoesNotContain("Password=", result.Description ?? string.Empty);
    }

    [Fact]
    public async Task HealthCheckResponseWriter_WritesStructuredJsonPayload()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Response.Body = new MemoryStream();

        var report = new HealthReport(
            new Dictionary<string, HealthReportEntry>
            {
                ["postgresql"] = new(
                    HealthStatus.Unhealthy,
                    "Cannot connect to PostgreSQL database.",
                    TimeSpan.FromMilliseconds(12),
                    exception: null,
                    data: null)
            },
            TimeSpan.FromMilliseconds(15));

        await HealthCheckResponseWriter.WriteJsonAsync(httpContext, report);

        httpContext.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(httpContext.Response.Body);
        Assert.Equal("Unhealthy", doc.RootElement.GetProperty("status").GetString());
        Assert.Equal("fooddelivery-backend", doc.RootElement.GetProperty("service").GetString());
        Assert.Equal("postgresql", doc.RootElement.GetProperty("checks")[0].GetProperty("name").GetString());
    }
}
