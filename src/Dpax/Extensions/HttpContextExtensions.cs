namespace Dpax.Extensions;

public static class HttpContextExtensions
{
    internal static IResult ReadJson<T>(this HttpContext http, T? value)
        where T : class
    {
        if (value is null)
            return TypedResults.NotFound();

        return HttpMethods.IsHead(http.Request.Method) ? http.JsonHead() : TypedResults.Ok(value);
    }

    internal static IResult JsonHead(this HttpContext http)
    {
        http.Response.ContentType = "application/json; charset=utf-8";
        return TypedResults.Ok();
    }

    public static string HostUrl(this HttpContext httpContext)
    {
        return httpContext.Request.Scheme
            + "://"
            + httpContext.Request.Host
            + httpContext.Request.PathBase;
    }
}
