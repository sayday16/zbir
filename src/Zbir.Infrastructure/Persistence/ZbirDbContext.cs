using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;

namespace Zbir.Infrastructure.Persistence;

public sealed class ZbirDbContext(DbContextOptions<ZbirDbContext> options) : DbContext(options)
{
    public DbSet<Group> Groups => Set<Group>();

    public DbSet<Member> Members => Set<Member>();

    public DbSet<Game> Games => Set<Game>();

    public DbSet<Match> Matches => Set<Match>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ZbirDbContext).Assembly);
}
