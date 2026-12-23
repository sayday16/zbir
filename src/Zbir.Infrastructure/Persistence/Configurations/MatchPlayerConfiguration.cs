using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class MatchPlayerConfiguration : IEntityTypeConfiguration<MatchPlayer>
{
    public void Configure(EntityTypeBuilder<MatchPlayer> builder)
    {
        builder.ToTable("MatchPlayers", table => table.HasCheckConstraint(
            "CK_MatchPlayers_Side",
            "\"Side\" IN (1, 2)"));
        builder.HasKey(player => new { player.MatchId, player.MemberId });

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(player => new { player.GroupId, player.MemberId })
            .HasPrincipalKey(member => new { member.GroupId, member.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
