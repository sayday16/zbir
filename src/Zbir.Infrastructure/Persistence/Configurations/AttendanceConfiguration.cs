using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class AttendanceConfiguration : IEntityTypeConfiguration<Attendance>
{
    public void Configure(EntityTypeBuilder<Attendance> builder)
    {
        builder.ToTable("Attendances");
        builder.HasKey(attendance => new { attendance.GameId, attendance.MemberId });

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(attendance => new { attendance.GroupId, attendance.MemberId })
            .HasPrincipalKey(member => new { member.GroupId, member.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
