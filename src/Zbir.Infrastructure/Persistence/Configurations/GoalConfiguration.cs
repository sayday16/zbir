using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Games;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class GoalConfiguration : IEntityTypeConfiguration<Goal>
{
    public void Configure(EntityTypeBuilder<Goal> builder)
    {
        builder.ToTable("Goals");
        builder.Property(goal => goal.Id).ValueGeneratedNever();

        builder.HasOne<MatchPlayer>()
            .WithMany()
            .HasForeignKey(goal => new { goal.MatchId, goal.MemberId })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
