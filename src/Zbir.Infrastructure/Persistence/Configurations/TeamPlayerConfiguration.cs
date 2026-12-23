using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class TeamPlayerConfiguration : IEntityTypeConfiguration<TeamPlayer>
{
    public void Configure(EntityTypeBuilder<TeamPlayer> builder)
    {
        builder.ToTable("TeamPlayers");
        builder.HasKey(player => new { player.GameId, player.MemberId });

        builder.HasOne<Team>()
            .WithMany()
            .HasForeignKey(player => new { player.GroupId, player.GameId, player.TeamId })
            .HasPrincipalKey(team => new { team.GroupId, team.GameId, team.Id })
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(player => new { player.GroupId, player.MemberId })
            .HasPrincipalKey(member => new { member.GroupId, member.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
