namespace Dpax.Extensions;

public static class HttpContextExtensions
{
    public static string HostUrl(this HttpContext httpContext)
    {
        return httpContext.Request.Scheme
            + "://"
            + httpContext.Request.Host
            + httpContext.Request.PathBase;
    }
}
