using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Games;
using Zbir.Domain.Polls;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class GamePollConfiguration : IEntityTypeConfiguration<GamePoll>
{
    public void Configure(EntityTypeBuilder<GamePoll> builder)
    {
        builder.ToTable("GamePolls");
        builder.Property(poll => poll.Id).ValueGeneratedNever();
        builder.HasIndex(poll => new { poll.GroupId, poll.GameId }).IsUnique();
        builder.HasIndex(poll => poll.TelegramPollId).IsUnique();

        builder.HasOne<Game>()
            .WithMany()
            .HasForeignKey(poll => new { poll.GroupId, poll.GameId })
            .HasPrincipalKey(game => new { game.GroupId, game.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
