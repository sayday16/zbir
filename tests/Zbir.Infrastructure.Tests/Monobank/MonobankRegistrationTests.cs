using Microsoft.Extensions.DependencyInjection;
using Zbir.Infrastructure.Monobank;
using Zbir.Infrastructure.Payments;

namespace Zbir.Infrastructure.Tests.Monobank;

public class MonobankRegistrationTests
{
    private static readonly ServiceProviderOptions Strict = new() { ValidateOnBuild = true, ValidateScopes = true };

    [Fact]
    public void AddMonobank_WithoutDatabase_IsValid()
    {
        using var services = new ServiceCollection().AddLogging().AddMonobank("test-token").BuildServiceProvider(Strict);

        Assert.NotNull(services.GetRequiredService<MonobankClient>());
    }

    [Fact]
    public void AddMonobankImport_WithDatabase_ResolvesImporter()
    {
        using var services = new ServiceCollection()
            .AddLogging()
            .AddInfrastructure("Host=localhost")
            .AddMonobank("test-token")
            .AddMonobankImport()
            .BuildServiceProvider(Strict);
        using var scope = services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<StatementImporter>());
    }

    [Fact]
    public void AddMonobank_SeveralClients_ShareOneRequestGate()
    {
        using var services = new ServiceCollection().AddLogging().AddMonobank("test-token").BuildServiceProvider();

        Assert.NotNull(services.GetRequiredService<MonobankClient>());
        Assert.Same(
            services.GetRequiredService<MonobankRequestGate>(),
            services.GetRequiredService<MonobankRequestGate>());
    }
}
