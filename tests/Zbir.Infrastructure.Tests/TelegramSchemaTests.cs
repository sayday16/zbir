using Microsoft.EntityFrameworkCore;
using Npgsql;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;
using Zbir.Domain.Joining;
using Zbir.Domain.Polls;

namespace Zbir.Infrastructure.Tests;

public class TelegramSchemaTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 1, 18, 13, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Database_SecondPollForGame_IsRejected()
    {
        var group = await SaveGroupAsync();
        var game = Game.Create(group.Id, CreatedAt, CreatedAt);
        await SaveAsync(game, GamePoll.Start(game, CreatedAt));

        await AssertRejectedAsync(PostgresErrorCodes.UniqueViolation, GamePoll.Start(game, CreatedAt));
    }

    [Fact]
    public async Task Database_PollForGameOfAnotherGroup_IsRejected()
    {
        var group = await SaveGroupAsync();
        var foreignGame = Game.Create(group.Id, CreatedAt, CreatedAt);

        await AssertRejectedAsync(PostgresErrorCodes.ForeignKeyViolation, GamePoll.Start(foreignGame, CreatedAt));
    }

    [Fact]
    public async Task Database_TelegramAccountLinkedTwiceInGroup_IsRejected()
    {
        var group = await SaveGroupAsync();
        await SaveAsync(CreateLinkedMember(group, 1001));

        await AssertRejectedAsync(PostgresErrorCodes.UniqueViolation, CreateLinkedMember(group, 1001));
    }

    [Fact]
    public async Task Database_SameTelegramAccountInTwoGroups_IsAccepted()
    {
        await SaveAsync(CreateLinkedMember(await SaveGroupAsync(), 1002));
        await SaveAsync(CreateLinkedMember(await SaveGroupAsync(), 1002));
    }

    [Fact]
    public async Task Database_SecondJoinRequestOfUser_IsRejected()
    {
        var group = await SaveGroupAsync();
        await SaveAsync(JoinRequest.Create(group.Id, 1003, CreatedAt));

        await AssertRejectedAsync(
            PostgresErrorCodes.UniqueViolation,
            JoinRequest.Create(group.Id, 1003, CreatedAt));
    }

    private static Member CreateLinkedMember(Group group, long telegramUserId)
    {
        var member = Member.Create(group.Id, "Test Player", CreatedAt);
        member.LinkTelegram(telegramUserId);

        return member;
    }

    private async Task<Group> SaveGroupAsync()
    {
        var group = Group.Create("Thursday Futsal", CreatedAt);
        await SaveAsync(group);

        return group;
    }

    private async Task AssertRejectedAsync(string sqlState, object entity)
    {
        var exception = await Record.ExceptionAsync(() => SaveAsync(entity));

        Assert.Equal(sqlState, (exception?.InnerException as PostgresException)?.SqlState);
    }

    private async Task SaveAsync(params object[] entities)
    {
        await using var dbContext = postgres.CreateContext();
        dbContext.AddRange(entities);
        await dbContext.SaveChangesAsync();
    }
}
