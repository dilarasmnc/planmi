using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PlanMi.Application.Admin;
using PlanMi.Application.Auth;
using PlanMi.Application.Common;
using PlanMi.Application.Staff;
using PlanMi.Domain.Entities;

namespace PlanMi.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<AppOptions>(config.GetSection("App"));
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>(); // PBKDF2 (ASP.NET Identity)
        services.AddScoped<PasswordResetService>();
        services.AddScoped<AuthService>();
        services.AddScoped<SuperAdminService>();
        services.AddScoped<StaffService>();
        services.AddScoped<Clinics.ClinicAccess>();
        services.AddScoped<Clinics.ClinicSettingsService>();
        services.AddScoped<Clinics.TreatmentTypeService>();
        services.AddScoped<Clinics.UnitService>();
        services.AddScoped<Clinics.DentistService>();
        services.AddScoped<Pages.PageService>();
        services.AddScoped<Pages.PublicPageService>();
        services.AddScoped<Consent.ConsentTextService>();
        services.AddScoped<Booking.OnlineBookingService>();
        services.AddScoped<Booking.PatientLinkService>();
        services.AddScoped<Ai.TreatmentSuggester>();
        services.AddScoped<Pages.ContentDraftService>();
        services.AddScoped<Clinics.AvailabilityBlocksService>();
        services.AddScoped<Scheduling.AvailabilityService>();
        services.AddScoped<Appointments.AppointmentService>();
        services.AddScoped<Reports.ReportService>();
        services.AddScoped<Appointments.TreatmentSeriesService>();
        services.AddScoped<Privacy.PatientAnonymizer>();
        services.AddScoped<Privacy.DataRequestService>();
        services.Configure<Notifications.EmailDeliveryOptions>(config.GetSection("Email"));
        services.AddScoped<Notifications.NotificationOutbox>(); // INotificationDispatcher: PlanMi.Jobs (AddJobs)
        return services;
    }
}
