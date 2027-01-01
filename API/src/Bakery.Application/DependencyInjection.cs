using Bakery.Application.Services;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Bakery.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssemblyContaining<DependencyInjectionMarker>(ServiceLifetime.Singleton);
        services.AddSingleton(TimeProvider.System);

        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ICustomerEnquiryService, CustomerEnquiryService>();
        services.AddSingleton<IEmailTemplateService, EmailTemplateService>();
        services.AddScoped<IEmailNotificationService, EmailNotificationService>();
        services.AddScoped<IEmailHistoryService, EmailHistoryService>();
        services.AddScoped<OrderStatusProcessor>();
        services.AddScoped<IOrderRequestService, OrderRequestService>();
        services.AddScoped<IProductService, ProductService>();
        services.AddScoped<ICustomisationService, CustomisationService>();
        services.AddScoped<ICartService, CartService>();
        services.AddScoped<IAddressService, AddressService>();
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<IDashboardService, DashboardService>();
        return services;
    }

    private sealed class DependencyInjectionMarker
    {
    }
}
