using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Zbir.Infrastructure.Persistence;

public sealed class ZbirDbContextFactory : IDesignTimeDbContextFactory<ZbirDbContext>
{
    public ZbirDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Zbir");
        var options = new DbContextOptionsBuilder<ZbirDbContext>().UseNpgsql(connectionString).Options;

        return new ZbirDbContext(options);
    }
}
