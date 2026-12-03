using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Shop.Api.Common.Contracts.Errors;
using Shop.Api.Common.Http;

namespace Shop.Api.Common
{
    // HTTP setup shared by both variants, so the compared hosts differ only in POST /orders.
    public static class ShopApiSetup
    {
        public static IServiceCollection AddShopApi(this IServiceCollection services)
        {
            services.AddOpenApi();

            services.AddControllers()
                // Controllers live in this library; register it explicitly instead of relying on discovery.
                .AddApplicationPart(typeof(ShopApiSetup).Assembly)
                .AddJsonOptions(options =>
                    options.JsonSerializerOptions.Converters.Add(
                        new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper)))
                .ConfigureApiBehaviorOptions(options =>
                {
                    options.InvalidModelStateResponseFactory = context =>
                    {
                        var problems = context.ModelState
                            .Where(entry => entry.Value?.Errors.Count > 0)
                            .Select(entry => $"{entry.Key}: {entry.Value?.Errors[0].ErrorMessage}");

                        var message = string.Join("; ", problems);
                        return new BadRequestObjectResult(
                            new ErrorResponse(new ErrorDetails(ErrorCodes.ValidationError, message)));
                    };
                });

            return services;
        }

        public static WebApplication UseShopApi(this WebApplication app)
        {
            // First in the pipeline, so even the log entry of an unhandled exception carries the correlation id.
            app.UseMiddleware<CorrelationIdMiddleware>();

            // Contract: every unhandled exception becomes 500 INTERNAL_ERROR; details go to logs only, never to the client.
            app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
            {
                context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                await context.Response.WriteAsJsonAsync(new ErrorResponse(
                    new ErrorDetails(ErrorCodes.InternalError, "An unexpected error occurred.")));
            }));

            if (app.Environment.IsDevelopment())
            {
                app.MapOpenApi();
                app.UseSwaggerUI(options =>
                {
                    options.SwaggerEndpoint("/openapi/v1.json", "Shop API v1");
                });
            }

            // No HTTPS redirection: both variants use plain http, so TLS cost does not differ between them.
            app.MapControllers();

            return app;
        }
    }
}
