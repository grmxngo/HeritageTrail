using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Hosting;
using HeritageTrail.Web.Infrastructure.Storage;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace HeritageTrail.Tests;

public sealed class IntegrationConfigurationTests
{
    private static IConfiguration Values(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(x => x.Key, x => x.Value)).Build();

    [Fact]
    public void Unconfigured_email_uses_outbox() => Assert.False(IntegrationConfiguration.Email(Values()).Enabled);

    [Fact]
    public void Resend_accepts_a_single_named_sender()
    {
        var settings = IntegrationConfiguration.Email(Values(
            ("RESEND_API_KEY", "re_test-only"), ("RESEND_FROM", "HeritageTrail <sender@example.test>")));
        Assert.True(settings.Enabled);
        Assert.Equal("HeritageTrail <sender@example.test>", settings.From);
        Assert.DoesNotContain(settings.ApiKey, settings.ToString());
    }

    [Theory]
    [InlineData("re_test", null)]
    [InlineData(null, "sender@example.test")]
    [InlineData("re_test", "not-an-address")]
    [InlineData("invalid", "sender@example.test")]
    [InlineData("re_test", "sender@example.test\r\nBcc: other@example.test")]
    [InlineData("re_test", "sender@example.test, other@example.test")]
    [InlineData("re_test\nkey", "sender@example.test")]
    public void Invalid_resend_settings_fail_at_startup(string? key, string? sender) =>
        Assert.Throws<InvalidOperationException>(() => IntegrationConfiguration.Email(Values(
            ("RESEND_API_KEY", key), ("RESEND_FROM", sender))));

    private static StorageConfig S3 => new()
    {
        Provider = "s3", Endpoint = "http://storage:9000", AccessKey = "test", SecretKey = "secret",
        Bucket = "images", PublicBase = "http://127.0.0.1:9000/images/"
    };

    [Fact]
    public void Storage_reads_the_mounted_key_without_changing_direct_configuration()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "mounted-test-value\r\n");
            var mounted = IntegrationConfiguration.Storage(
                Values(("HT_S3_SECRET_FILE", path), ("HT_S3_SECRET", "local-test-value")), S3);
            Assert.Equal("mounted-test-value", mounted.SecretKey);
            var direct = IntegrationConfiguration.Storage(Values(("HT_S3_SECRET", "local-test-value")), S3);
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
    public void S3_endpoint_scheme_controls_tls(string endpoint, string authority, bool tls)
    {
        var settings = IntegrationConfiguration.Storage(Values(("HT_S3_ENDPOINT", endpoint)), S3);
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
    [InlineData("HT_S3_PROVIDER", "typo")]
    public void Invalid_storage_configuration_is_rejected(string key, string value) =>
        Assert.Throws<InvalidOperationException>(() => IntegrationConfiguration.Storage(Values((key, value)), S3));

    [Fact]
    public void Incomplete_s3_configuration_does_not_fall_back_to_disk() =>
        Assert.Throws<InvalidOperationException>(() => IntegrationConfiguration.Storage(
            Values(("HT_S3_PROVIDER", "s3")), new StorageConfig()));
}
