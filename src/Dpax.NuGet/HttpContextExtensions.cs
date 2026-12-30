namespace Dpax.NuGet;

internal static class HttpContextExtensions
{
    public static string HostUrl(this HttpContext httpContext)
    {
        return httpContext.Request.Scheme
            + "://"
            + httpContext.Request.Host
            + httpContext.Request.PathBase;
    }
}
