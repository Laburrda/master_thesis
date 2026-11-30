using Shop.Api.Common;
using Shop.Application;
using Shop.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApplication();
builder.Services.AddShopApi();

var app = builder.Build();

app.UseShopApi();

app.Run();
