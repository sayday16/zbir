using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Infrastructure.Telegram;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class HandledUpdateConfiguration : IEntityTypeConfiguration<HandledUpdate>
{
    public void Configure(EntityTypeBuilder<HandledUpdate> builder)
    {
        builder.ToTable("HandledUpdates");
        builder.HasKey(update => update.Id);
        builder.Property(update => update.Id).ValueGeneratedNever();
        builder.HasIndex(update => update.HandledAt);
    }
}
