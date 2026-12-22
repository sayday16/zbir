using Microsoft.EntityFrameworkCore;
using Npgsql;
using Zbir.Domain.Groups;

namespace Zbir.Infrastructure.Tests;

public class InitialSchemaTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 1, 15, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Model_AfterMigrations_HasNoPendingChanges()
    {
        using var dbContext = postgres.CreateContext();

        Assert.False(dbContext.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task SaveChanges_TwoMembersWithSameName_StoresBoth()
    {
        var group = Group.Create("Thursday Futsal", CreatedAt);
        await SaveAsync(
            group,
            Member.Create(group.Id, "Test Player", CreatedAt),
            Member.Create(group.Id, "Test Player", CreatedAt));

        await using var dbContext = postgres.CreateContext();
        var storedMembers = await dbContext.Members.CountAsync(member => member.GroupId == group.Id);

        Assert.Equal(2, storedMembers);
    }

    [Fact]
    public async Task SaveChanges_MemberOfUnknownGroup_IsRejected()
    {
        var member = Member.Create(Guid.NewGuid(), "Test Player", CreatedAt);

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(member));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, (exception.InnerException as PostgresException)?.SqlState);
    }

    private async Task SaveAsync(params object[] entities)
    {
        await using var dbContext = postgres.CreateContext();
        dbContext.AddRange(entities);
        await dbContext.SaveChangesAsync();
    }
}
