using Microsoft.EntityFrameworkCore;
using Zbir.Api;
using Zbir.Api.Jobs;
using Zbir.Api.MiniApp;
using Zbir.Api.Telegram;
using Zbir.Infrastructure;
using Zbir.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

var usesWebhook = builder.Configuration.GetValue<bool>("Telegram:UseWebhook");
var connectionString = builder.Configuration.GetConnectionString("Zbir");

builder.Services.AddInfrastructure(usesWebhook ? DatabaseAddress.ForSleepingDatabase(connectionString) : connectionString);
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");
builder.Services.AddMiniApp(builder.Configuration["Telegram:Token"]);

if (usesWebhook)
{
    builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning);
    builder.Services
        .AddTelegramWebhook(
            builder.Configuration["Telegram:Token"],
            builder.Configuration["MiniApp:Url"] is { Length: > 0 } url
                ? url
                : builder.Configuration["RENDER_EXTERNAL_URL"])
        .AddDueJobs(builder.Configuration["Monobank:Token"]);
}

var app = builder.Build();

if (args.Contains("migrate"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<ZbirDbContext>().Database.MigrateAsync();
    return;
}

if (builder.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await StartupMigration.ApplyAsync(DatabaseAddress.Parse(connectionString!));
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
app.MapGet("/live", () => "OK").AllowAnonymous();

if (usesWebhook)
{
    app.MapTelegramWebhook();
    app.MapWakeUp(builder.Configuration["Wake:Key"]);
}

var api = app.MapGroup("/api").RequireAuthorization();
api.MapGroups();
api.MapGames();

await app.RunAsync();
