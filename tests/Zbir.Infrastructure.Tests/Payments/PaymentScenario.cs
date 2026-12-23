using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;
using Zbir.Domain.Payments;
using Zbir.Infrastructure.Payments;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Tests.Payments;

internal sealed class PaymentScenario(PostgresFixture postgres)
{
    public static readonly DateTimeOffset StartedAt = new(2026, 1, 15, 18, 0, 0, TimeSpan.Zero);

    public Group Group { get; } = Group.Create("Thursday Futsal", StartedAt);

    public string JarId { get; } = $"test-jar-{Guid.NewGuid()}";

    public FakeTimeProvider Time { get; } = new(StartedAt.AddDays(1));

    public async Task<Member> AddMemberAsync(string name)
    {
        var member = Member.Create(Group.Id, name, StartedAt);
        await SaveAsync(member);

        return member;
    }

    public async Task<Member> StartAsync(string ownerName = "Власник Банки")
    {
        var owner = Member.Create(Group.Id, ownerName, StartedAt);
        await SaveAsync(Group, owner, JarConnection.Create(JarId, owner, StartedAt));

        return owner;
    }

    public async Task<Game> AddGameAsync()
    {
        var game = Game.Create(Group.Id, StartedAt, StartedAt);
        await SaveAsync(game);

        return game;
    }

    public async Task<int> ConfirmAsync(Game game, params Member[] members)
    {
        await using var dbContext = postgres.CreateContext();

        return await new AttendanceService(dbContext, Time)
            .ConfirmAsync(game.Id, [.. members.Select(member => member.Id)]);
    }

    public async Task<bool> RevokeAsync(Game game, Member member)
    {
        await using var dbContext = postgres.CreateContext();

        return await new AttendanceService(dbContext, Time).RevokeAsync(game.Id, member.Id);
    }

    public Task<long> GetBalanceAsync(Member member) =>
        QueryAsync(dbContext => dbContext.LedgerEntries
            .Where(entry => entry.MemberId == member.Id)
            .SumAsync(entry => entry.AmountKopecks));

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
}
