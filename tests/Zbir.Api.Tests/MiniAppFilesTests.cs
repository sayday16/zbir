using System.Net;
using Microsoft.AspNetCore.Hosting;

namespace Zbir.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class MiniAppFilesTests(ApiFixture api) : IDisposable
{
    private readonly DirectoryInfo _webRoot = Directory.CreateTempSubdirectory("zbir-web-");

    [Fact]
    public async Task Root_WithoutSignature_ReturnsFreshPage()
    {
        await File.WriteAllTextAsync(Path.Combine(_webRoot.FullName, "index.html"), "mini app");
        await using var site = api.WithWebHostBuilder(builder => builder.UseWebRoot(_webRoot.FullName));

        var response = await site.CreateClient().GetAsync("/");

        Assert.Equal("mini app", await response.Content.ReadAsStringAsync());
        Assert.True(response.Headers.CacheControl?.NoCache);
    }

    [Fact]
    public async Task UnknownApiPath_IsNotReplacedWithPage()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await api.CreateClient().GetAsync("/api/unknown")).StatusCode);
    }

    public void Dispose() => _webRoot.Delete(recursive: true);
}
