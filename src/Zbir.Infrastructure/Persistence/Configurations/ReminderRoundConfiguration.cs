using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Groups;
using Zbir.Domain.Reminders;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class ReminderRoundConfiguration : IEntityTypeConfiguration<ReminderRound>
{
    public void Configure(EntityTypeBuilder<ReminderRound> builder)
    {
        builder.ToTable("ReminderRounds");
        builder.HasKey(round => new { round.GroupId, round.Date });

        builder.HasOne<Group>()
            .WithMany()
            .HasForeignKey(round => round.GroupId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
