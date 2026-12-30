using Zbir.Domain.Groups;
using Zbir.Domain.Ledger;
using Zbir.Domain.Payments;

namespace Zbir.Infrastructure.Tests.Telegram;

public sealed class BalanceServiceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly TelegramScenario _scenario = new(postgres);
    private readonly long _playerId = TelegramScenario.NewTelegramId();

    [Fact]
    public async Task Balance_FreshImport_ShowsDebtTimeAndHint()
    {
        var member = await AddMemberAsync();
        var jar = CreateJar(member);
        jar.CompleteImport(_scenario.Time.GetUtcNow(), _scenario.Time.GetUtcNow());
        await _scenario.SaveAsync(jar, LedgerEntry.Charge(member, 4000, _scenario.Time.GetUtcNow()));

        var text = await AskAsync();

        Assert.Contains("Твій борг: 40 грн", text);
        Assert.Contains("18.01.2026 15:00", text);
        Assert.Contains("протягом кількох хвилин", text);
    }

    [Fact]
    public async Task Balance_OldImport_DoesNotPromiseQuickUpdate()
    {
        var member = await AddMemberAsync();
        var jar = CreateJar(member);
        jar.CompleteImport(_scenario.Time.GetUtcNow(), _scenario.Time.GetUtcNow());
        await _scenario.SaveAsync(jar);
        _scenario.Time.Advance(TimeSpan.FromHours(3));
        _scenario.Statement.Failure = new HttpRequestException("No connection");

        Assert.Contains("затримується", await AskAsync());
    }

    [Fact]
    public async Task Balance_OldImport_IsRefreshedBeforeAnswer()
    {
        var member = await AddMemberAsync();
        var jar = CreateJar(member);
        jar.CompleteImport(_scenario.Time.GetUtcNow(), _scenario.Time.GetUtcNow());
        await _scenario.SaveAsync(jar, LedgerEntry.Charge(member, 4000, _scenario.Time.GetUtcNow()));
        _scenario.Time.Advance(TimeSpan.FromHours(3));
        _scenario.Statement.Add(
            "Від: Андрій Тестовий",
            amountKopecks: 5000,
            occurredAt: _scenario.Time.GetUtcNow() - TimeSpan.FromMinutes(1));

        var text = await AskAsync();

        Assert.Contains("На балансі: 10 грн", text);
        Assert.Contains("18.01.2026 18:00", text);
    }

    [Fact]
    public async Task Balance_NoJar_SaysOrganizerRecordsPayments()
    {
        var member = await AddMemberAsync();
        await _scenario.SaveAsync(LedgerEntry.Payment(member, 2050, _scenario.Time.GetUtcNow()));

        var text = await AskAsync();

        Assert.Contains("На балансі: 20,50 грн", text);
        Assert.Contains("Оплати відмічає організатор", text);
    }

    [Fact]
    public async Task Balance_Stranger_SeesNoGroupData()
    {
        await AddMemberAsync();
        var strangerId = TelegramScenario.NewTelegramId();

        await _scenario.WriteAsync(strangerId, "/balance");

        Assert.DoesNotContain(_scenario.Group.Name, _scenario.Bot.LastMessageTo(strangerId).Text);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => _scenario.DisposeAsync().AsTask();

    private async Task<Member> AddMemberAsync()
    {
        var member = Member.Create(_scenario.Group.Id, "Андрій Тестовий", _scenario.Time.GetUtcNow());
        member.LinkTelegram(_playerId);
        await _scenario.SaveAsync(_scenario.Group, member);

        return member;
    }

    private JarConnection CreateJar(Member owner) =>
        JarConnection.Create($"test-jar-{Guid.NewGuid()}", owner, _scenario.Time.GetUtcNow());

    private async Task<string> AskAsync()
    {
        await _scenario.WriteAsync(_playerId, "/balance");

        return _scenario.Bot.LastMessageTo(_playerId).Text;
    }
}
