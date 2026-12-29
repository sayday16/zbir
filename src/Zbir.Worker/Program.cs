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
        monobankArgs,
        builder.Configuration["MiniApp:Url"]);
}

builder.Services.AddInfrastructure(builder.Configuration.GetConnectionString("Zbir"));

if (args is ["payments", .. var paymentsArgs])
{
    builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.None);
    builder.Services.AddMonobankImport().AddScoped<PaymentsCommand>();

    using var commandHost = builder.Build();
    await using var scope = commandHost.Services.CreateAsyncScope();

    return await scope.ServiceProvider.GetRequiredService<PaymentsCommand>().RunAsync(paymentsArgs);
}

var telegramToken = builder.Configuration["Telegram:Token"];
var hasTelegramToken = !string.IsNullOrWhiteSpace(telegramToken);

if (hasTelegramToken)
{
    builder.Services.AddTelegramBot(telegramToken!);
}

if (args is ["telegram", .. var telegramArgs])
{
    builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.None);
    builder.Services.AddScoped<TelegramCommand>();

    using var commandHost = builder.Build();
    await using var scope = commandHost.Services.CreateAsyncScope();

    return await scope.ServiceProvider.GetRequiredService<TelegramCommand>().RunAsync(telegramArgs);
}

builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning);
builder.Services
    .AddSingleton<JobHeartbeat>()
    .AddHostedService<DatabaseConnectionCheck>();

var hasMonobankToken = !string.IsNullOrWhiteSpace(builder.Configuration["Monobank:Token"]);

var rabbitMqConnection = builder.Configuration.GetConnectionString("RabbitMq");
var hasRabbitMq = !string.IsNullOrWhiteSpace(rabbitMqConnection);

if (hasTelegramToken)
{
    builder.Services
        .AddHostedService<TelegramUpdatesJob>()
        .AddHostedService<GamePollsJob>()
        .AddHostedService<RemindersJob>()
        .AddHostedService<MonthlyTopJob>()
        .AddHostedService<VotingMessagesJob>()
        .AddHostedService<OutboxJob>();
}

if (hasTelegramToken && hasRabbitMq)
{
    builder.Services
        .AddOutboxQueue(rabbitMqConnection!)
        .AddHostedService<OutboxQueueJob>();
}

if (hasMonobankToken)
{
    builder.Services
        .AddMonobankImport()
        .AddHostedService<PaymentImportJob>();
}

using var host = builder.Build();
var logger = host.Services.GetRequiredService<ILogger<Program>>();

if (!hasTelegramToken)
{
    logger.LogWarning("Telegram:Token is not set, the bot is off");
}

if (!hasRabbitMq)
{
    logger.LogWarning("ConnectionStrings:RabbitMq is not set, messages are sent without the queue");
}

if (!hasMonobankToken)
{
    logger.LogWarning("Monobank:Token is not set, automatic payment import is off");
}

await host.RunAsync();

return 0;
