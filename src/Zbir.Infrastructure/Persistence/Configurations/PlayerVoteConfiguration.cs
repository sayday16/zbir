using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;
using Zbir.Domain.Voting;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class PlayerVoteConfiguration : IEntityTypeConfiguration<PlayerVote>
{
    public void Configure(EntityTypeBuilder<PlayerVote> builder)
    {
        builder.ToTable("PlayerVotes", table => table.HasCheckConstraint(
            "CK_PlayerVotes_NotSelf",
            "\"VoterId\" <> \"CandidateId\""));
        builder.HasKey(vote => new { vote.GameId, vote.VoterId });

        builder.HasOne<Game>()
            .WithMany()
            .HasForeignKey(vote => new { vote.GroupId, vote.GameId })
            .HasPrincipalKey(game => new { game.GroupId, game.Id })
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(vote => new { vote.GroupId, vote.VoterId })
            .HasPrincipalKey(member => new { member.GroupId, member.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(vote => new { vote.GroupId, vote.CandidateId })
            .HasPrincipalKey(member => new { member.GroupId, member.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
