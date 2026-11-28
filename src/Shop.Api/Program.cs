using Microsoft.AspNetCore.Mvc;
using Shop.Api.Contracts.Errors;
using Shop.Application;
using Shop.Infrastructure;
using System.Text.Json;
using System.Text.Json.Serialization;


var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApplication();

builder.Services.AddControllers()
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

var app = builder.Build();

// Contract: every unhandled exception becomes 500 INTERNAL_ERROR; details go to logs only, never to the client.
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    await context.Response.WriteAsJsonAsync(new ErrorResponse(
        new ErrorDetails(ErrorCodes.InternalError, "An unexpected error occurred.")));
}));

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "Shop API v1");
    });
}

app.UseHttpsRedirection();

app.MapControllers();

app.Run();


