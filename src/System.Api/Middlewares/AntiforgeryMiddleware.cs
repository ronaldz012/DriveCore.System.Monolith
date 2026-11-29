using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using System.Api.Filters;

namespace System.Api.Middlewares;

// CSRF protection for a cookie-authenticated API. The SPA must call
// GET /api/Auth/antiforgery once and echo the token in the X-XSRF-TOKEN
// header on every unsafe method. ApiKey endpoints are platform tooling
// (no browser, no ambient credentials) and skip the check.
public class AntiforgeryMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IAntiforgery antiforgery)
    {
        var endpoint = context.GetEndpoint();

        if (endpoint is not null
            && !HttpMethods.IsGet(context.Request.Method)
            && !HttpMethods.IsHead(context.Request.Method)
            && !HttpMethods.IsOptions(context.Request.Method)
            && endpoint.Metadata.GetMetadata<ApiKeyAttribute>() is null)
        {
            await antiforgery.ValidateRequestAsync(context);
        }

        await next(context);
    }
}
