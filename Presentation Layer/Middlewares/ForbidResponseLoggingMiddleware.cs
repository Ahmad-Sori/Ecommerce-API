using Business_Layer.Business;
using System.Security.Claims;

namespace Presentation_Layer.Middleware
{
    public class ForbidResponseLoggingMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<ForbidResponseLoggingMiddleware> _logger;

        public ForbidResponseLoggingMiddleware(RequestDelegate next, ILogger<ForbidResponseLoggingMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            await _next(context);

            if (context.Response.StatusCode == StatusCodes.Status403Forbidden)
            {
                var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "anonymous";
                var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                var path = context.Request.Path;

                _logger.LogWarning("Forbidden access. UserId={UserId}, Path={Path}, IP={IP}", userId, path, ip);
            }
        }
    }
}