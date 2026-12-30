using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;
using Zbir.Domain.Joining;
using Zbir.Domain.Ledger;
using Zbir.Domain.Outbox;
using Zbir.Domain.Payments;
using Zbir.Domain.Polls;
using Zbir.Domain.Recording;
using Zbir.Domain.Reminders;
using Zbir.Domain.Voting;
using Zbir.Infrastructure.Telegram;

namespace Zbir.Infrastructure.Persistence;

public sealed class ZbirDbContext(DbContextOptions<ZbirDbContext> options) : DbContext(options)
{
    public DbSet<Group> Groups => Set<Group>();

    public DbSet<Member> Members => Set<Member>();

    public DbSet<Game> Games => Set<Game>();

    public DbSet<Match> Matches => Set<Match>();

    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();

    public DbSet<BankTransaction> BankTransactions => Set<BankTransaction>();

    public DbSet<PayerAlias> PayerAliases => Set<PayerAlias>();

    public DbSet<JarConnection> JarConnections => Set<JarConnection>();

    public DbSet<PollSchedule> PollSchedules => Set<PollSchedule>();

    public DbSet<JoinRequest> JoinRequests => Set<JoinRequest>();

    public DbSet<GamePoll> GamePolls => Set<GamePoll>();

    public DbSet<PollVote> PollVotes => Set<PollVote>();

    public DbSet<PlayerVote> PlayerVotes => Set<PlayerVote>();

    public DbSet<RecordingSession> RecordingSessions => Set<RecordingSession>();

    public DbSet<RecordedAction> RecordedActions => Set<RecordedAction>();

    public DbSet<ReminderSchedule> ReminderSchedules => Set<ReminderSchedule>();

    public DbSet<ReminderRound> ReminderRounds => Set<ReminderRound>();

    public DbSet<Reminder> Reminders => Set<Reminder>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<HandledUpdate> HandledUpdates => Set<HandledUpdate>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ZbirDbContext).Assembly);
}
