using Microsoft.EntityFrameworkCore;
using Zbir.Api;
using Zbir.Api.MiniApp;
using Zbir.Api.Telegram;
using Zbir.Infrastructure;
using Zbir.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration.GetConnectionString("Zbir"));
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");
builder.Services.AddMiniApp(builder.Configuration["Telegram:Token"]);

var usesWebhook = builder.Configuration.GetValue<bool>("Telegram:UseWebhook");

if (usesWebhook)
{
    builder.Services.AddTelegramWebhook(
        builder.Configuration["Telegram:Token"],
        builder.Configuration["MiniApp:Url"]);
}

var app = builder.Build();

if (args.Contains("migrate"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<ZbirDbContext>().Database.MigrateAsync();
    return;
}

if (!app.Services.GetRequiredService<InitDataValidator>().IsConfigured)
{
    app.Logger.LogWarning("Telegram:Token is not set, nobody can sign in to the Mini App");
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseMiniAppFiles();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health").AllowAnonymous();

if (usesWebhook)
{
    app.MapTelegramWebhook();
}

var api = app.MapGroup("/api").RequireAuthorization();
api.MapGroups();
api.MapGames();

await app.RunAsync();
