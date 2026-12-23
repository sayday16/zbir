using Zbir.Domain.Groups;
using Zbir.Domain.Payments;

namespace Zbir.Domain.Tests.Payments;

public class JarConnectionTests
{
    private static readonly DateTimeOffset CountsFrom = new(2026, 1, 15, 0, 0, 0, TimeSpan.Zero);

    private readonly JarConnection _connection =
        JarConnection.Create("test-jar", Member.Create(Guid.NewGuid(), "Jar Owner", CountsFrom), CountsFrom);

    [Fact]
    public void GetImportStart_FirstImport_IsStartDate()
    {
        Assert.Equal(CountsFrom, _connection.GetImportStart());
    }

    [Fact]
    public void GetImportStart_RecentImport_IsNotEarlierThanStartDate()
    {
        CompleteImport(CountsFrom.AddDays(1));

        Assert.Equal(CountsFrom, _connection.GetImportStart());
    }

    [Fact]
    public void GetImportStart_LaterImport_OverlapsPreviousOne()
    {
        CompleteImport(CountsFrom.AddDays(10));

        Assert.Equal(CountsFrom.AddDays(7), _connection.GetImportStart());
    }

    [Fact]
    public void CompleteImport_OlderImportFinishedLater_KeepsNewestTime()
    {
        CompleteImport(CountsFrom.AddDays(10));
        CompleteImport(CountsFrom.AddDays(5));

        Assert.Equal(CountsFrom.AddDays(10), _connection.ImportedThrough);
        Assert.Equal(CountsFrom.AddDays(10), _connection.LastImportedAt);
    }

    private void CompleteImport(DateTimeOffset time) => _connection.CompleteImport(time, time);
}
