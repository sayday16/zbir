using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Telegram.Bot.Exceptions;
using Zbir.Domain.Groups;
using Zbir.Domain.Ledger;
using Zbir.Domain.Outbox;
using Zbir.Domain.Payments;
using Zbir.Domain.Reminders;
using Zbir.Infrastructure.Monobank;
using Zbir.Infrastructure.Payments;
using Zbir.Infrastructure.Telegram;

namespace Zbir.Infrastructure.Tests.Telegram;

public abstract class ReminderTests(PostgresFixture postgres, RabbitMqFixture? rabbitMq)
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private const string PaymentUrl = "https://send.monobank.test/jar/test";

    private static readonly DateTimeOffset CountsFrom = TelegramScenario.Kyiv("2026-01-10T00:00");
    private static readonly DateTimeOffset PaidAt = TelegramScenario.Kyiv("2026-01-20T12:30");
    private static readonly DateOnly Tuesday = new(2026, 1, 20);

    private readonly long _playerId = TelegramScenario.NewTelegramId();
    private TelegramScenario _scenario = new(postgres) { RabbitMq = rabbitMq };

    [Fact]
    public async Task SendDue_Debtor_GetsOnePrivateReminder()
    {
        await StartAsync();
        await AddDebtorAsync("Андрій Тестовий", _playerId, 4000);

        await SendDueAsync();
        _scenario.Time.Advance(TimeSpan.FromMinutes(5));
        await SendDueAsync();

        Assert.Equal(
            "Привіт! За футзал у групі «Thursday Futsal» у тебе борг 40 грн.\n\n"
            + $"Поповнити банку: {PaymentUrl}\n\n"
            + "Якщо вже оплатив(-ла), оплата з'явиться протягом кількох хвилин. Перевірити: /balance",
            Assert.Single(_scenario.Bot.TextsTo(_playerId)));
        Assert.Equal(ReminderStatus.Sent, (await LoadReminderAsync())?.Status);
    }

    [Fact]
    public async Task SendDue_NextWeek_RemindsAgain()
    {
        await StartAsync();
        await AddDebtorAsync("Андрій Тестовий", _playerId);
        await SendDueAsync();
        _scenario.Time.Advance(TimeSpan.FromDays(7));

        await SendDueAsync();

        Assert.Equal(2, _scenario.Bot.TextsTo(_playerId).Count);
    }

    [Fact]
    public async Task SendDue_NoDebt_SendsNothing()
    {
        await StartAsync();
        await AddMemberAsync("Андрій Тестовий", _playerId);

        await SendDueAsync();

        Assert.Empty(_scenario.Bot.TextsTo(_playerId));
    }

    [Fact]
    public async Task SendDue_RemindersOff_SendsNothing()
    {
        await StartAsync();
        await AddDebtorAsync("Андрій Тестовий", _playerId);
        await RemoveScheduleAsync();

        await SendDueAsync();

        Assert.Empty(_scenario.Bot.TextsTo(_playerId));
    }

    [Fact]
    public async Task SendDue_ConcurrentRuns_SendOneReminder()
    {
        await StartAsync();
        await AddDebtorAsync("Андрій Тестовий", _playerId);

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => SendDueAsync()));

        Assert.Single(_scenario.Bot.TextsTo(_playerId));
    }

    [Fact]
    public async Task SendDue_ProcessStoppedWhileSending_DoesNotRepeat()
    {
        await StartAsync();
        await AddDebtorAsync("Андрій Тестовий", _playerId);
        await QueueDueAsync();
        await StartSendingAsync();
        _scenario.Time.Advance(TimeSpan.FromHours(1));

        await SendDueAsync();

        Assert.Empty(_scenario.Bot.TextsTo(_playerId));
        Assert.Equal(ReminderStatus.Unconfirmed, (await LoadReminderAsync())?.Status);
    }

    [Theory]
    [MemberData(nameof(UnknownDeliveries))]
    public async Task SendDue_UnknownDelivery_DoesNotRepeatButRemindsOthers(Exception failure)
    {
        await StartAsync();
        var otherId = TelegramScenario.NewTelegramId();
        await AddDebtorAsync("Андрій Тестовий", _playerId);
        await AddDebtorAsync("Богдан Тестовий", otherId);
        _scenario.Bot.MessageFailures[_playerId] = failure;
        await SendDueAsync();
        _scenario.Bot.MessageFailures.Clear();
        _scenario.Time.Advance(TimeSpan.FromHours(1));

        await SendDueAsync();
        await SendDueAsync();

        Assert.Single(_scenario.Bot.TextsTo(_playerId));
        Assert.Single(_scenario.Bot.TextsTo(otherId));
        Assert.EndsWith(
            "я його не повторюю:\nАндрій Тестовий: 20 грн",
            Assert.Single(_scenario.Bot.TextsTo(_scenario.OrganizerId), text => text.Contains("Не знаю")));
    }

    [Theory]
    [MemberData(nameof(CertainFailures))]
    public async Task SendDue_CertainlyNotDelivered_SendsLaterOnce(Exception failure)
    {
        await StartAsync();
        await AddDebtorAsync("Андрій Тестовий", _playerId);
        _scenario.Bot.MessageFailures[_playerId] = failure;
        await SendDueAsync();
        await SendDueAsync();
        Assert.Single(_scenario.Bot.TextsTo(_playerId));
        _scenario.Bot.MessageFailures.Clear();
        _scenario.Time.Advance(TimeSpan.FromMinutes(1));

        await SendDueAsync();
        await SendDueAsync();

        Assert.Equal(2, _scenario.Bot.TextsTo(_playerId).Count);
        Assert.Equal(ReminderStatus.Sent, (await LoadReminderAsync())?.Status);
    }

    [Fact]
    public async Task SendDue_UnreachableDebtors_AreReportedToOrganizerOnce()
    {
        await StartAsync();
        await AddDebtorAsync("Андрій Тестовий", _playerId);
        await AddDebtorAsync("Богдан Тестовий", telegramUserId: null, 1750);
        _scenario.Bot.MessageFailures[_playerId] = new ApiRequestException("Forbidden: bot was blocked by the user", 403);

        await SendDueAsync();
        await SendDueAsync();

        Assert.Single(_scenario.Bot.TextsTo(_playerId));
        Assert.EndsWith(
            "\nАндрій Тестовий: 20 грн\nБогдан Тестовий: 17,50 грн",
            Assert.Single(_scenario.Bot.TextsTo(_scenario.OrganizerId), text => text.Contains("напиши їм особисто")));
    }

    [Fact]
    public async Task SendDue_FreshStatementCoversDebt_SendsNothing()
    {
        await StartAsync();
        await AddDebtorAsync("Андрій Тестовий", _playerId);
        _scenario.Statement.Add("Від: Андрій Тестовий", occurredAt: PaidAt);

        await SendDueAsync();

        Assert.Empty(_scenario.Bot.TextsTo(_playerId));
    }

    [Fact]
    public async Task SendDue_FreshStatementCoversPart_RemindsAboutRest()
    {
        await StartAsync();
        await AddDebtorAsync("Андрій Тестовий", _playerId, 4000);
        _scenario.Statement.Add("Від: Андрій Тестовий", occurredAt: PaidAt);

        await SendDueAsync();

        Assert.Contains("борг 20 грн", Assert.Single(_scenario.Bot.TextsTo(_playerId)));
    }

    [Fact]
    public async Task SendDue_StatementUnavailable_WaitsForFreshOne()
    {
        await StartAsync();
        await AddDebtorAsync("Андрій Тестовий", _playerId);
        _scenario.Statement.Failure = new MonobankException("Monobank request failed.");
        await SendDueAsync();
        Assert.Empty(_scenario.Bot.TextsTo(_playerId));
        _scenario.Statement.Failure = null;

        await SendDueAsync();

        Assert.Single(_scenario.Bot.TextsTo(_playerId));
    }

    [Fact]
    public async Task SendDue_StatementUnavailableUntilEvening_SkipsThisWeek()
    {
        await StartAsync();
        await AddDebtorAsync("Андрій Тестовий", _playerId);
        _scenario.Statement.Failure = new MonobankException("Monobank request failed.");
        await SendDueAsync();
        _scenario.Statement.Failure = null;
        _scenario.Time.AdjustTime(TelegramScenario.Kyiv("2026-01-20T21:00"));

        await SendDueAsync();

        Assert.Empty(_scenario.Bot.TextsTo(_playerId));
    }

    [Fact]
    public async Task SendDue_ImportIsOff_SendsNothing()
    {
        await _scenario.DisposeAsync();
        _scenario = new TelegramScenario(postgres) { RabbitMq = rabbitMq, ImportsPayments = false };
        await StartAsync();
        await AddDebtorAsync("Андрій Тестовий", _playerId);

        await SendDueAsync();

        Assert.Empty(_scenario.Bot.TextsTo(_playerId));
    }

    [Fact]
    public async Task SendDue_WaitingPayment_AsksOrganizerOnceAndRemindsAfterReview()
    {
        await StartAsync();
        await AddDebtorAsync("Андрій Тестовий", _playerId);
        var externalId = _scenario.Statement.Add("Від: Невідомий", occurredAt: PaidAt);

        await SendDueAsync();
        await SendDueAsync();
        Assert.Empty(_scenario.Bot.TextsTo(_playerId));
        Assert.Single(_scenario.Bot.TextsTo(_scenario.OrganizerId), text => text.Contains("нерозібрані платежі: 1"));

        await IgnorePaymentAsync(externalId);
        await SendDueAsync();
        Assert.Single(_scenario.Bot.TextsTo(_playerId));
    }

    [Fact]
    public async Task SendDue_PaymentReviewedWithButtons_RemindsOnlyWhoStillOwes()
    {
        await StartAsync();
        var otherId = TelegramScenario.NewTelegramId();
        await AddDebtorAsync("Андрій Тестовий", _playerId);
        await AddDebtorAsync("Богдан Вигаданий", otherId);
        _scenario.Statement.Add("Від: Невідомий", occurredAt: PaidAt);
        await SendDueAsync();
        Assert.Empty(_scenario.Bot.TextsTo(otherId));

        await _scenario.PressAsync(_scenario.OrganizerId, "Інший учасник");
        await _scenario.PressAsync(_scenario.OrganizerId, "Андрій Тестовий");
        await _scenario.PressAsync(_scenario.OrganizerId, "Лише цей раз");
        await SendDueAsync();

        Assert.Empty(_scenario.Bot.TextsTo(_playerId));
        Assert.Single(_scenario.Bot.TextsTo(otherId));
    }

    [Fact]
    public async Task SendDue_GroupWithoutJar_RemindsWithoutStatement()
    {
        await StartAsync(connectsJar: false);
        await AddDebtorAsync("Андрій Тестовий", _playerId);
        _scenario.Statement.Failure = new MonobankException("Monobank request failed.");

        await SendDueAsync();

        Assert.Equal(
            "Привіт! За футзал у групі «Thursday Futsal» у тебе борг 20 грн.\n\n"
            + "Якщо вже оплатив(-ла), скажи організатору. Перевірити: /balance",
            Assert.Single(_scenario.Bot.TextsTo(_playerId)));
    }

    [Fact]
    public async Task Retry_StatementUnavailable_WaitsForFreshOne()
    {
        await StartWithFailedAttemptAsync();
        _scenario.Statement.Failure = new MonobankException("Monobank request failed.");
        _scenario.Time.Advance(TimeSpan.FromMinutes(3));
        await SendDueAsync();
        Assert.Single(_scenario.Bot.TextsTo(_playerId));
        _scenario.Statement.Failure = null;
        _scenario.Time.Advance(TimeSpan.FromMinutes(5));

        await SendDueAsync();

        Assert.Equal(2, _scenario.Bot.TextsTo(_playerId).Count);
    }

    [Fact]
    public async Task Retry_PaidMeanwhile_IsCancelled()
    {
        await StartWithFailedAttemptAsync();
        _scenario.Time.Advance(TimeSpan.FromMinutes(3));
        _scenario.Statement.Add("Від: Андрій Тестовий", occurredAt: PaidAt);

        await SendDueAsync();

        Assert.Single(_scenario.Bot.TextsTo(_playerId));
        Assert.Equal(ReminderStatus.Cancelled, (await LoadReminderAsync())?.Status);
    }

    [Fact]
    public async Task Retry_DebtChangedMeanwhile_ShowsCurrentDebt()
    {
        await StartWithFailedAttemptAsync(debtKopecks: 4000);
        _scenario.Time.Advance(TimeSpan.FromMinutes(3));
        _scenario.Statement.Add("Від: Андрій Тестовий", occurredAt: PaidAt);

        await SendDueAsync();

        Assert.Contains("борг 20 грн", _scenario.Bot.TextsTo(_playerId)[^1]);
        Assert.Equal(2000, (await LoadReminderAsync())?.DebtKopecks);
    }

    [Fact]
    public async Task Retry_NewWaitingPayment_AsksOrganizerFirst()
    {
        await StartWithFailedAttemptAsync();
        _scenario.Time.Advance(TimeSpan.FromMinutes(3));
        var externalId = _scenario.Statement.Add("Від: Невідомий", occurredAt: PaidAt);
        await SendDueAsync();
        await SendDueAsync();
        Assert.Single(_scenario.Bot.TextsTo(_playerId));
        Assert.Single(_scenario.Bot.TextsTo(_scenario.OrganizerId), text => text.Contains("нерозібрані платежі: 1"));
        await IgnorePaymentAsync(externalId);
        _scenario.Time.Advance(TimeSpan.FromMinutes(5));

        await SendDueAsync();

        Assert.Equal(2, _scenario.Bot.TextsTo(_playerId).Count);
    }

    [Fact]
    public async Task Retry_NoConnectionUntilEvening_ReportsToOrganizer()
    {
        await StartWithFailedAttemptAsync();
        _scenario.Time.AdjustTime(TelegramScenario.Kyiv("2026-01-20T21:00"));

        await SendDueAsync();
        await SendDueAsync();

        Assert.Single(_scenario.Bot.TextsTo(_playerId));
        Assert.Equal(ReminderStatus.Expired, (await LoadReminderAsync())?.Status);
        Assert.EndsWith(
            "\nАндрій Тестовий: 20 грн",
            Assert.Single(_scenario.Bot.TextsTo(_scenario.OrganizerId), text => text.Contains("напиши їм особисто")));
    }

    [Fact]
    public async Task Retry_RemindersTurnedOff_IsCancelled()
    {
        await StartWithFailedAttemptAsync();
        await RemoveScheduleAsync();
        _scenario.Time.Advance(TimeSpan.FromMinutes(1));

        await SendDueAsync();

        Assert.Single(_scenario.Bot.TextsTo(_playerId));
        Assert.Equal(ReminderStatus.Cancelled, (await LoadReminderAsync())?.Status);
    }

    [Fact]
    public async Task Restored_BackupFromBeforeReminders_RemindsOnlyNextWeek()
    {
        await StartAsync();
        await AddDebtorAsync("Андрій Тестовий", _playerId);
        _scenario.Time.Advance(TimeSpan.FromHours(1));
        await AssumeEverythingSentAsync();

        await SendDueAsync();
        Assert.Empty(_scenario.Bot.TextsTo(_playerId));

        _scenario.Time.Advance(TimeSpan.FromDays(7));
        await SendDueAsync();
        Assert.Single(_scenario.Bot.TextsTo(_playerId));
    }

    [Fact]
    public async Task Restored_BeforeReminderTime_RemindsAsUsual()
    {
        await StartAsync();
        await AddDebtorAsync("Андрій Тестовий", _playerId);
        _scenario.Time.AdjustTime(TelegramScenario.Kyiv("2026-01-20T12:00"));
        await AssumeEverythingSentAsync();
        _scenario.Time.Advance(TimeSpan.FromHours(1));

        await SendDueAsync();

        Assert.Single(_scenario.Bot.TextsTo(_playerId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Restored_UnfinishedReminder_IsNotRepeatedAndIsReported(bool isSending)
    {
        await StartAsync();
        await AddDebtorAsync("Андрій Тестовий", _playerId);
        await QueueDueAsync();

        if (isSending)
        {
            await StartSendingAsync();
        }

        await AssumeEverythingSentAsync();
        await SendDueAsync();
        await SendDueAsync();

        Assert.Empty(_scenario.Bot.TextsTo(_playerId));
        Assert.Equal(ReminderStatus.Unconfirmed, (await LoadReminderAsync())?.Status);
        Assert.Single(_scenario.Bot.TextsTo(_scenario.OrganizerId), text => text.Contains("Не знаю"));
    }

    [Fact]
    public async Task Database_SecondReminderOnSameDay_IsRejected()
    {
        await StartAsync();
        var member = await AddDebtorAsync("Андрій Тестовий", _playerId);
        await SendDueAsync();
        var round = ReminderRound.Create(_scenario.Group.Id, Tuesday);

        await Assert.ThrowsAsync<DbUpdateException>(() => _scenario.SaveAsync(
            Reminder.Start(round, member.Id, 2000, _scenario.Time.GetUtcNow())));
    }

    [Fact]
    public async Task Database_SecondMessageForReminder_IsRejected()
    {
        await StartAsync();
        await AddDebtorAsync("Андрій Тестовий", _playerId);
        await SendDueAsync();
        var reminder = await LoadReminderAsync();

        await Assert.ThrowsAsync<DbUpdateException>(() => _scenario.SaveAsync(
            OutboxMessage.CreateForReminder(reminder!, _playerId, "Text", _scenario.Time.GetUtcNow())));
    }

    public static TheoryData<Exception> UnknownDeliveries() =>
    [
        new RequestException("Request timed out", new TaskCanceledException()),
        new ApiRequestException("Bad Gateway", 502)
    ];

    public static TheoryData<Exception> CertainFailures() =>
    [
        new ApiRequestException("Too Many Requests", 429),
        new RequestException(
            "No connection",
            new HttpRequestException(HttpRequestError.ConnectionError, "No connection"))
    ];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await RemoveScheduleAsync();
        await _scenario.DisposeAsync();
    }

    private async Task StartAsync(bool connectsJar = true)
    {
        await _scenario.ConnectAsync();
        await _scenario.SaveAsync(ReminderSchedule.Create(
            _scenario.Group.Id,
            DayOfWeek.Tuesday,
            new TimeOnly(13, 0),
            _scenario.Time.GetUtcNow()));

        if (connectsJar)
        {
            var owner = await AddMemberAsync("Власник Банки", telegramUserId: null);
            var jar = JarConnection.Create($"test-jar-{Guid.NewGuid()}", owner, CountsFrom);
            jar.SetPaymentUrl(PaymentUrl);
            await _scenario.SaveAsync(jar);
        }

        _scenario.Time.AdjustTime(TelegramScenario.Kyiv("2026-01-20T13:00"));
    }

    private async Task<Member> AddMemberAsync(string name, long? telegramUserId)
    {
        var member = Member.Create(_scenario.Group.Id, name, CountsFrom);

        if (telegramUserId is { } id)
        {
            member.LinkTelegram(id);
        }

        await _scenario.SaveAsync(member);

        return member;
    }

    private async Task<Member> AddDebtorAsync(string name, long? telegramUserId, long debtKopecks = 2000)
    {
        var member = await AddMemberAsync(name, telegramUserId);
        await _scenario.SaveAsync(LedgerEntry.Charge(member, debtKopecks, _scenario.Time.GetUtcNow()));

        return member;
    }

    private async Task StartWithFailedAttemptAsync(long debtKopecks = 2000)
    {
        await StartAsync();
        await AddDebtorAsync("Андрій Тестовий", _playerId, debtKopecks);
        _scenario.Bot.MessageFailures[_playerId] = new RequestException(
            "No connection",
            new HttpRequestException(HttpRequestError.ConnectionError, "No connection"));
        await SendDueAsync();
        _scenario.Bot.MessageFailures.Clear();
        Assert.Single(_scenario.Bot.TextsTo(_playerId));
    }

    private async Task SendDueAsync()
    {
        await QueueDueAsync();
        await _scenario.SendOutboxAsync();
    }

    private async Task QueueDueAsync()
    {
        await using var scope = _scenario.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ReminderService>().QueueDueAsync(CancellationToken.None);
    }

    private async Task AssumeEverythingSentAsync()
    {
        await using var scope = _scenario.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RestoredDataService>()
            .AssumeEverythingSentAsync(CancellationToken.None);
    }

    private async Task StartSendingAsync()
    {
        await using var dbContext = postgres.CreateContext();
        var message = await dbContext.OutboxMessages.SingleAsync(message => message.GroupId == _scenario.Group.Id);
        message.StartAttempt(_scenario.Time.GetUtcNow());
        await dbContext.SaveChangesAsync();
    }

    private async Task IgnorePaymentAsync(string externalId)
    {
        await using var dbContext = postgres.CreateContext();
        var transaction = await dbContext.BankTransactions.SingleAsync(payment => payment.ExternalId == externalId);
        await new PaymentService(dbContext, _scenario.Time).IgnoreAsync(transaction.Id);
    }

    private Task<Reminder?> LoadReminderAsync() => _scenario.QueryAsync(
        dbContext => dbContext.Reminders.SingleOrDefaultAsync(reminder => reminder.GroupId == _scenario.Group.Id));

    private Task<int> RemoveScheduleAsync() => _scenario.QueryAsync(
        dbContext => dbContext.ReminderSchedules
            .Where(schedule => schedule.GroupId == _scenario.Group.Id)
            .ExecuteDeleteAsync());
}
