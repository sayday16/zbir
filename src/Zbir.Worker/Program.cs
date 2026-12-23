using Zbir.Infrastructure;
using Zbir.Infrastructure.Monobank;
using Zbir.Worker;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddMonobank(builder.Configuration["Monobank:Token"]);

if (args is ["monobank", .. var monobankArgs])
{
    using var commandHost = builder.Build();
    return await MonobankCommand.RunAsync(
        commandHost.Services.GetRequiredService<MonobankClient>(),
        monobankArgs);
}

builder.Services.AddInfrastructure(builder.Configuration.GetConnectionString("Zbir"));
builder.Services.AddHostedService<DatabaseConnectionCheck>();

using var host = builder.Build();

await host.RunAsync();

return 0;
