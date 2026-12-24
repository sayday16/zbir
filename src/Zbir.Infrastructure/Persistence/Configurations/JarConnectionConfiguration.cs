using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Groups;
using Zbir.Domain.Payments;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class JarConnectionConfiguration : IEntityTypeConfiguration<JarConnection>
{
    public void Configure(EntityTypeBuilder<JarConnection> builder)
    {
        builder.ToTable("JarConnections");
        builder.HasKey(connection => connection.GroupId);
        builder.HasIndex(connection => connection.JarId).IsUnique();
        builder.Property(connection => connection.PaymentUrl).HasMaxLength(JarConnection.PaymentUrlMaxLength);

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(connection => new { connection.GroupId, connection.OwnerId })
            .HasPrincipalKey(member => new { member.GroupId, member.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
