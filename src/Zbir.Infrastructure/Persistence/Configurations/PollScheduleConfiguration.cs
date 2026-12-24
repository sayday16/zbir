using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Groups;
using Zbir.Domain.Polls;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class PollScheduleConfiguration : IEntityTypeConfiguration<PollSchedule>
{
    public void Configure(EntityTypeBuilder<PollSchedule> builder)
    {
        builder.ToTable("PollSchedules");
        builder.HasKey(schedule => schedule.GroupId);

        builder.HasOne<Group>()
            .WithOne()
            .HasForeignKey<PollSchedule>(schedule => schedule.GroupId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
