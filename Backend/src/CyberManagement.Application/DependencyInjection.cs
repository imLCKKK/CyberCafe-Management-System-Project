using CyberManagement.Application.DTOs.Authentication;
using CyberManagement.Application.DTOs.Revenue;
using CyberManagement.Application.Interfaces.Services;
using CyberManagement.Application.Interfaces.Validation;
using CyberManagement.Application.Services;
using CyberManagement.Application.Validators;
using CyberManagement.Application.Validators.Authentication;
using Microsoft.Extensions.DependencyInjection;
namespace CyberManagement.Application
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddApplicationServices(this IServiceCollection services)
        {
            services.AddScoped<IIdentityService, IdentityService>();
            services.AddScoped<IIdentitySeeder, IdentitySeeder>();
            services.AddScoped<ICustomerIdentityService, CustomerIdentityService>();
            services.AddScoped<IComputerService, ComputerService>();
            services.AddScoped<ISessionService, SessionService>();
            services.AddScoped<CatalogService>();
            services.AddScoped<ICustomerService, CustomerService>();
            services.AddScoped<ITournamentService, TournamentService>();
            services.AddScoped<ITeamBalancingService, TeamBalancingService>();
            services.AddScoped<CounterTopUpService>();
            services.AddScoped<EmployeesService>();
            services.AddScoped<OrderService>();
            services.AddScoped<OrderWalletRefunds>();
            services.AddScoped<OrderCancellations>();
            services.AddScoped<OrderRefundManagement>();
            services.AddSingleton(TimeProvider.System);
            services.AddScoped<IOrderZaloPaySettlement, OrderZaloPaySettlement>();
            services.AddScoped<IVoucherService, VoucherService>();
            services.AddScoped<IRequestValidator<LoginCommand>, LoginCommandValidator>();
            services.AddScoped<IRequestValidator<CustomerLoginCommand>, CustomerLoginCommandValidator>();
            services.AddScoped<IInventoryService, InventoryService>();
            services.AddScoped<InvoiceService>();
            services.AddScoped<IInvoiceService>(provider => provider.GetRequiredService<InvoiceService>());
            services.AddScoped<ISessionInvoiceIssuer>(provider => provider.GetRequiredService<InvoiceService>());

            services.AddScoped<IRequestValidator<RevenueFilterRequest>, RevenueRequestValidator>();
            services.AddScoped<IRevenueService, RevenueService>();
            return services;
        }
    }
}
