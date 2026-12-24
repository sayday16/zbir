using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Polls;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class PollVoteConfiguration : IEntityTypeConfiguration<PollVote>
{
    public void Configure(EntityTypeBuilder<PollVote> builder)
    {
        builder.ToTable("PollVotes");
        builder.HasKey(vote => new { vote.GamePollId, vote.TelegramUserId });

        builder.HasOne<GamePoll>()
            .WithMany()
            .HasForeignKey(vote => new { vote.GroupId, vote.GamePollId })
            .HasPrincipalKey(poll => new { poll.GroupId, poll.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
