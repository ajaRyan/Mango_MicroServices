using Mango.Web.Middleware;

namespace Mango.Web.Utility;

/// <summary>
/// Forwards the current request's X-Correlation-Id to outbound API calls.
/// </summary>
public sealed class CorrelationIdDelegatingHandler(IHttpContextAccessor httpContextAccessor) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!request.Headers.Contains(CorrelationIdMiddleware.HeaderName))
        {
            var context = httpContextAccessor.HttpContext;
            var correlationId = context?.Items["CorrelationId"] as string
                ?? context?.Request.Headers[CorrelationIdMiddleware.HeaderName].FirstOrDefault()
                ?? Guid.NewGuid().ToString("N");

            request.Headers.TryAddWithoutValidation(CorrelationIdMiddleware.HeaderName, correlationId);
        }

        return base.SendAsync(request, cancellationToken);
    }
}
