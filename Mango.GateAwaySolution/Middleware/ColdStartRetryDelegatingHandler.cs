using System.Net;

namespace Mango.GateAwaySolution.Middleware;

/// <summary>
/// Global Ocelot delegating handler that retries transient downstream failures
/// (502/503/504/408 and connection errors) when Render Free tier downstream services wake from spin-down.
/// </summary>
public sealed class ColdStartRetryDelegatingHandler(
    IHostEnvironment environment,
    ILogger<ColdStartRetryDelegatingHandler> logger) : DelegatingHandler
{
    private static readonly TimeSpan[] BackoffDelays =
    [
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(4),
        TimeSpan.FromSeconds(8),
        TimeSpan.FromSeconds(12)
    ];

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (environment.IsEnvironment("Testing"))
        {
            return await base.SendAsync(request, cancellationToken);
        }

        byte[]? bodyBytes = null;
        string? contentType = null;
        if (request.Content is not null)
        {
            bodyBytes = await request.Content.ReadAsByteArrayAsync(cancellationToken);
            contentType = request.Content.Headers.ContentType?.ToString();
        }

        var maxRetries = request.Method == HttpMethod.Get || request.Method == HttpMethod.Head
            ? BackoffDelays.Length
            : 3;

        for (var attempt = 0; ; attempt++)
        {
            using var attemptRequest = CloneRequest(request, bodyBytes, contentType);
            try
            {
                var response = await base.SendAsync(attemptRequest, cancellationToken);
                if (!IsTransientStatusCode(response.StatusCode) || attempt >= maxRetries)
                {
                    return response;
                }

                logger.LogWarning(
                    "Gateway cold-start retry {Attempt}/{MaxRetries} for {Method} {Uri} after HTTP {StatusCode}.",
                    attempt + 1,
                    maxRetries,
                    request.Method,
                    request.RequestUri,
                    (int)response.StatusCode);

                response.Dispose();
            }
            catch (Exception ex) when (
                attempt < maxRetries &&
                !cancellationToken.IsCancellationRequested &&
                (ex is HttpRequestException || ex is TaskCanceledException))
            {
                logger.LogWarning(
                    ex,
                    "Gateway cold-start retry {Attempt}/{MaxRetries} for {Method} {Uri} after transient error.",
                    attempt + 1,
                    maxRetries,
                    request.Method,
                    request.RequestUri);
            }

            await Task.Delay(BackoffDelays[attempt], cancellationToken);
        }
    }

    private static bool IsTransientStatusCode(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.BadGateway
            or HttpStatusCode.ServiceUnavailable
            or HttpStatusCode.GatewayTimeout
            or HttpStatusCode.RequestTimeout;

    private static HttpRequestMessage CloneRequest(HttpRequestMessage source, byte[]? bodyBytes, string? contentType)
    {
        var clone = new HttpRequestMessage(source.Method, source.RequestUri)
        {
            Version = source.Version,
            VersionPolicy = source.VersionPolicy
        };

        foreach (var header in source.Headers)
        {
            clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        if (bodyBytes is not null)
        {
            var content = new ByteArrayContent(bodyBytes);
            if (!string.IsNullOrWhiteSpace(contentType))
            {
                content.Headers.TryAddWithoutValidation("Content-Type", contentType);
            }
            clone.Content = content;
        }

        return clone;
    }
}
