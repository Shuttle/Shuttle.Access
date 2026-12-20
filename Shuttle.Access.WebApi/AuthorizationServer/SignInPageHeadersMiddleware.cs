namespace Shuttle.Access.WebApi;

public static class SignInPageHeadersApplicationBuilderExtensions
{
    private static readonly string[] Paths = [AuthorizationServerDefaults.SignInPath, AuthorizationServerDefaults.ConsentPath, AuthorizationServerDefaults.SignOutPath];

    /// <summary>
    ///     The sign-in pages have no scripts and are never framed, so their content security policy can be strict.
    ///     `form-action` is deliberately absent, since a browser applies it to the redirect back to the client.
    /// </summary>
    public static IApplicationBuilder UseSignInPageHeaders(this IApplicationBuilder app)
    {
        return app.Use(async (httpContext, next) =>
        {
            if (Paths.Any(path => httpContext.Request.Path.StartsWithSegments(path, StringComparison.OrdinalIgnoreCase)))
            {
                var headers = httpContext.Response.Headers;

                headers.ContentSecurityPolicy = "default-src 'self'; script-src 'none'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'";
                headers["Referrer-Policy"] = "no-referrer";
                headers.XContentTypeOptions = "nosniff";
                headers.XFrameOptions = "DENY";
                headers.CacheControl = "no-store";
            }

            await next(httpContext);
        });
    }
}
