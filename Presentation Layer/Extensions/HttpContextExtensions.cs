using System.Security.Claims;

namespace Presentation_Layer.Extensions
{
    public static class HttpContextExtensions
    {
        public static string GetIp(this HttpContext context)
        {
            return context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        }

    }
}
