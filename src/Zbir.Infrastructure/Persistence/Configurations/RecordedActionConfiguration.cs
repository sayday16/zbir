using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Recording;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class RecordedActionConfiguration : IEntityTypeConfiguration<RecordedAction>
{
    public void Configure(EntityTypeBuilder<RecordedAction> builder)
    {
        builder.ToTable("RecordedActions");
        builder.HasKey(action => new { action.GameId, action.Id });
        builder.Property(action => action.Reason).HasMaxLength(RecordedAction.ReasonMaxLength);

        builder.HasOne<RecordingSession>()
            .WithMany()
            .HasForeignKey(action => new { action.GroupId, action.GameId, action.SessionId })
            .HasPrincipalKey(session => new { session.GroupId, session.GameId, session.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
