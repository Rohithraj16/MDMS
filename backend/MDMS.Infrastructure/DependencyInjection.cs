using MDMS.Application.Zones;
using MDMS.Application.Meters;
using MDMS.Application.Customers;
using MDMS.Application.Users;
using MDMS.Application.Bills;
using MDMS.Application.Payments;
using MDMS.Application.Alerts;
using MDMS.Application.Notifications;
using MDMS.Application.AuditLogs;
using MDMS.Application.Settings;
using MDMS.Application.Dashboards;
using MDMS.Application.Reports;
using MDMS.Application.Accounts;
using MDMS.Application.Authentication;
using MDMS.Application.Access;
using MDMS.Application.Email;
using MDMS.Application.Imports;
using MDMS.Application.SupportTickets;
using MDMS.Infrastructure.Authentication;
using MDMS.Infrastructure.Authorization;
using MDMS.Infrastructure.Accounts;
using MDMS.Infrastructure.Customers;
using MDMS.Infrastructure.Email;
using MDMS.Infrastructure.Imports;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Repositories;
using MDMS.Infrastructure.Billing;
using MDMS.Infrastructure.Payments;
using MDMS.Infrastructure.Readings;
using MDMS.Infrastructure.Notifications;
using MDMS.Infrastructure.SupportTickets;
using MDMS.Infrastructure.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MDMS.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:DefaultConnection must be configured.");
        }

        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseNpgsql(connectionString));
        services.AddScoped<IZoneQueries, ZoneQueries>();
        services.AddScoped<IMeterQueries, MeterQueries>();
        services.AddScoped<IMeterService, MeterService>();
        services.AddScoped<IReadingIngestionService, ReadingIngestionService>();
        services.AddScoped<ICustomerQueries, CustomerQueries>();
        services.AddScoped<IUserQueries, UserQueries>();
        services.AddScoped<IBillQueries, BillQueries>();
        services.AddScoped<IBillGenerationService, BillGenerationService>();
        services.AddScoped<IBillLifecycleService, BillLifecycleService>();
        services.AddScoped<IPaymentService, PaymentService>();
        services.AddSingleton<IPaymentGateway, MockPaymentGateway>();
        services.AddScoped<IAlertQueries, AlertQueries>();
        services.AddScoped<INotificationQueries, NotificationQueries>();
        services.AddScoped<INotificationEventPublisher, NotificationEventPublisher>();
        services.AddScoped<IAuditLogQueries, AuditLogQueries>();
        services.AddScoped<ISettingsQueries, SettingsQueries>();
        services.AddScoped<IRetentionCleanupService, RetentionCleanupService>();
        services.AddScoped<IDashboardQueries, DashboardQueries>();
        services.AddScoped<IReportQueries, ReportQueries>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IProfileChangeService, ProfileChangeService>();
        services.AddScoped<ICustomerService, CustomerService>();
        services.AddScoped<ISupportTicketService, SupportTicketService>();
        services.AddScoped<ICsvImportService, CsvImportService>();
        services.AddScoped<IUserBulkService, UserBulkService>();
        services.AddScoped<IAdminUserService, AdminUserService>();
        services.AddScoped<IZoneManagementService, ZoneManagementService>();
        services.AddScoped<IPasswordWorkflowService, IdentityPasswordWorkflowService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IEmailSender, MailKitEmailSender>();
        services.AddScoped<IResourceAccessService, ResourceAccessService>();

        return services;
    }
}
