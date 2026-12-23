using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Groups;
using Zbir.Domain.Payments;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal sealed class PayerAliasConfiguration : IEntityTypeConfiguration<PayerAlias>
{
    public void Configure(EntityTypeBuilder<PayerAlias> builder)
    {
        builder.ToTable("PayerAliases");
        builder.Property(alias => alias.Id).ValueGeneratedNever();
        builder.HasIndex(alias => new { alias.GroupId, alias.Signature, alias.MemberId }).IsUnique();

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(alias => new { alias.GroupId, alias.MemberId })
            .HasPrincipalKey(member => new { member.GroupId, member.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<BankTransaction>()
            .WithMany()
            .HasForeignKey(alias => new { alias.GroupId, alias.BankTransactionId })
            .HasPrincipalKey(transaction => new { transaction.GroupId, transaction.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
