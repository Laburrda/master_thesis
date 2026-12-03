using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Shop.Api.Common.Http
{
    // One id per request: taken from X-Correlation-Id or generated, returned in the response,
    // attached to every log entry of the request and passed on to the broker in the event-driven variant.
    public static partial class CorrelationId
    {
        public const string HeaderName = "X-Correlation-Id";
        private const string ItemKey = "CorrelationId";

        public static string GetCorrelationId(this HttpContext context) =>
            context.Items[ItemKey] as string
            ?? throw new InvalidOperationException("Correlation id is missing; is CorrelationIdMiddleware registered?");

        // Client-supplied values end up in logs and message properties, so only short, plain ids are accepted.
        internal static bool IsAcceptable(string value) => AllowedFormat().IsMatch(value);

        internal static void Set(HttpContext context, string correlationId) => context.Items[ItemKey] = correlationId;

        [GeneratedRegex("^[A-Za-z0-9._-]{1,64}$")]
        private static partial Regex AllowedFormat();
    }

    public sealed class CorrelationIdMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<CorrelationIdMiddleware> _logger;

        public CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            var correlationId = context.Request.Headers[CorrelationId.HeaderName].ToString();
            if (!CorrelationId.IsAcceptable(correlationId))
                correlationId = Guid.NewGuid().ToString("N");

            CorrelationId.Set(context, correlationId);

            // Set when the response starts, not now: the exception handler clears headers before writing a 500.
            context.Response.OnStarting(() =>
            {
                context.Response.Headers[CorrelationId.HeaderName] = correlationId;
                return Task.CompletedTask;
            });

            // A message template keeps it readable in the console and a separate field for structured log sinks.
            using (_logger.BeginScope("CorrelationId:{CorrelationId}", correlationId))
            {
                await _next(context);
            }
        }
    }
}