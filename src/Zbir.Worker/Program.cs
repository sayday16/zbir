using Zbir.Infrastructure;
using Zbir.Worker;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration.GetConnectionString("Zbir"));
builder.Services.AddHostedService<DatabaseConnectionCheck>();

var host = builder.Build();

await host.RunAsync();
