using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Infrastructure.Email;
using HeritageTrail.Web.Infrastructure.Storage;
using Minio;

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
        services.AddSingleton<IMinioClient>(_ => new MinioClient()
            .WithEndpoint(storage.Endpoint)
            .WithCredentials(storage.AccessKey, storage.SecretKey)
            .WithSSL(storage.ForceSsl).Build());
        services.AddSingleton<IAssetStore, S3AssetStore>();
        services.AddSingleton<ImageUploadService>();
    }
}
