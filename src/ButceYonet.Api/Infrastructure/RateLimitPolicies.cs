using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace ButceYonet.Api.Infrastructure;

public static class RateLimitPolicies
{
    public const string WrappedShared = "wrapped-shared";

    public static IServiceCollection AddButceYonetRateLimiting(this IServiceCollection services)
    {
        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // Public paylaşım sayfası: IP başına dakikada 30 istek.
            options.AddPolicy(WrappedShared, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientIp(context),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 30,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                }));
        });
    }

    // API reverse proxy arkasında çalışıyor; proxy'nin eklediği ilk X-Forwarded-For değeri istemci IP'sidir.
    // Başlık yoksa bağlantı IP'si kullanılır.
    private static string ClientIp(HttpContext context)
    {
        var forwarded = context.Request.Headers["X-Forwarded-For"].ToString();
        if (!string.IsNullOrWhiteSpace(forwarded))
            return forwarded.Split(',')[0].Trim();

        return context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }
}
