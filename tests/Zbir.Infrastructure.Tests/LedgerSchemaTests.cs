using Microsoft.EntityFrameworkCore;
using Npgsql;
using Zbir.Domain.Groups;
using Zbir.Domain.Ledger;

namespace Zbir.Infrastructure.Tests;

public class LedgerSchemaTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 1, 15, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Balance_StoredHistoryWithReversal_IsDerivedFromEntries()
    {
        var member = await SaveMemberAsync();
        var payment = LedgerEntry.Payment(member, 5000, CreatedAt);
        await SaveAsync(LedgerEntry.Charge(member, 2000, CreatedAt), payment);
        await SaveAsync(payment.Reverse(CreatedAt));

        await using var dbContext = postgres.CreateContext();
        var entries = await dbContext.LedgerEntries.Where(entry => entry.MemberId == member.Id).ToListAsync();

        Assert.Equal(3, entries.Count);
        Assert.Equal(-2000, MemberBalance.CalculateKopecks(member.Id, entries));
    }

    [Fact]
    public async Task Database_AmountColumn_IsWholeNumber()
    {
        await using var dbContext = postgres.CreateContext();

        var columnType = await dbContext.Database
            .SqlQuery<string>(
                $"""
                SELECT data_type AS "Value" FROM information_schema.columns
                WHERE table_name = 'LedgerEntries' AND column_name = 'AmountKopecks'
                """)
            .SingleAsync();

        Assert.Equal("bigint", columnType);
    }

    [Theory]
    [InlineData("""UPDATE "LedgerEntries" SET "AmountKopecks" = 1""")]
    [InlineData("""DELETE FROM "LedgerEntries" """)]
    [InlineData("""TRUNCATE "LedgerEntries" """)]
    public async Task Database_ChangingHistory_IsRejected(string sql)
    {
        var member = await SaveMemberAsync();
        await SaveAsync(LedgerEntry.Payment(member, 2000, CreatedAt));

        await using var dbContext = postgres.CreateContext();
        var exception = await Assert.ThrowsAsync<PostgresException>(
            () => dbContext.Database.ExecuteSqlRawAsync(sql));

        Assert.Equal(PostgresErrorCodes.RestrictViolation, exception.SqlState);
        Assert.Equal(2000, await dbContext.LedgerEntries
            .Where(entry => entry.MemberId == member.Id)
            .SumAsync(entry => entry.AmountKopecks));
    }

    [Fact]
    public async Task SaveChanges_SameEntryReversedTwice_IsRejected()
    {
        var member = await SaveMemberAsync();
        var payment = LedgerEntry.Payment(member, 2000, CreatedAt);
        await SaveAsync(payment);
        await SaveAsync(payment.Reverse(CreatedAt));

        await AssertRejectedAsync(PostgresErrorCodes.UniqueViolation, payment.Reverse(CreatedAt));
    }

    [Fact]
    public async Task SaveChanges_ReversalOfUnknownEntry_IsRejected()
    {
        var member = await SaveMemberAsync();

        await AssertRejectedAsync(
            PostgresErrorCodes.ForeignKeyViolation,
            LedgerEntry.Payment(member, 2000, CreatedAt).Reverse(CreatedAt));
    }

    private async Task<Member> SaveMemberAsync()
    {
        var group = Group.Create("Thursday Futsal", CreatedAt);
        var member = Member.Create(group.Id, "Test Player", CreatedAt);
        await SaveAsync(group, member);

        return member;
    }

    private async Task AssertRejectedAsync(string sqlState, LedgerEntry entry)
    {
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(entry));

        Assert.Equal(sqlState, (exception.InnerException as PostgresException)?.SqlState);
    }

    private async Task SaveAsync(params object[] entities)
    {
        await using var dbContext = postgres.CreateContext();
        dbContext.AddRange(entities);
        await dbContext.SaveChangesAsync();
    }
}
