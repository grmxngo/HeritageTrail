using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Infrastructure.Email;
using HeritageTrail.Web.Infrastructure.Storage;
using Amazon.S3;

namespace HeritageTrail.Web.Hosting;

public static class IntegrationRegistration
{
    public static void AddIntegrations(this IServiceCollection services, IConfiguration configuration, StorageConfig storage)
    {
        var gmail = IntegrationConfiguration.Email(configuration);
        services.AddSingleton<IEmailSender>(new GmailEmailSender(gmail));
        services.AddSingleton(storage);
        services.AddHttpClient("catalogue", client =>
        {
            var scheme = storage.ForceSsl ? "https" : "http";
            client.BaseAddress = new Uri($"{scheme}://{storage.Endpoint}/{storage.Bucket}/catalogue/");
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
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
        services.AddHostedService<AssetCleanupWorker>();
        services.AddSingleton<ImageUploadService>();
    }
}
