using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Payments;
using Zbir.Infrastructure.Payments;

namespace Zbir.Infrastructure.Tests.Payments;

public class StatementImporterTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private readonly PaymentScenario _scenario = new(postgres);
    private readonly FakeStatementSource _source = new();

    [Fact]
    public async Task ImportAsync_SameStatementTwice_CountsPaymentOnce()
    {
        await _scenario.StartAsync();
        var member = await _scenario.AddMemberAsync("Андрій Тестовий");
        _source.Add("Від: Testovyi Andrii");

        Assert.Equal(new ImportResult(1, 1, 0, 0, 0), await ImportAsync());
        Assert.Equal(new ImportResult(0, 0, 0, 0, 0), await ImportAsync());
        Assert.Equal(2000, await _scenario.GetBalanceAsync(member));
    }

    [Fact]
    public async Task ImportAsync_ConcurrentImports_CountPaymentOnce()
    {
        await _scenario.StartAsync();
        var member = await _scenario.AddMemberAsync("Андрій Тестовий");
        _source.Add("Від: Андрій Тестовий");

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => ImportAsync()));

        Assert.Equal(1, results.Sum(result => result.Credited));
        Assert.Equal(2000, await _scenario.GetBalanceAsync(member));
    }

    [Fact]
    public async Task ImportAsync_TwoEqualPayments_CountsBoth()
    {
        await _scenario.StartAsync();
        var member = await _scenario.AddMemberAsync("Андрій Тестовий");
        _source.Add("Від: Андрій Тестовий");
        _source.Add("Від: Андрій Тестовий");

        await ImportAsync();

        Assert.Equal(4000, await _scenario.GetBalanceAsync(member));
    }

    [Theory]
    [InlineData("Від: 🦊")]
    [InlineData("Від: ")]
    [InlineData(null)]
    [InlineData("Від: Андрій Інший")]
    [InlineData("Від: Однакове Ім'я")]
    public async Task ImportAsync_UnclearPayer_WaitsForOrganizer(string? description)
    {
        await _scenario.StartAsync();
        await _scenario.AddMemberAsync("Андрій Тестовий");
        await _scenario.AddMemberAsync("Однакове Ім'я");
        await _scenario.AddMemberAsync("Ім'я Однакове");
        _source.Add(description, comment: "за гру");

        var result = await ImportAsync();

        Assert.Equal(1, result.Pending);
        Assert.False(await _scenario.QueryAsync(
            dbContext => dbContext.LedgerEntries.AnyAsync(entry => entry.GroupId == _scenario.Group.Id)));
    }

    [Fact]
    public async Task ImportAsync_OwnerCard_CreditsJarOwner()
    {
        var owner = await _scenario.StartAsync();
        _source.Add("З Чорної картки", comment: "за друга");

        await ImportAsync();

        Assert.Equal(2000, await _scenario.GetBalanceAsync(owner));
    }

    [Fact]
    public async Task ImportAsync_ConfirmationRequired_WaitsForOrganizer()
    {
        await _scenario.StartAsync();
        await _scenario.AddMemberAsync("Андрій Тестовий");
        await _scenario.QueryAsync(async dbContext =>
        {
            (await dbContext.Groups.SingleAsync(group => group.Id == _scenario.Group.Id)).SetFullNameMatching(false);
            return await dbContext.SaveChangesAsync();
        });
        _source.Add("Від: Андрій Тестовий");

        Assert.Equal(new ImportResult(1, 0, 1, 0, 0), await ImportAsync());
    }

    [Fact]
    public async Task ImportAsync_MemberAddedLater_CreditsWaitingPayment()
    {
        await _scenario.StartAsync();
        _source.Add("Від: Андрій Тестовий");
        await ImportAsync();
        var member = await _scenario.AddMemberAsync("Андрій Тестовий");

        Assert.Equal(new ImportResult(0, 1, 0, 0, 0), await ImportAsync());
        Assert.Equal(2000, await _scenario.GetBalanceAsync(member));
    }

    [Fact]
    public async Task ImportAsync_Withdrawal_ChangesNoBalance()
    {
        var owner = await _scenario.StartAsync();
        _source.Add("З Чорної картки", amountKopecks: -2000);

        Assert.Equal(new ImportResult(1, 0, 0, 1, 0), await ImportAsync());
        Assert.Equal(0, await _scenario.GetBalanceAsync(owner));
    }

    [Fact]
    public async Task ImportAsync_OperationBeforeStartDate_IsSkipped()
    {
        var owner = await _scenario.StartAsync();
        _source.Add("З Чорної картки", occurredAt: PaymentScenario.StartedAt.AddSeconds(-1));

        Assert.Equal(0, (await ImportAsync()).Added);
        Assert.Equal(0, await _scenario.GetBalanceAsync(owner));
    }

    [Fact]
    public async Task ImportAsync_StatementFailsHalfway_SavesNothingAndRecovers()
    {
        var owner = await _scenario.StartAsync();
        _source.Add("З Чорної картки");
        _source.Failure = new HttpRequestException("Connection lost");

        await Assert.ThrowsAsync<HttpRequestException>(ImportAsync);
        Assert.Equal(0, await _scenario.GetBalanceAsync(owner));
        Assert.Null((await GetConnectionAsync()).LastImportedAt);

        _source.Failure = null;
        await ImportAsync();

        Assert.Equal(2000, await _scenario.GetBalanceAsync(owner));
    }

    [Fact]
    public async Task ImportAsync_LongHold_IsCreditedAfterSettlement()
    {
        var owner = await _scenario.StartAsync();
        var id = _source.Add("З Чорної картки", isOnHold: true);

        Assert.Equal(new ImportResult(0, 0, 0, 0, 1), await ImportAsync());
        _scenario.Time.Advance(TimeSpan.FromDays(30));
        await ImportAsync();
        _source.Settle(id);
        await ImportAsync();

        Assert.Equal(2000, await _scenario.GetBalanceAsync(owner));
    }

    [Fact]
    public async Task ImportAsync_NextImport_ReadsOnlyRecentOperations()
    {
        await _scenario.StartAsync();
        _scenario.Time.Advance(TimeSpan.FromDays(30));
        await ImportAsync();
        await ImportAsync();

        Assert.Equal(_scenario.Time.GetUtcNow() - JarConnection.ImportOverlap, _source.RequestedFrom);
    }

    private Task<JarConnection> GetConnectionAsync() =>
        _scenario.QueryAsync(dbContext => dbContext.JarConnections
            .SingleAsync(connection => connection.GroupId == _scenario.Group.Id));

    private Task<ImportResult> ImportAsync() =>
        _scenario.QueryAsync(dbContext =>
            new StatementImporter(dbContext, _source, _scenario.Time).ImportAsync(_scenario.Group.Id));
}
