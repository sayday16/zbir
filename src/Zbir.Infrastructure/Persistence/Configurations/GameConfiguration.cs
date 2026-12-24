using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class GameConfiguration : IEntityTypeConfiguration<Game>
{
    public void Configure(EntityTypeBuilder<Game> builder)
    {
        builder.Property(game => game.Id).ValueGeneratedNever();
        builder.HasMatchFormat(game => game.Format);

        builder.HasOne<Group>()
            .WithMany()
            .HasForeignKey(game => game.GroupId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(game => game.Attendances)
            .WithOne()
            .HasForeignKey(attendance => new { attendance.GroupId, attendance.GameId })
            .HasPrincipalKey(game => new { game.GroupId, game.Id })
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(game => game.Teams)
            .WithOne()
            .HasForeignKey(team => new { team.GroupId, team.GameId })
            .HasPrincipalKey(game => new { game.GroupId, game.Id })
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(game => game.Players)
            .WithOne()
            .HasForeignKey(player => new { player.GroupId, player.GameId })
            .HasPrincipalKey(game => new { game.GroupId, game.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
