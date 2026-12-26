using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Groups;
using Zbir.Infrastructure.Payments;

namespace Zbir.Infrastructure.Tests.Payments;

public class PaymentServiceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string Nickname = "Від: 🦊";

    private readonly PaymentScenario _scenario = new(postgres);
    private readonly FakeStatementSource _source = new();

    [Fact]
    public async Task GetWaitingAsync_SimilarName_ShowsPaymentWithSuggestion()
    {
        await _scenario.StartAsync();
        var member = await _scenario.AddMemberAsync("Андрій Тестовий");
        await ImportAsync("Від: Андрій Інший", comment: "за гру");

        var waiting = Assert.Single(await UseAsync(service => service.GetWaitingAsync(_scenario.Group.Id)));

        Assert.Equal("Від: Андрій Інший", waiting.Transaction.Description);
        Assert.Equal("за гру", waiting.Transaction.Comment);
        Assert.Equal(2000, waiting.Transaction.AmountKopecks);
        Assert.Equal([member.Id], waiting.SuggestedMembers.Select(suggested => suggested.Id));
    }

    [Fact]
    public async Task AssignAsync_ConfirmedNickname_IsRememberedForNextPayments()
    {
        await _scenario.StartAsync();
        var member = await _scenario.AddMemberAsync("Андрій Тестовий");
        await AssignAsync(await ImportAsync(Nickname), member);

        await ImportAsync(Nickname);

        Assert.Equal(4000, await _scenario.GetBalanceAsync(member));
    }

    [Fact]
    public async Task AssignAsync_OneTimeDecision_IsNotRemembered()
    {
        await _scenario.StartAsync();
        var member = await _scenario.AddMemberAsync("Андрій Тестовий");
        await AssignAsync(await ImportAsync(Nickname), member, remembersPayer: false);

        await ImportAsync(Nickname);

        Assert.Equal(2000, await _scenario.GetBalanceAsync(member));
    }

    [Fact]
    public async Task AssignAsync_RepeatedAndConcurrent_CreditsOnce()
    {
        await _scenario.StartAsync();
        var member = await _scenario.AddMemberAsync("Андрій Тестовий");
        var transactionId = await ImportAsync(Nickname);

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => AssignAsync(transactionId, member)));

        Assert.Equal(2000, await _scenario.GetBalanceAsync(member));
    }

    [Fact]
    public async Task TryAssignAsync_ConcurrentDecisionsFromSameCard_AppliesOnlyFirst()
    {
        await _scenario.StartAsync();
        var first = await _scenario.AddMemberAsync("Андрій Тестовий");
        var second = await _scenario.AddMemberAsync("Богдан Вигаданий");
        var transactionId = await ImportAsync(Nickname);
        var version = (await UseAsync(service => service.FindReviewAsync(transactionId)))!.Version;

        var results = await Task.WhenAll(new[] { first, second, first, second }.Select(member => UseAsync(
            service => service.TryAssignAsync(
                transactionId,
                [new RequestedShare(member.Id)],
                remembersPayer: false,
                version))));

        Assert.Single(results, isAssigned => isAssigned);
        Assert.Equal(
            2000,
            await _scenario.GetBalanceAsync(first) + await _scenario.GetBalanceAsync(second));
        Assert.Equal(1, await _scenario.QueryAsync(
            dbContext => dbContext.LedgerEntries.CountAsync(entry => entry.BankTransactionId == transactionId)));
    }

    [Fact]
    public async Task TryIgnoreAsync_OldVersion_KeepsCredit()
    {
        await _scenario.StartAsync();
        var member = await _scenario.AddMemberAsync("Андрій Тестовий");
        var transactionId = await ImportAsync(Nickname);
        var version = (await UseAsync(service => service.FindReviewAsync(transactionId)))!.Version;
        await AssignAsync(transactionId, member);

        Assert.False(await UseAsync(service => service.TryIgnoreAsync(transactionId, version)));

        Assert.Equal(2000, await _scenario.GetBalanceAsync(member));
    }

    [Fact]
    public async Task AssignAsync_WrongMemberCorrected_MovesPaymentAndForgetsMistake()
    {
        await _scenario.StartAsync();
        var wrong = await _scenario.AddMemberAsync("Андрій Тестовий");
        var right = await _scenario.AddMemberAsync("Богдан Вигаданий");
        var transactionId = await ImportAsync(Nickname);
        await AssignAsync(transactionId, wrong);

        await AssignAsync(transactionId, right);
        await ImportAsync(Nickname);

        Assert.Equal(0, await _scenario.GetBalanceAsync(wrong));
        Assert.Equal(4000, await _scenario.GetBalanceAsync(right));
    }

    [Fact]
    public async Task AssignAsync_SignatureOfTwoMembers_StaysAmbiguousAfterCorrection()
    {
        await _scenario.StartAsync();
        var first = await _scenario.AddMemberAsync("Андрій Тестовий");
        var second = await _scenario.AddMemberAsync("Богдан Вигаданий");
        var firstPayment = await ImportAsync(Nickname);
        var secondPayment = await ImportAsync(Nickname);
        await AssignAsync(firstPayment, first);
        await AssignAsync(secondPayment, first);
        await AssignAsync(firstPayment, second);

        await ImportAsync(Nickname);

        Assert.Single(await UseAsync(service => service.GetWaitingAsync(_scenario.Group.Id)));
        Assert.Equal(2000, await _scenario.GetBalanceAsync(first));
        Assert.Equal(2000, await _scenario.GetBalanceAsync(second));
    }

    [Fact]
    public async Task AssignAsync_SplitPayment_CreditsEveryoneAndRemembersNobody()
    {
        var owner = await _scenario.StartAsync();
        var member = await _scenario.AddMemberAsync("Андрій Тестовий");
        var transactionId = await ImportAsync(Nickname, 4000);

        await UseAsync(service => service.AssignAsync(
            transactionId,
            [new RequestedShare(owner.Id, 1500), new RequestedShare(member.Id, 2500)],
            remembersPayer: true));

        Assert.Equal(1500, await _scenario.GetBalanceAsync(owner));
        Assert.Equal(2500, await _scenario.GetBalanceAsync(member));
        Assert.False(await HasAliasesAsync());
    }

    [Fact]
    public async Task AssignAsync_OwnerCardForAnotherMember_KeepsOwnerRule()
    {
        var owner = await _scenario.StartAsync();
        var member = await _scenario.AddMemberAsync("Андрій Тестовий");
        await AssignAsync(await ImportAsync("З Чорної картки"), member);

        await ImportAsync("З Чорної картки");

        Assert.Equal(2000, await _scenario.GetBalanceAsync(member));
        Assert.Equal(2000, await _scenario.GetBalanceAsync(owner));
    }

    [Fact]
    public async Task AssignAsync_WrongRequest_ChangesNothing()
    {
        await _scenario.StartAsync();
        var member = await _scenario.AddMemberAsync("Андрій Тестовий");
        var stranger = Member.Create(Guid.NewGuid(), "Stranger", PaymentScenario.StartedAt);
        var transactionId = await ImportAsync(Nickname);

        await Assert.ThrowsAsync<PaymentException>(() => AssignAsync(transactionId, stranger));
        await Assert.ThrowsAsync<PaymentException>(() => AssignAsync(Guid.NewGuid(), member));
        await Assert.ThrowsAsync<ArgumentException>(() => UseAsync(service => service.AssignAsync(
            transactionId,
            [new RequestedShare(member.Id, 1999)],
            remembersPayer: true)));

        Assert.Equal(0, await _scenario.GetBalanceAsync(member));
        Assert.False(await HasAliasesAsync());
        Assert.Single(await UseAsync(service => service.GetWaitingAsync(_scenario.Group.Id)));
    }

    [Fact]
    public async Task IgnoreAsync_CreditedPayment_ReversesAndForgetsPayer()
    {
        await _scenario.StartAsync();
        var member = await _scenario.AddMemberAsync("Андрій Тестовий");
        var transactionId = await ImportAsync(Nickname);
        await AssignAsync(transactionId, member);

        await UseAsync(service => service.IgnoreAsync(transactionId));

        Assert.Equal(0, await _scenario.GetBalanceAsync(member));
        Assert.False(await HasAliasesAsync());
        Assert.Empty(await UseAsync(service => service.GetWaitingAsync(_scenario.Group.Id)));
    }

    [Fact]
    public async Task AddCashAsync_ThenUndo_RestoresBalanceOnlyOnce()
    {
        var member = await _scenario.StartAsync();
        var entryId = await UseAsync(service => service.AddCashAsync(member.GroupId, member.Id, 2000));
        Assert.Equal(2000, await _scenario.GetBalanceAsync(member));

        await UseAsync(service => service.UndoCashAsync(entryId));

        await Assert.ThrowsAsync<PaymentException>(() => UseAsync(service => service.UndoCashAsync(entryId)));
        Assert.Equal(0, await _scenario.GetBalanceAsync(member));
    }

    [Fact]
    public async Task GetAccountsAsync_Group_ReturnsOnlyItsBalances()
    {
        var member = await _scenario.StartAsync();
        await _scenario.ConfirmAsync(await _scenario.AddGameAsync(), member);
        await new PaymentScenario(postgres).StartAsync();

        var account = Assert.Single(await UseAsync(service => service.GetAccountsAsync(_scenario.Group.Id)));

        Assert.Equal(member.Id, account.Member.Id);
        Assert.Equal(-2000, account.BalanceKopecks);
    }

    private async Task<Guid> ImportAsync(string description, long amountKopecks = 2000, string? comment = null)
    {
        var externalId = _source.Add(description, amountKopecks, comment: comment);

        return await _scenario.QueryAsync(async dbContext =>
        {
            await new StatementImporter(dbContext, _source, _scenario.Time).ImportAsync(_scenario.Group.Id);

            return await dbContext.BankTransactions
                .Where(transaction => transaction.ExternalId == externalId)
                .Select(transaction => transaction.Id)
                .SingleAsync();
        });
    }

    private Task AssignAsync(Guid transactionId, Member member, bool remembersPayer = true) =>
        UseAsync(service => service.AssignAsync(transactionId, [new RequestedShare(member.Id)], remembersPayer));

    private Task<bool> HasAliasesAsync() =>
        _scenario.QueryAsync(
            dbContext => dbContext.PayerAliases.AnyAsync(alias => alias.GroupId == _scenario.Group.Id));

    private Task<T> UseAsync<T>(Func<PaymentService, Task<T>> action) =>
        _scenario.QueryAsync(dbContext => action(new PaymentService(dbContext, _scenario.Time)));

    private Task UseAsync(Func<PaymentService, Task> action) =>
        UseAsync(async service =>
        {
            await action(service);
            return true;
        });
}
