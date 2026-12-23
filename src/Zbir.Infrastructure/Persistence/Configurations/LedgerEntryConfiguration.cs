using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Groups;
using Zbir.Domain.Ledger;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class LedgerEntryConfiguration : IEntityTypeConfiguration<LedgerEntry>
{
    public void Configure(EntityTypeBuilder<LedgerEntry> builder)
    {
        builder.ToTable("LedgerEntries", table => table.HasCheckConstraint(
            "CK_LedgerEntries_Amount",
            "(\"Kind\" = 1 AND \"AmountKopecks\" < 0 AND \"ReversedEntryId\" IS NULL)"
            + " OR (\"Kind\" = 2 AND \"AmountKopecks\" > 0 AND \"ReversedEntryId\" IS NULL)"
            + " OR (\"Kind\" = 3 AND \"AmountKopecks\" <> 0 AND \"ReversedEntryId\" IS NOT NULL)"));
        builder.Property(entry => entry.Id).ValueGeneratedNever();
        builder.HasIndex(entry => entry.ReversedEntryId).IsUnique();

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(entry => new { entry.GroupId, entry.MemberId })
            .HasPrincipalKey(member => new { member.GroupId, member.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<LedgerEntry>()
            .WithMany()
            .HasForeignKey(entry => new { entry.GroupId, entry.MemberId, entry.ReversedEntryId })
            .HasPrincipalKey(entry => new { entry.GroupId, entry.MemberId, entry.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
