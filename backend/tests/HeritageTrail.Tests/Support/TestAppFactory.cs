using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Authentication;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.DependencyInjection;
using System.Diagnostics;
using System.Net.Sockets;
using HeritageTrail.Web.Configuration;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Hosting;
using Xunit;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HeritageTrail.Tests;

/// <summary>
/// Use a new database for each run, on an ephemeral CI service or an owned local mongod.
/// </summary>
public sealed class TestAppFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminEmail = "admin@heritagetrail.local";
    public const string MemberEmail = "member@example.test";
    public static readonly string AdminPassword = Guid.NewGuid().ToString("N");
    public static readonly string MemberPassword = Guid.NewGuid().ToString("N");
    public const int MongoPort = 27020;

    private Process? _mongo;
    private readonly string _database = "heritagetrail_test_" + Guid.NewGuid().ToString("N");
    private readonly Dictionary<string, string?> _previousEnvironment = new();

    private void SetEnvironment(string key, string? value)
    {
        _previousEnvironment.TryAdd(key, Environment.GetEnvironmentVariable(key));
        Environment.SetEnvironmentVariable(key, value);
    }
    private readonly string _tmp = Path.Combine(Path.GetTempPath(), "HeritageTrail.Tests", Guid.NewGuid().ToString("N"));

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "backend", "src", "HeritageTrail.Web")))
        {
            dir = dir.Parent;
        }
        if (dir is null)
        {
            throw new InvalidOperationException("Workspace root (with backend/src/HeritageTrail.Web) not found");
        }
        return dir.FullName;
    }

    public HttpClient Client { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_tmp);
        if (Environment.GetEnvironmentVariable("HT_TEST_MONGO_SERVICE") != "1")
            await StartLocalMongoAsync();

        await InitializeTestReplicaAsync();
        SetEnvironment("HT_DATA_ROOT", _tmp);
        SetEnvironment("ASPNETCORE_ENVIRONMENT", "Production");
        SetEnvironment("HT_PUBLIC_URL", "http://127.0.0.1:3200");
        SetEnvironment("HT_MONGO_URI", $"mongodb://127.0.0.1:{MongoPort}");
        SetEnvironment("HT_DB_NAME", _database);
        SetEnvironment("HT_S3_ENDPOINT", "https://storage.example.test");
        SetEnvironment("HT_S3_PUBLIC", TestAssetStore.BaseUrl);
        SetEnvironment("HT_S3_KEY", "test");
        SetEnvironment("HT_S3_SECRET_FILE", null);
        SetEnvironment("HT_S3_SECRET", "test");
        SetEnvironment("HT_S3_BUCKET", "images");
        SetEnvironment("GMAIL_ADDRESS", null);
        SetEnvironment("GMAIL_APP_PASSWORD", null);
        SetEnvironment("HT_ADMIN_EMAIL", AdminEmail);
        SetEnvironment("HT_ADMIN_PASSWORD", AdminPassword);
        SetEnvironment("HT_SEED", "Once");

        Client = CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });
        var auth = Services.GetRequiredService<AuthService>();
        var (_, error) = await auth.RegisterAsync("Test member", MemberEmail, MemberPassword, null, null, "Student", null);
        if (error is not null) throw new InvalidOperationException(error);
    }

    private static async Task InitializeTestReplicaAsync()
    {
        using var client = new MongoClient($"mongodb://127.0.0.1:{MongoPort}/?directConnection=true");
        var admin = client.GetDatabase("admin");
        var hello = await admin.RunCommandAsync<BsonDocument>(new BsonDocument("hello", 1));
        if (!hello.Contains("setName"))
        {
            if (!hello.GetValue("isreplicaset", false).AsBoolean)
                throw new InvalidOperationException("Test MongoDB must run with --replSet test.");
            var member = new BsonDocument { { "_id", 0 }, { "host", $"localhost:{MongoPort}" } };
            var config = new BsonDocument { { "_id", "test" }, { "members", new BsonArray { member } } };
            await admin.RunCommandAsync<BsonDocument>(new BsonDocument("replSetInitiate", config));
        }
        for (var attempt = 0; attempt < 100; attempt++)
        {
            hello = await admin.RunCommandAsync<BsonDocument>(new BsonDocument("hello", 1));
            if (hello.GetValue("setName", "") == "test" && hello["isWritablePrimary"].AsBoolean) return;
            await Task.Delay(200);
        }
        throw new TimeoutException("Test replica set has no primary.");
    }

    private async Task StartLocalMongoAsync()
    {
        using (var probe = new TcpClient())
        {
            try
            {
                await probe.ConnectAsync("127.0.0.1", MongoPort);
                throw new InvalidOperationException("Refusing to use occupied test MongoDB port " + MongoPort);
            }
            catch (SocketException) { }
        }
        var dbPath = Path.Combine(_tmp, "mongo");
        Directory.CreateDirectory(dbPath);

        var mongod = Directory.GetFiles(@"C:\Program Files\MongoDB\Server", "mongod.exe", SearchOption.AllDirectories)
            .OrderByDescending(x => x)
            .FirstOrDefault()
            ?? throw new InvalidOperationException("mongod.exe not found under C:\\Program Files\\MongoDB\\Server");

        _mongo = Process.Start(new ProcessStartInfo
        {
            FileName = mongod,
            // The cache is capped at 256 MB so that a test run never claims a large share of the machine's memory.
            Arguments = $"--replSet test --dbpath \"{dbPath}\" --port {MongoPort} --bind_ip 127.0.0.1 --quiet --wiredTigerCacheSizeGB 0.25",
            CreateNoWindow = true,
            UseShellExecute = false
        })!;

        var deadline = DateTime.UtcNow.AddSeconds(30);
        var up = false;
        while (DateTime.UtcNow < deadline)
        {
            if (_mongo.HasExited) throw new InvalidOperationException("Owned test MongoDB exited before readiness.");
            try
            {
                using var tcp = new TcpClient();
                await tcp.ConnectAsync("127.0.0.1", MongoPort);
                up = true;
                break;
            }
            catch
            {
                await Task.Delay(300);
            }
        }

        if (!up)
        {
            throw new InvalidOperationException("Test mongod did not start on port " + MongoPort);
        }
    }

    public HttpClient NewClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        HandleCookies = true
    });

    internal TestAssetStore Assets { get; } = new();
    internal TestEmailSender Mail { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IAssetStore>();
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IAssetStore>(Assets);
            services.AddSingleton<IEmailSender>(Mail);
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        // Pin the content root to the web project regardless of where the host is launched from.
        var webRoot = Path.Combine(Root(), "backend", "src", "HeritageTrail.Web");
        builder.ConfigureWebHost(web => web.UseContentRoot(webRoot));
        return base.CreateHost(builder);
    }

    public new Task DisposeAsync()
    {
        if (_mongo is null && Client is not null)
            new MongoDB.Driver.MongoClient($"mongodb://127.0.0.1:{MongoPort}").DropDatabase(_database);
        Client?.Dispose();
        base.Dispose();
        foreach (var (key, value) in _previousEnvironment)
            Environment.SetEnvironmentVariable(key, value);
        try
        {
            _mongo?.Kill(entireProcessTree: true);
            _mongo?.WaitForExit(5000);
        }
        catch
        {
            // process already gone
        }

        try
        {
            Directory.Delete(_tmp, true);
        }
        catch
        {
            // temp cleanup is best-effort
        }
        return Task.CompletedTask;
    }
}
