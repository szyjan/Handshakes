using Microsoft.Net.Http.Headers;

namespace Handshakes.Api;

/// <summary>
/// Stops other websites from using the app through the owner's browser. There is no login, so without this
/// any page the owner visits could change the graph. It does not stop other programs or devices, see D6 in docs/decisions.md.
/// </summary>
public static class WebsiteGuard
{
    public static void UseWebsiteGuard(this IApplicationBuilder app) => app.Use((context, next) =>
    {
        // Another website must not show this page in a hidden frame and trick the owner into clicking in it.
        // The rest is a second safeguard: the page may only use its own scripts, and only show pictures from the app.
        var headers = context.Response.Headers;
        headers.ContentSecurityPolicy =
            "default-src 'self'; img-src 'self' blob: data:; style-src 'self' 'unsafe-inline'; " +
            "object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";
        headers.XContentTypeOptions = "nosniff";
        // Other websites cannot show pictures from the app, and are not told that somebody came from it.
        headers["Cross-Origin-Resource-Policy"] = "same-origin";
        headers["Referrer-Policy"] = "same-origin";

        var request = context.Request;
        if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || IsFromOurPage(request))
        {
            return next(context);
        }

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    });

    /// <summary>Browsers say where a request comes from, and a page cannot change that. Tools such as curl say nothing.</summary>
    private static bool IsFromOurPage(HttpRequest request)
    {
        var site = request.Headers["Sec-Fetch-Site"];
        if (site.Count > 0)
        {
            return site == "same-origin";
        }

        var origin = request.Headers[HeaderNames.Origin];
        return origin.Count == 0 || origin == $"{request.Scheme}://{request.Host}";
    }
}
