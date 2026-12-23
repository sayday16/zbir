using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Groups;
using Zbir.Domain.Ledger;
using Zbir.Infrastructure.Payments;

namespace Zbir.Infrastructure.Tests.Payments;

public class AttendanceServiceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private readonly PaymentScenario _scenario = new(postgres);

    [Fact]
    public async Task ConfirmAsync_TwoUnpaidGames_CarriesDebtOver()
    {
        var member = await _scenario.StartAsync();

        await _scenario.ConfirmAsync(await _scenario.AddGameAsync(), member);
        Assert.Equal(-2000, await _scenario.GetBalanceAsync(member));

        await _scenario.ConfirmAsync(await _scenario.AddGameAsync(), member);
        Assert.Equal(-4000, await _scenario.GetBalanceAsync(member));
    }

    [Fact]
    public async Task ConfirmAsync_PaidForTwoGames_UsesPrepaymentOnlyForAttendedGames()
    {
        var member = await _scenario.StartAsync();
        await _scenario.SaveAsync(LedgerEntry.Payment(member, 4000, PaymentScenario.StartedAt));
        await _scenario.AddGameAsync();

        Assert.Equal(4000, await _scenario.GetBalanceAsync(member));

        await _scenario.ConfirmAsync(await _scenario.AddGameAsync(), member);
        await _scenario.ConfirmAsync(await _scenario.AddGameAsync(), member);

        Assert.Equal(0, await _scenario.GetBalanceAsync(member));
    }

    [Fact]
    public async Task ConfirmAsync_RepeatedAndConcurrent_ChargesOnce()
    {
        var member = await _scenario.StartAsync();
        var game = await _scenario.AddGameAsync();

        var charged = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => _scenario.ConfirmAsync(game, member)));

        Assert.Equal(1, charged.Sum());
        Assert.Equal(-2000, await _scenario.GetBalanceAsync(member));
    }

    [Fact]
    public async Task RevokeAsync_ThenConfirmAgain_KeepsHistoryAndChargesOnce()
    {
        var member = await _scenario.StartAsync();
        var game = await _scenario.AddGameAsync();
        await _scenario.ConfirmAsync(game, member);

        Assert.True(await _scenario.RevokeAsync(game, member));
        Assert.False(await _scenario.RevokeAsync(game, member));
        Assert.Equal(0, await _scenario.GetBalanceAsync(member));

        await _scenario.ConfirmAsync(game, member);

        Assert.Equal(-2000, await _scenario.GetBalanceAsync(member));
        Assert.Equal(3, await _scenario.QueryAsync(
            dbContext => dbContext.LedgerEntries.CountAsync(entry => entry.MemberId == member.Id)));
    }

    [Fact]
    public async Task ConfirmAsync_PriceChanged_AffectsOnlyNewGames()
    {
        var member = await _scenario.StartAsync();
        await _scenario.ConfirmAsync(await _scenario.AddGameAsync(), member);
        await _scenario.QueryAsync(async dbContext =>
        {
            (await dbContext.Groups.SingleAsync(group => group.Id == member.GroupId)).SetGamePrice(2500);
            return await dbContext.SaveChangesAsync();
        });

        await _scenario.ConfirmAsync(await _scenario.AddGameAsync(), member);

        Assert.Equal(-4500, await _scenario.GetBalanceAsync(member));
    }

    [Fact]
    public async Task ConfirmAsync_MemberOfAnotherGroup_ChargesNobody()
    {
        var member = await _scenario.StartAsync();
        var game = await _scenario.AddGameAsync();
        var stranger = Member.Create(Guid.NewGuid(), "Stranger", PaymentScenario.StartedAt);

        await Assert.ThrowsAsync<PaymentException>(() => _scenario.ConfirmAsync(game, member, stranger));
        Assert.Equal(0, await _scenario.GetBalanceAsync(member));
    }
}
