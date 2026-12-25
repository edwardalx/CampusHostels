using System;
using CampusHostels.API.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CampusHostels.API.Application.Services;

public static class EmailSenderRegistration
{
    public static IServiceCollection AddEmailSender(this IServiceCollection services, IConfiguration configuration)
    {
        var provider = configuration["Email:Provider"]?.Trim();

        if (string.IsNullOrEmpty(provider) || string.Equals(provider, "Smtp", StringComparison.OrdinalIgnoreCase))
        {
            services.AddScoped<IEmailSender, SmtpEmailSender>();
            return services;
        }

        if (string.Equals(provider, "SendGrid", StringComparison.OrdinalIgnoreCase))
        {
            services.AddScoped<IEmailSender, SendGridEmailSender>();
            return services;
        }

        throw new InvalidOperationException(
            $"Unsupported Email:Provider '{provider}'. Use 'Smtp' or 'SendGrid'.");
    }
}
