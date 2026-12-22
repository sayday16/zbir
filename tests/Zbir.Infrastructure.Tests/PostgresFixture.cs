using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Tests;

public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public ZbirDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ZbirDbContext>().UseNpgsql(_container.GetConnectionString()).Options);

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        await using var dbContext = CreateContext();
        await dbContext.Database.MigrateAsync();
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
}
