using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Groups;
using Zbir.Domain.Joining;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class JoinRequestConfiguration : IEntityTypeConfiguration<JoinRequest>
{
    public void Configure(EntityTypeBuilder<JoinRequest> builder)
    {
        builder.ToTable("JoinRequests");
        builder.Property(request => request.Id).ValueGeneratedNever();
        builder.Property(request => request.FullName).HasMaxLength(Member.DisplayNameMaxLength);
        builder.HasIndex(request => new { request.GroupId, request.TelegramUserId }).IsUnique();

        builder.HasOne<Group>()
            .WithMany()
            .HasForeignKey(request => request.GroupId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
