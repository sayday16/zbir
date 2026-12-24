using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;
using Zbir.Domain.Recording;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class RecordingSessionConfiguration : IEntityTypeConfiguration<RecordingSession>
{
    public void Configure(EntityTypeBuilder<RecordingSession> builder)
    {
        builder.ToTable("RecordingSessions");
        builder.Property(session => session.Id).ValueGeneratedNever();
        builder.Ignore(session => session.IsActive);
        builder.HasIndex(session => session.GameId)
            .IsUnique()
            .HasFilter("\"EndedAt\" IS NULL")
            .HasDatabaseName("IX_RecordingSessions_GameId_Active");

        builder.HasOne<Game>()
            .WithMany()
            .HasForeignKey(session => new { session.GroupId, session.GameId })
            .HasPrincipalKey(game => new { game.GroupId, game.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(session => new { session.GroupId, session.MemberId })
            .HasPrincipalKey(member => new { member.GroupId, member.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
