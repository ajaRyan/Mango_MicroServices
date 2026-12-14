using System.Net;
using Microsoft.Extensions.DependencyInjection;

namespace Mango.GateAwaySolution.Middleware;

/// <summary>
/// Global Ocelot delegating handler that retries transient downstream failures
/// (502/503/504/408 and connection errors) when Render Free tier downstream services wake from spin-down.
/// Only safe read methods (GET, HEAD, OPTIONS) are retried; POST/PUT/DELETE/PATCH are never retried.
/// </summary>
public sealed class ColdStartRetryDelegatingHandler : DelegatingHandler
{
    private static readonly TimeSpan[] DefaultBackoffDelays =
    [
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(4),
        TimeSpan.FromSeconds(8),
        TimeSpan.FromSeconds(12)
    ];

    private readonly IHostEnvironment _environment;
    private readonly ILogger<ColdStartRetryDelegatingHandler> _logger;
    private readonly TimeSpan[] _backoffDelays;

    [ActivatorUtilitiesConstructor]
    public ColdStartRetryDelegatingHandler(
        IHostEnvironment environment,
        ILogger<ColdStartRetryDelegatingHandler> logger)
        : this(environment, logger, DefaultBackoffDelays)
    {
    }

    public ColdStartRetryDelegatingHandler(
        IHostEnvironment environment,
        ILogger<ColdStartRetryDelegatingHandler> logger,
        TimeSpan[] backoffDelays)
    {
        _environment = environment;
        _logger = logger;
        _backoffDelays = backoffDelays;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (_environment.IsEnvironment("Testing") || !IsSafeRetryMethod(request.Method))
        {
            return await base.SendAsync(request, cancellationToken);
        }

        var maxRetries = _backoffDelays.Length;

        for (var attempt = 0; ; attempt++)
        {
            using var attemptRequest = CloneSafeRequest(request);
            try
            {
                var response = await base.SendAsync(attemptRequest, cancellationToken);
                if (!IsTransientStatusCode(response.StatusCode) || attempt >= maxRetries)
                {
                    return response;
                }

                _logger.LogWarning(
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
                _logger.LogWarning(
                    ex,
                    "Gateway cold-start retry {Attempt}/{MaxRetries} for {Method} {Uri} after transient error.",
                    attempt + 1,
                    maxRetries,
                    request.Method,
                    request.RequestUri);
            }

            await Task.Delay(_backoffDelays[attempt], cancellationToken);
        }
    }

    private static bool IsSafeRetryMethod(HttpMethod method) =>
        method == HttpMethod.Get ||
        method == HttpMethod.Head ||
        method == HttpMethod.Options;

    private static bool IsTransientStatusCode(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.BadGateway
            or HttpStatusCode.ServiceUnavailable
            or HttpStatusCode.GatewayTimeout
            or HttpStatusCode.RequestTimeout;

    private static HttpRequestMessage CloneSafeRequest(HttpRequestMessage source)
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

        return clone;
    }
}
