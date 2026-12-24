using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class GroupConfiguration : IEntityTypeConfiguration<Group>
{
    public void Configure(EntityTypeBuilder<Group> builder)
    {
        builder.ToTable("Groups", table =>
        {
            table.HasCheckConstraint("CK_Groups_GamePrice", "\"GamePriceKopecks\" > 0");
            table.HasCheckConstraint(
                "CK_Groups_TeamCount",
                $"\"TeamCount\" BETWEEN {Game.MinTeams} AND {Game.MaxTeams}");
        });
        builder.HasMatchFormat(group => group.Format);
        builder.Property(group => group.Id).ValueGeneratedNever();
        builder.Property(group => group.Name).HasMaxLength(Group.NameMaxLength);
        builder.Property(group => group.ConnectionCode).HasMaxLength(Group.ConnectionCodeMaxLength);
        builder.HasIndex(group => group.TelegramChatId).IsUnique();
        builder.HasIndex(group => group.ConnectionCode).IsUnique();
    }
}
