using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Groups;
using Zbir.Domain.Payments;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class BankTransactionConfiguration : IEntityTypeConfiguration<BankTransaction>
{
    public void Configure(EntityTypeBuilder<BankTransaction> builder)
    {
        builder.ToTable("BankTransactions", table => table.HasCheckConstraint(
            "CK_BankTransactions_Status",
            "\"Status\" IN (1, 2, 3)"));
        builder.Property(transaction => transaction.Id).ValueGeneratedNever();
        builder.HasIndex(transaction => transaction.ExternalId).IsUnique();
        builder.HasIndex(transaction => new { transaction.GroupId, transaction.Status });

        builder.HasOne<Group>()
            .WithMany()
            .HasForeignKey(transaction => transaction.GroupId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
