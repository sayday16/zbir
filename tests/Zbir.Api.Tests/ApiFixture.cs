using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Zbir.Api.Tests;

public sealed class ApiFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly DateTimeOffset Now = new(2026, 1, 19, 18, 0, 0, TimeSpan.Zero);

    public PostgresFixture Postgres { get; } = new();

    public FakeTimeProvider Time { get; } = new(Now);

    public Task InitializeAsync() => Postgres.InitializeAsync();

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        await Postgres.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder) => Configure(builder, "Testing");

    public WebApplicationFactory<Program> WithEnvironment(string environment) =>
        WithWebHostBuilder(builder => Configure(builder, environment));

    private void Configure(IWebHostBuilder builder, string environment)
    {
        builder.UseEnvironment(environment);
        builder.UseSetting("ConnectionStrings:Zbir", Postgres.ConnectionString);
        builder.UseSetting("Telegram:Token", SignedInitData.BotToken);
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Time));
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "Api";
}
