using Npgsql;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Tests;

public sealed class DatabaseAddressTests
{
    [Fact]
    public void Parse_AddressFromHosting_IsConvertedWithVerifiedEncryption()
    {
        var result = new NpgsqlConnectionStringBuilder(DatabaseAddress.Parse(
            "postgresql://owner:p%40ss%3Aword@db.example.com/zbir?sslmode=require&channel_binding=require"));

        Assert.Equal(
            ("db.example.com", 5432, "owner", "p@ss:word", "zbir", SslMode.VerifyFull),
            (result.Host, result.Port, result.Username, result.Password, result.Database, result.SslMode));
    }

    [Fact]
    public void Parse_LocalAddress_KeepsPortAndDisabledEncryption()
    {
        var result = new NpgsqlConnectionStringBuilder(DatabaseAddress.Parse(
            "postgres://zbir:test@localhost:5433/zbir?sslmode=disable"));

        Assert.Equal((5433, SslMode.Disable), (result.Port, result.SslMode));
    }

    [Fact]
    public void Parse_UsualConnectionString_IsNotChanged()
    {
        const string ConnectionString = "Host=localhost;Port=5434;Database=zbir;Username=zbir;Password=test";

        Assert.Equal(ConnectionString, DatabaseAddress.Parse(ConnectionString));
    }

    [Theory]
    [InlineData("postgresql://db.example.com/zbir")]
    [InlineData("postgresql://owner:secret-value@")]
    public void Parse_IncompleteAddress_IsRefusedWithoutShowingIt(string address)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => DatabaseAddress.Parse(address));

        Assert.DoesNotContain("secret-value", exception.ToString());
    }

    [Fact]
    public void ForSleepingDatabase_ClosesIdleConnectionsBeforeDatabaseSleeps()
    {
        var result = new NpgsqlConnectionStringBuilder(
            DatabaseAddress.ForSleepingDatabase("Host=localhost;Database=zbir"));

        Assert.True(result.ConnectionIdleLifetime < TimeSpan.FromMinutes(5).TotalSeconds);
    }
}
