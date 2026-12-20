using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NexVoce.Infrastructure.Ai;
using NexVoce.Infrastructure.Data;
using NexVoce.Infrastructure.Export;
using NexVoce.Infrastructure.Media;
using NexVoce.Infrastructure.Security;
using NexVoce.Infrastructure.Services;

namespace NexVoce.Infrastructure;

public static class InfrastructureServiceExtensions
{
    public static IServiceCollection AddNexVoceInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var keysPath = configuration.GetValue<string>("NexVoce:DataProtectionKeysPath") ?? "data/dataprotection-keys";
        Directory.CreateDirectory(keysPath);

        services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
            .SetApplicationName("NexVoce");

        services.AddSingleton<ISecretProtector, SecretProtector>();
        services.AddSingleton<SqlitePragmaInterceptor>();
        services.AddSingleton<IDatabaseConfigStore, JsonDatabaseConfigStore>();
        services.AddSingleton<IDynamicDbContextFactory, DynamicNexVoceDbContextFactory>();
        services.AddSingleton<IDbContextFactory<NexVoceDbContext>>(sp => sp.GetRequiredService<IDynamicDbContextFactory>());
        services.AddScoped<IDatabaseMigrationService, DatabaseMigrationService>();

        services.AddHttpClient("AiClient", client =>
        {
            client.Timeout = TimeSpan.FromMinutes(3);
        });
        services.AddScoped<ISystemSettingsService, SystemSettingsService>();
        services.AddScoped<IEmailSenderService, SmtpEmailSenderService>();
        services.AddScoped<IAiProviderClient, AiProviderClient>();
        services.AddSingleton<IMediaIngestionService, MediaIngestionService>();
        services.AddSingleton<AiJobNotifier>();
        services.AddScoped<IAiPipelineService, AiPipelineService>();
        services.AddScoped<IFlatRateExpenseService, FlatRateExpenseService>();
        services.AddHostedService<AiProcessingBackgroundService>();
        services.AddSingleton<IInvoicePdfGenerator, InvoicePdfGenerator>();
        services.AddSingleton<IFatturaPaXmlGenerator, FatturaPaXmlGenerator>();
        services.AddSingleton<IFlatRateExpenseExcelGenerator, FlatRateExpenseExcelGenerator>();
        services.AddSingleton<IFlatRateExpensePdfGenerator, FlatRateExpensePdfGenerator>();

        return services;
    }
}
