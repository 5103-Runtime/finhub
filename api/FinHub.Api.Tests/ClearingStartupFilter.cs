using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace FinHub.Api.Tests;

/// <summary>
/// Adds a last middleware that sends the request to an error path and clears the response,
/// as an exception handler does, and answers 410.
/// </summary>
internal sealed class ClearingStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        next(app);
        app.Run(context =>
        {
            context.Request.Path = "/error";
            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status410Gone;
            return Task.CompletedTask;
        });
    };
}
