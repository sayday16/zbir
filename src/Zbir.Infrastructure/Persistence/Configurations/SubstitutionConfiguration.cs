using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Games;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class SubstitutionConfiguration : IEntityTypeConfiguration<Substitution>
{
    public void Configure(EntityTypeBuilder<Substitution> builder)
    {
        builder.ToTable("Substitutions", table => table.HasCheckConstraint(
            "CK_Substitutions_DifferentPlayers",
            "\"OutMemberId\" <> \"InMemberId\""));
        builder.Property(substitution => substitution.Id).ValueGeneratedNever();
        builder.HasIndex(substitution => new { substitution.MatchId, substitution.Elapsed }).IsUnique();

        builder.HasOne<MatchPlayer>()
            .WithMany()
            .HasForeignKey(substitution => new { substitution.MatchId, substitution.OutMemberId })
            .OnDelete(DeleteBehavior.ClientCascade);

        builder.HasOne<MatchPlayer>()
            .WithMany()
            .HasForeignKey(substitution => new { substitution.MatchId, substitution.InMemberId })
            .OnDelete(DeleteBehavior.ClientCascade);
    }
}
