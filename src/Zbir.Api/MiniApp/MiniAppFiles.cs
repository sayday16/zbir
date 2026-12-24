using Microsoft.Net.Http.Headers;

namespace Zbir.Api.MiniApp;

internal static class MiniAppFiles
{
    public static void UseMiniAppFiles(this IApplicationBuilder app)
    {
        app.UseDefaultFiles();
        app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = context =>
                context.Context.Response.Headers[HeaderNames.CacheControl] = "no-cache"
        });
    }
}
