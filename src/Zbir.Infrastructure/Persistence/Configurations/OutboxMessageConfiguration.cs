using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;
using Zbir.Domain.Outbox;
using Zbir.Domain.Reminders;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("OutboxMessages", table =>
        {
            table.HasCheckConstraint("CK_OutboxMessages_Status", "\"Status\" BETWEEN 1 AND 7");
            table.HasCheckConstraint(
                "CK_OutboxMessages_Reminder",
                "(\"Kind\" = 1) = (\"ReminderMemberId\" IS NOT NULL)"
                + " AND (\"ReminderMemberId\" IS NULL) = (\"ReminderDate\" IS NULL)");
            table.HasCheckConstraint(
                "CK_OutboxMessages_MonthlyTop",
                "(\"Kind\" = 8) = (\"StatisticsMonth\" IS NOT NULL)");
            table.HasCheckConstraint(
                "CK_OutboxMessages_Voting",
                "(\"Kind\" IN (9, 10)) = (\"GameId\" IS NOT NULL)");
        });
        builder.Property(message => message.Id).ValueGeneratedNever();
        builder.Property(message => message.Reason).HasMaxLength(OutboxMessage.ReasonMaxLength);
        builder.HasIndex(message => new { message.Status, message.NextAttemptAt });
        builder.HasIndex(message => new { message.GroupId, message.StatisticsMonth }).IsUnique();
        builder.HasIndex(message => new { message.GroupId, message.GameId, message.Kind }).IsUnique();
        builder.OwnsMany(message => message.Buttons, buttons => buttons.ToJson());

        builder.HasOne<Group>()
            .WithMany()
            .HasForeignKey(message => message.GroupId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Game>()
            .WithMany()
            .HasForeignKey(message => new { message.GroupId, message.GameId })
            .HasPrincipalKey(game => new { game.GroupId, game.Id })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Reminder>()
            .WithOne()
            .HasForeignKey<OutboxMessage>(message => new
            {
                message.GroupId,
                message.ReminderMemberId,
                message.ReminderDate
            })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
