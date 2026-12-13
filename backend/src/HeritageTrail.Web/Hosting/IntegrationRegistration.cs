using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Infrastructure.Email;
using HeritageTrail.Web.Infrastructure.Storage;
using Minio;

namespace HeritageTrail.Web.Hosting;

/// <summary>Wires external infrastructure adapters (SMTP or file outbox, S3/RustFS or local uploads) into DI.</summary>
public static class IntegrationRegistration
{
    /// <summary>Registers email delivery and asset storage implementations matching the active environment configuration.</summary>
    public static void AddIntegrations(this IServiceCollection services, IConfiguration configuration, EnvironmentConfig environment)
    {
        // Choose live SMTP when HT_SMTP_HOST is configured; otherwise persist invitations to the local mail outbox.
        var email = IntegrationConfiguration.Email(configuration);
        services.AddSingleton(email);
        services.AddSingleton<MailOutbox>();
        if (email.Enabled) services.AddSingleton<IEmailSender, SmtpEmailSender>();
        else services.AddSingleton<IEmailSender>(sp => sp.GetRequiredService<MailOutbox>());

        // Choose S3-compatible object storage or the local uploads directory for admin-uploaded media.
        services.AddSingleton(environment.Storage);
        if (environment.Storage.Provider == "s3")
        {
            services.AddSingleton<IMinioClient>(_ => new MinioClient()
                .WithEndpoint(environment.Storage.Endpoint)
                .WithCredentials(environment.Storage.AccessKey, environment.Storage.SecretKey)
                .WithSSL(environment.Storage.ForceSsl).Build());
            services.AddSingleton<IAssetStore, S3AssetStore>();
        }
        else services.AddSingleton<IAssetStore, LocalAssetStore>();
        services.AddSingleton<ImageUploadService>();
    }
}
