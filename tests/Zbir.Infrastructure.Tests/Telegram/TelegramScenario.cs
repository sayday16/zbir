using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Telegram.Bot;
using Telegram.Bot.Requests;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;
using Zbir.Domain;
using Zbir.Domain.Groups;
using Zbir.Domain.Outbox;
using Zbir.Domain.Polls;
using Zbir.Infrastructure.Messaging;
using Zbir.Infrastructure.Payments;
using Zbir.Infrastructure.Persistence;
using Zbir.Infrastructure.Telegram;
using Zbir.Infrastructure.Tests.Payments;

namespace Zbir.Infrastructure.Tests.Telegram;

internal sealed class TelegramScenario(PostgresFixture postgres) : IAsyncDisposable
{
    private ServiceProvider? _services;
    private int _lastUpdateId;

    public static long NewTelegramId() => Random.Shared.NextInt64(1, 1L << 50);

    public Group Group { get; } = Group.Create("Thursday Futsal", Kyiv("2026-01-01T12:00"));

    public long ChatId { get; } = -NewTelegramId();

    public long OrganizerId { get; } = NewTelegramId();

    public string Code { get; } = Guid.NewGuid().ToString("N");

    public FakeBot Bot { get; } = new();

    public FakeStatementSource Statement { get; } = new();

    public RabbitMqFixture? RabbitMq { get; init; }

    public bool ImportsPayments { get; init; } = true;

    public FakeTimeProvider Time { get; } = new(Kyiv("2026-01-18T15:00"));

    public IReadOnlyList<SendPollRequest> Polls => Bot.PollsIn(ChatId);

    public IServiceProvider Services => _services ??= CreateServices();

    public static DateTimeOffset Kyiv(string localTime) =>
        KyivTime.FromLocal(DateTime.Parse(localTime, CultureInfo.InvariantCulture));

    public async Task ConnectAsync()
    {
        Group.IssueConnectionCode(Code, Time.GetUtcNow());
        await SaveAsync(Group);
        await WriteToGroupAsync(OrganizerId, $"/connect {Code}");
    }

    public Task AddScheduleAsync() => SaveAsync(PollSchedule.Create(
        Group.Id,
        DayOfWeek.Sunday,
        new TimeOnly(15, 0),
        DayOfWeek.Monday,
        new TimeOnly(20, 0)));

    public async Task JoinAsync(long userId, string name)
    {
        await EnterNameAsync(userId, name);
        await PressAsync(userId, "Так, правильно");
    }

    public async Task EnterNameAsync(long userId, string name)
    {
        await WriteAsync(userId, $"/start join_{Group.Id:N}");
        await WriteAsync(userId, name);
    }

    public Task WriteAsync(long userId, string text) =>
        HandleAsync(new Update { Message = CreateMessage(userId, userId, ChatType.Private, text) });

    public Task WriteToGroupAsync(long userId, string text) =>
        HandleAsync(new Update { Message = CreateMessage(ChatId, userId, ChatType.Supergroup, text) });

    public Task SendAsync(long userId, Message content)
    {
        content.Chat = new Chat { Id = userId, Type = ChatType.Private };
        content.From = CreateUser(userId);

        return HandleAsync(new Update { Message = content });
    }

    public Task PressAsync(long userId, string buttonText) => PressAsync(userId, FindButton(buttonText));

    public Task PressAsync(long userId, InlineKeyboardButton button) => HandleAsync(new Update
    {
        CallbackQuery = new CallbackQuery
        {
            Id = "query",
            From = CreateUser(userId),
            Data = button.CallbackData,
            Message = new Message { Id = 1, Chat = new Chat { Id = userId, Type = ChatType.Private } }
        }
    });

    public InlineKeyboardButton FindButton(string text) =>
        Bot.Keyboards
            .SelectMany(markup => markup.InlineKeyboard.SelectMany(row => row))
            .Last(button => button.Text == text);

    public Task VoteAsync(long userId, params int[] options) => HandleAsync(new Update
    {
        PollAnswer = new PollAnswer { PollId = Bot.LastPollIdIn(ChatId), User = CreateUser(userId), OptionIds = options }
    });

    public async Task HandleAsync(Update update)
    {
        update.Id = ++_lastUpdateId;
        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TelegramUpdateHandler>()
            .HandleAsync(update, CancellationToken.None);
        await SendOutboxAsync();
    }

    public async Task ImportPaymentsAsync()
    {
        await using (var scope = Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<StatementImporter>().ImportAsync(Group.Id);
        }

        await SendOutboxAsync();
    }

    public async Task SendOutboxAsync()
    {
        for (var round = 0; round < 2; round++)
        {
            await using var scope = Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<OutboxDispatcher>()
                .DispatchAsync(CancellationToken.None);

            if (Services.GetService<OutboxQueueRunner>() is { } runner)
            {
                await runner.WaitUntilHandledAsync();
            }

            await scope.ServiceProvider.GetRequiredService<ReminderReportService>()
                .CompleteRoundsAsync(CancellationToken.None);
        }
    }

    public async Task RestartAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
            _services = null;
        }
    }

    public Task<List<OutboxMessage>> LoadOutboxAsync() => QueryAsync(
        dbContext => dbContext.OutboxMessages.AsNoTracking()
            .Where(message => message.GroupId == Group.Id)
            .OrderBy(message => message.Id)
            .ToListAsync());

    public async Task SendDuePollsAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PollService>().SendDueAsync(CancellationToken.None);
        await SendOutboxAsync();
    }

    public Task<Member?> FindMemberAsync(long telegramUserId) =>
        QueryAsync(dbContext => dbContext.Members.SingleOrDefaultAsync(
            member => member.GroupId == Group.Id && member.TelegramUserId == telegramUserId));

    public async Task<T> QueryAsync<T>(Func<ZbirDbContext, Task<T>> query)
    {
        await using var dbContext = postgres.CreateContext();

        return await query(dbContext);
    }

    public async Task SaveAsync(params object[] entities)
    {
        await using var dbContext = postgres.CreateContext();
        dbContext.AddRange(entities);
        await dbContext.SaveChangesAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await RestartAsync();
        await QueryAsync(dbContext => dbContext.OutboxMessages
            .Where(message => message.GroupId == Group.Id)
            .ExecuteDeleteAsync());
    }

    public static User CreateUser(long id) => new() { Id = id, FirstName = "Test" };

    private static Message CreateMessage(long chatId, long userId, ChatType chatType, string text) => new()
    {
        Chat = new Chat { Id = chatId, Type = chatType },
        From = CreateUser(userId),
        Text = text
    };

    private ServiceProvider CreateServices()
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<TimeProvider>(Time)
            .AddSingleton<ITelegramBotClient>(Bot)
            .AddScoped(_ => postgres.CreateContext())
            .AddScoped<PaymentService>()
            .AddTelegramServices()
            .AddJobs();

        if (ImportsPayments)
        {
            services.AddSingleton<IStatementSource>(Statement)
                .AddScoped<StatementImporter>()
                .AddSingleton<PaymentRefresher>();
        }

        if (RabbitMq is null)
        {
            return services.BuildServiceProvider(validateScopes: true);
        }

        services
            .AddSingleton(provider => new OutboxQueueRunner(
                RabbitMq.CreateQueue(RabbitMqFixture.NewQueueName()),
                provider.GetRequiredService<IServiceScopeFactory>()))
            .AddSingleton<IOutboxQueue>(provider => provider.GetRequiredService<OutboxQueueRunner>());
        var provider = services.BuildServiceProvider(validateScopes: true);
        provider.GetRequiredService<OutboxQueueRunner>().Start();

        return provider;
    }
}
