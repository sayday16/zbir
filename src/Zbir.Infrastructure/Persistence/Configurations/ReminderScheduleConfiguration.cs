using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Groups;
using Zbir.Domain.Reminders;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class ReminderScheduleConfiguration : IEntityTypeConfiguration<ReminderSchedule>
{
    public void Configure(EntityTypeBuilder<ReminderSchedule> builder)
    {
        builder.ToTable("ReminderSchedules");
        builder.HasKey(schedule => schedule.GroupId);

        builder.HasOne<Group>()
            .WithOne()
            .HasForeignKey<ReminderSchedule>(schedule => schedule.GroupId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
