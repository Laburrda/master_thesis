using Shop.Api.Common;
using Shop.Application;
using Shop.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// Reads (products, GET /orders) still go to the database; only purchases go through the broker.
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApplication();
builder.Services.AddRabbitMqMessaging(builder.Configuration).AddRabbitMqPublisher();
builder.Services.AddShopApi();

var app = builder.Build();

// Connect, declare the queues and open the publisher channels before the first request is accepted.
await app.Services.InitializeRabbitMqAsync("shop-api-event");

app.UseShopApi();

app.Run();