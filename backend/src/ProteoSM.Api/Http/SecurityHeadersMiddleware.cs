namespace ProteoSM.Api.Http;

/// <summary>
/// Adds the browser security headers to every response: pages, static files, API results and errors (ADR-0060).
/// The headers are set when the response starts, so the exception handler cannot clear them.
/// </summary>
internal sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    // style-src keeps 'unsafe-inline': the Astryx runtime inserts style elements. Scripts come from the site only.
    public const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; "
        + "font-src 'self'; connect-src 'self'; object-src 'none'; base-uri 'self'; frame-ancestors 'none'";

    public const string ReferrerPolicy = "same-origin";
    public const string FrameOptions = "DENY";
    public const string NoSniff = "nosniff";

    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers.ContentSecurityPolicy = ContentSecurityPolicy;
            headers.XContentTypeOptions = NoSniff;
            headers.XFrameOptions = FrameOptions;
            headers["Referrer-Policy"] = ReferrerPolicy;
            return Task.CompletedTask;
        });
        return next(context);
    }
}
