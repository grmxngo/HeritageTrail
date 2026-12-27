using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Infrastructure.Email;
using HeritageTrail.Web.Infrastructure.Storage;
using Amazon.S3;

namespace HeritageTrail.Web.Hosting;

/// <summary>Registers the outside services the site uses: Gmail for email and S3 storage for images.</summary>
public static class IntegrationRegistration
{
    /// <summary>Called once when the server starts.</summary>
    public static void AddIntegrations(this IServiceCollection services, IConfiguration configuration, StorageConfig storage)
    {
        var email = IntegrationConfiguration.Email(configuration);
        services.AddSingleton<IEmailSender>(new GmailEmailSender(email));
        services.AddSingleton(storage);
        // Reads public images over plain HTTP. Redirects are refused so that it can only reach our own storage.
        services.AddHttpClient("catalogue", client =>
        {
            var scheme = storage.ForceSsl ? "https" : "http";
            client.BaseAddress = new Uri($"{scheme}://{storage.Endpoint}/{storage.Bucket}/");
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        // Writes and deletes images. RustFS follows the S3 protocol, so the Amazon client works with it.
        services.AddSingleton<IAmazonS3>(_ => new AmazonS3Client(storage.AccessKey, storage.SecretKey,
            new AmazonS3Config
            {
                ServiceURL = $"{(storage.ForceSsl ? "https" : "http")}://{storage.Endpoint}",
                AuthenticationRegion = "us-east-1",
                ForcePathStyle = true,
                MaxErrorRetry = 1,
                Timeout = TimeSpan.FromSeconds(10)
            }));
        services.AddSingleton<IAssetStore, S3AssetStore>();
        services.AddSingleton<PublicationMedia>();
        services.AddSingleton<AssetCleanup>();
        // Runs in the background and removes image files that are no longer used.
        services.AddHostedService<AssetCleanupWorker>();
        services.AddSingleton<ImageUploadService>();
    }
}
