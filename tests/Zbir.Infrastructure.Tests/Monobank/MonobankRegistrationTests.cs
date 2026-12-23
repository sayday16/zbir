using Microsoft.Extensions.DependencyInjection;
using Zbir.Infrastructure.Monobank;

namespace Zbir.Infrastructure.Tests.Monobank;

public class MonobankRegistrationTests
{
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
