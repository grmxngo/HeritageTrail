using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Hosting;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Infrastructure.Email;
using Microsoft.Extensions.DependencyInjection;
using HeritageTrail.Web.Infrastructure.Storage;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace HeritageTrail.Tests;

public sealed class IntegrationConfigurationTests
{
    private static IConfiguration Values(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(x => x.Key, x => x.Value)).Build();

    [Fact]
    public void Startup_DestructiveSeedMode_RejectsConfiguration()
    {
        var config = Values(("HT_PUBLIC_URL", "https://heritage.example.org"), ("HT_SEED", "Reset"));
        var error = Assert.Throws<InvalidOperationException>(() => EnvironmentConfig.Load(config));
        Assert.Contains("HT_SEED", error.Message);
    }

    [Fact]
    public async Task SendEmail_MissingCredentials_ReportsFailure()
    {
        var services = new ServiceCollection();
        services.AddIntegrations(Values(), Storage());
        using var provider = services.BuildServiceProvider();
        Assert.IsType<S3AssetStore>(provider.GetRequiredService<IAssetStore>());
        var sender = provider.GetRequiredService<IEmailSender>();
        await Assert.ThrowsAsync<DeliveryRejectedException>(() => sender.SendAsync("friend@example.test", "Invite", "Hello"));
    }

    [Fact]
    public void ConfigureGmail_GroupedPassword_UsesAuthenticatedSender()
    {
        var config = Values(("GMAIL_ADDRESS", "sender@gmail.com"), ("GMAIL_APP_PASSWORD", "abcd efgh ijkl mnop"));
        var services = new ServiceCollection();
        services.AddIntegrations(config, Storage());
        using var provider = services.BuildServiceProvider();
        var settings = Assert.IsType<EmailSettings>(IntegrationConfiguration.Email(config));
        Assert.Equal("sender@gmail.com", settings.From);
        Assert.Equal("abcdefghijklmnop", settings.GmailAppPassword);
        Assert.DoesNotContain(settings.GmailAppPassword, settings.ToString());
        Assert.IsType<GmailEmailSender>(provider.GetRequiredService<IEmailSender>());
    }

    [Theory]
    [InlineData("sender@gmail.com", null)]
    [InlineData(null, "abcdefghijklmnop")]
    [InlineData("sender@gmail.com", "too short")]
    [InlineData("sender@example.test", "abcdefghijklmnop")]
    [InlineData("sender@gmail.com\nBcc: user@gmail.com", "abcdefghijklmnop")]
    public void ConfigureGmail_IncompleteOrInvalid_RejectsSettings(string? address, string? password) =>
        Assert.Throws<InvalidOperationException>(() => IntegrationConfiguration.Email(Values(
            ("GMAIL_ADDRESS", address), ("GMAIL_APP_PASSWORD", password))));

    private static StorageConfig Storage(params (string Key, string Value)[] overrides)
    {
        var values = new Dictionary<string, string?>
        {
            ["HT_S3_ENDPOINT"] = "http://storage:9000", ["HT_S3_KEY"] = "test", ["HT_S3_SECRET"] = "secret",
            ["HT_S3_BUCKET"] = "images", ["HT_S3_PUBLIC"] = "http://127.0.0.1:9000/images/"
        };
        foreach (var (key, value) in overrides) values[key] = value;
        return IntegrationConfiguration.Storage(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
    }

    [Fact]
    public void UploadKey_ChangedStorageOrigin_KeepsRelativePathsAndRejectsForeignKeys()
    {
        var key = Guid.NewGuid().ToString("N") + ".webp";
        var old = Storage();
        var moved = Storage(("HT_S3_PUBLIC", "https://new.example.test/photos"));
        Assert.Equal(key, old.UploadKey(old.PublicBase + "/" + key));
        Assert.Null(moved.UploadKey(old.PublicBase + "/" + key));
        Assert.Equal(key, moved.UploadKey("/images/uploads/" + key));
        Assert.Null(moved.UploadKey("/images/uploads/../" + key));
        Assert.Null(moved.UploadKey("/images/uploads/" + key + "?other"));
        Assert.Null(moved.UploadKey("/images/uploads/missing.webp"));
    }

    [Fact]
    public void ConfigureStorage_MountedKey_PreservesExplicitSettings()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "mounted-test-value\r\n");
            var mounted = Storage(("HT_S3_SECRET_FILE", path), ("HT_S3_SECRET", "local-test-value"));
            Assert.Equal("mounted-test-value", mounted.SecretKey);
            var direct = Storage(("HT_S3_SECRET", "local-test-value"));
            Assert.Equal("local-test-value", direct.SecretKey);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("http://storage:9000", "storage:9000", false)]
    [InlineData("https://s3.example.test", "s3.example.test", true)]
    public void ConfigureStorage_EndpointScheme_ControlsTls(string endpoint, string authority, bool tls)
    {
        var settings = Storage(("HT_S3_ENDPOINT", endpoint));
        Assert.Equal(authority, settings.Endpoint);
        Assert.Equal(tls, settings.ForceSsl);
        Assert.Equal("http://127.0.0.1:9000/images", settings.PublicBase);
    }

    [Theory]
    [InlineData("HT_S3_ENDPOINT", "storage:9000")]
    [InlineData("HT_S3_ENDPOINT", "http://storage:9000/bucket")]
    [InlineData("HT_S3_ENDPOINT", "https://user:password@storage")]
    [InlineData("HT_S3_PUBLIC", "javascript:alert(1)")]
    [InlineData("HT_S3_PUBLIC", "https://cdn.example.test/images?token=secret")]
    [InlineData("HT_S3_SECRET", " ")]
    public void ConfigureStorage_InvalidValues_RejectsSettings(string key, string value) =>
        Assert.Throws<InvalidOperationException>(() => Storage((key, value)));

    [Fact]
    public void ConfigureStorage_IncompleteS3_PreventsDiskFallback() =>
        Assert.Throws<InvalidOperationException>(() => IntegrationConfiguration.Storage(Values()));
}
