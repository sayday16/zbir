using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Groups;
using Zbir.Domain.Reminders;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class ReminderConfiguration : IEntityTypeConfiguration<Reminder>
{
    public void Configure(EntityTypeBuilder<Reminder> builder)
    {
        builder.ToTable("Reminders", table => table.HasCheckConstraint("CK_Reminders_Debt", "\"DebtKopecks\" > 0"));
        builder.HasKey(reminder => new { reminder.GroupId, reminder.MemberId, reminder.Date });

        builder.HasOne<ReminderRound>()
            .WithMany()
            .HasForeignKey(reminder => new { reminder.GroupId, reminder.Date })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(reminder => new { reminder.GroupId, reminder.MemberId })
            .HasPrincipalKey(member => new { member.GroupId, member.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
