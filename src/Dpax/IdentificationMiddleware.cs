internal class IdentificationMiddleware(
    ILogger<IdentificationMiddleware> logger
) : IMiddleware
{
    public async Task InvokeAsync(
        HttpContext context,
        RequestDelegate next
    )
    {
        logger.LogInformation(
            "Request made to: {Url}",
            context.Request.Path
        );

        await next(context);
    }
}
