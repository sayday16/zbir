using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Games;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class MatchConfiguration : IEntityTypeConfiguration<Match>
{
    public void Configure(EntityTypeBuilder<Match> builder)
    {
        builder.ToTable("Matches", table => table.HasCheckConstraint(
            "CK_Matches_DifferentTeams",
            "\"FirstTeamId\" <> \"SecondTeamId\""));
        builder.HasMatchFormat(match => match.Format);
        builder.Property(match => match.Id).ValueGeneratedNever();
        builder.HasIndex(match => new { match.GameId, match.Number }).IsUnique();
        builder.HasIndex(match => match.GameId)
            .IsUnique()
            .HasFilter("NOT \"IsFinished\"")
            .HasDatabaseName("IX_Matches_GameId_InProgress");

        builder.HasOne<Game>()
            .WithMany()
            .HasForeignKey(match => new { match.GroupId, match.GameId })
            .HasPrincipalKey(game => new { game.GroupId, game.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Team>()
            .WithMany()
            .HasForeignKey(match => new { match.GroupId, match.GameId, match.FirstTeamId })
            .HasPrincipalKey(team => new { team.GroupId, team.GameId, team.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Team>()
            .WithMany()
            .HasForeignKey(match => new { match.GroupId, match.GameId, match.SecondTeamId })
            .HasPrincipalKey(team => new { team.GroupId, team.GameId, team.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(match => match.Players)
            .WithOne()
            .HasForeignKey(player => new { player.GroupId, player.MatchId })
            .HasPrincipalKey(match => new { match.GroupId, match.Id })
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(match => match.Substitutions)
            .WithOne()
            .HasForeignKey(substitution => new { substitution.GroupId, substitution.MatchId })
            .HasPrincipalKey(match => new { match.GroupId, match.Id })
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(match => match.Goals)
            .WithOne()
            .HasForeignKey(goal => new { goal.GroupId, goal.MatchId })
            .HasPrincipalKey(match => new { match.GroupId, match.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
