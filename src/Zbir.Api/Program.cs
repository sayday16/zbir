using Microsoft.EntityFrameworkCore;
using Zbir.Api;
using Zbir.Infrastructure;
using Zbir.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration.GetConnectionString("Zbir"));
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");

var app = builder.Build();

if (args.Contains("migrate"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<ZbirDbContext>().Database.MigrateAsync();
    return;
}

app.MapHealthChecks("/health");

await app.RunAsync();
