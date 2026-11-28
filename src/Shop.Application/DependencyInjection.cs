using Microsoft.Extensions.DependencyInjection;
using Shop.Application.Features.Orders;
using Shop.Application.Features.Products;

namespace Shop.Application
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddApplication(
            this IServiceCollection services)
        {
            services.AddScoped<GetProductHandler>();
            services.AddScoped<ListProductsHandler>();
            services.AddScoped<PurchaseHandler>();
            services.AddScoped<GetOrderHandler>();

            return services;
        }
    }
}
