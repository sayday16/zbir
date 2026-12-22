using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Groups;

namespace Zbir.Infrastructure.Persistence;

public sealed class ZbirDbContext(DbContextOptions<ZbirDbContext> options) : DbContext(options)
{
    public DbSet<Group> Groups => Set<Group>();

    public DbSet<Member> Members => Set<Member>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ZbirDbContext).Assembly);
}
