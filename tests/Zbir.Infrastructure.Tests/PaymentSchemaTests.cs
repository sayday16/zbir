using Microsoft.EntityFrameworkCore;
using Npgsql;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;
using Zbir.Domain.Ledger;
using Zbir.Domain.Payments;

namespace Zbir.Infrastructure.Tests;

public class PaymentSchemaTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 1, 15, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Database_SameBankOperationTwice_IsRejected()
    {
        var member = await SaveMemberAsync();
        var operation = CreateTransaction(member);
        await SaveAsync(operation);

        await AssertRejectedAsync(
            PostgresErrorCodes.UniqueViolation,
            CreateTransaction(member, operation.ExternalId));
    }

    [Fact]
    public async Task Database_OperationCreditedTwice_IsRejected()
    {
        var member = await SaveMemberAsync();
        var transaction = CreateTransaction(member);
        await SaveAsync(transaction, CreatePayment(member, transaction));

        await AssertRejectedAsync(PostgresErrorCodes.CheckViolation, CreatePayment(member, transaction));
    }

    [Fact]
    public async Task Database_OperationCreditedConcurrently_AcceptsOnlyOne()
    {
        var member = await SaveMemberAsync();
        var transaction = CreateTransaction(member);
        await SaveAsync(transaction);

        var results = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => Record.ExceptionAsync(() => SaveAsync(CreatePayment(member, transaction)))));

        Assert.Single(results, exception => exception is null);
    }

    [Fact]
    public async Task Database_ReversedOperation_CanBeCreditedAgain()
    {
        var member = await SaveMemberAsync();
        var transaction = CreateTransaction(member);
        var payment = CreatePayment(member, transaction);
        await SaveAsync(transaction, payment);

        await SaveAsync(payment.Reverse(CreatedAt), CreatePayment(member, transaction));
    }

    [Fact]
    public async Task Database_GameChargedTwice_IsRejected()
    {
        var member = await SaveMemberAsync();
        var game = Game.Create(member.GroupId, CreatedAt, CreatedAt);
        var charge = LedgerEntry.Charge(member, 2000, CreatedAt, game.Id);
        await SaveAsync(game, charge);

        await AssertRejectedAsync(
            PostgresErrorCodes.CheckViolation,
            LedgerEntry.Charge(member, 2000, CreatedAt, game.Id));
        await SaveAsync(charge.Reverse(CreatedAt), LedgerEntry.Charge(member, 2000, CreatedAt, game.Id));
    }

    [Fact]
    public async Task Database_OperationOfAnotherGroup_IsRejected()
    {
        var member = await SaveMemberAsync();
        var stranger = await SaveMemberAsync();
        var transaction = CreateTransaction(member);
        await SaveAsync(transaction);

        await AssertRejectedAsync(PostgresErrorCodes.ForeignKeyViolation, CreatePayment(stranger, transaction));
    }

    private static BankTransaction CreateTransaction(Member member, string? externalId = null) =>
        BankTransaction.Import(
            member.GroupId,
            externalId ?? Guid.NewGuid().ToString(),
            CreatedAt,
            2000,
            BankTransaction.HryvniaCode,
            "Від: Test Player",
            comment: null,
            CreatedAt);

    private static LedgerEntry CreatePayment(Member member, BankTransaction transaction) =>
        LedgerEntry.Payment(member, 2000, CreatedAt, transaction.Id);

    private async Task<Member> SaveMemberAsync()
    {
        var group = Group.Create("Thursday Futsal", CreatedAt);
        var member = Member.Create(group.Id, "Test Player", CreatedAt);
        await SaveAsync(group, member);

        return member;
    }

    private async Task AssertRejectedAsync(string sqlState, object entity)
    {
        var exception = await Record.ExceptionAsync(() => SaveAsync(entity));

        Assert.Equal(sqlState, (exception as PostgresException ?? exception?.InnerException as PostgresException)?.SqlState);
    }

    private async Task SaveAsync(params object[] entities)
    {
        await using var dbContext = postgres.CreateContext();
        dbContext.AddRange(entities);
        await dbContext.SaveChangesAsync();
    }
}
