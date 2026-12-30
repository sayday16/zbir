using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Zbir.Infrastructure.Balancing;
using Zbir.Infrastructure.Games;
using Zbir.Infrastructure.Jobs;
using Zbir.Infrastructure.Messaging;
using Zbir.Infrastructure.Monobank;
using Zbir.Infrastructure.Payments;
using Zbir.Infrastructure.Persistence;
using Zbir.Infrastructure.Statistics;
using Zbir.Infrastructure.Telegram;
using Zbir.Infrastructure.Voting;

namespace Zbir.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Connection string 'ConnectionStrings:Zbir' is not configured.");
        }

        services.TryAddSingleton(TimeProvider.System);

        return services
            .AddDbContext<ZbirDbContext>(options => options.UseNpgsql(DatabaseAddress.Parse(connectionString)))
            .AddScoped<AttendanceService>()
            .AddScoped<PaymentService>();
    }

    public static IServiceCollection AddGames(this IServiceCollection services) =>
        services
            .AddScoped<GameAccess>()
            .AddScoped<GameSetupService>()
            .AddScoped<GameStateService>()
            .AddScoped<PlayerVoteService>()
            .AddScoped<MatchReportService>()
            .AddScoped<RecordingService>()
            .AddScoped<LateActionService>()
            .AddScoped<ChatSummaryService>()
            .AddScoped<FormatService>()
            .AddScoped<TeamProposalService>()
            .AddScoped<StatisticsService>()
            .AddSingleton<ChatPeopleCounter>();

    public static IServiceCollection AddMonobankImport(this IServiceCollection services) =>
        services
            .AddTransient<IStatementSource, MonobankStatementSource>()
            .AddScoped<StatementImporter>()
            .AddSingleton<PaymentRefresher>();

    public static IServiceCollection AddTelegramBot(this IServiceCollection services, string token) =>
        services
            .AddTelegramClient(token)
            .AddTelegramServices();

    public static IServiceCollection AddTelegramClient(this IServiceCollection services, string token) =>
        services.AddSingleton<ITelegramBotClient>(
            _ => new TelegramBotClient(new TelegramBotClientOptions(token) { RetryCount = 1 }));

    public static IServiceCollection AddTelegramServices(this IServiceCollection services) =>
        services
            .AddSingleton<BotProfile>()
            .AddSingleton<BotSetup>()
            .AddSingleton<TelegramUpdateReceiver>()
            .AddSingleton<TelegramUpdateReader>()
            .AddScoped<BotSender>()
            .AddScoped<GroupChatService>()
            .AddScoped<JoinService>()
            .AddScoped<PollService>()
            .AddScoped<RestoredDataService>()
            .AddScoped<ReminderConditions>()
            .AddScoped<ReminderService>()
            .AddScoped<ReminderReportService>()
            .AddScoped<StatisticsService>()
            .AddScoped<MonthlyTopService>()
            .AddScoped<PlayerVoteService>()
            .AddScoped<VotingMessageService>()
            .AddScoped<OutboxSender>()
            .AddSingleton<PublishedMessages>()
            .AddScoped<OutboxDispatcher>()
            .AddScoped<BalanceService>()
            .AddScoped<PaymentReviewService>()
            .AddScoped<TelegramUpdateHandler>();

    public static IServiceCollection AddJobs(this IServiceCollection services) =>
        services
            .AddSingleton<JobSignals>()
            .AddSingleton<JobSteps>()
            .AddSingleton<DueMessagesJob>()
            .AddSingleton<DuePaymentsJob>();

    public static IServiceCollection AddOutboxQueue(this IServiceCollection services, string connectionString)
    {
        var uri = new Uri(connectionString);

        return services
            .AddSingleton(provider => new RabbitMqOutboxQueue(
                uri,
                provider.GetRequiredService<ILogger<RabbitMqOutboxQueue>>()))
            .AddSingleton<IOutboxQueue>(provider => provider.GetRequiredService<RabbitMqOutboxQueue>());
    }

    public static IServiceCollection AddMonobank(this IServiceCollection services, string? token)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<MonobankRequestGate>();
        services.Configure<MonobankOptions>(options => options.Token = token);
        services
            .AddHttpClient<MonobankClient>(client =>
            {
                client.BaseAddress = new Uri("https://api.monobank.ua/");
                client.Timeout = TimeSpan.FromSeconds(30);
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .RemoveAllLoggers();

        return services;
    }
}
