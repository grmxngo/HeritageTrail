using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Hosting;
using HeritageTrail.Web.Infrastructure.Persistence;
using HeritageTrail.Web.Infrastructure.Email;
using Serilog;

// HeritageTrail API and Admin Console entry point.
if (args is ["--check-mail"])
{
    Environment.ExitCode = await MailCheck.RunAsync(new ConfigurationBuilder().AddEnvironmentVariables().Build());
    return;
}
var builder = WebApplication.CreateBuilder(args);

// Logging: console + rolling daily files under DataRoot/logs.
builder.Host.UseSerilog((context, config) =>
    config.WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
          .WriteTo.File(Path.Combine(WorkspacePaths.DataRoot, "logs",
              builder.Environment.EnvironmentName.ToLowerInvariant(), "api-.log"), rollingInterval: RollingInterval.Day, retainedFileCountLimit: 7)
          .MinimumLevel.Information()
          .MinimumLevel.Override("Microsoft.AspNetCore", Serilog.Events.LogEventLevel.Warning));

// Step 2 — Services: configuration, database, authentication, e-mail, storage, rate limiting, MVC.
var envConfig = EnvironmentConfig.Load(builder.Configuration);
builder.AddHeritageTrail(envConfig);
var app = builder.Build();

// Step 3 — Seeding: create the indexes and fill an empty database with the content (admin account, sites,
// programmes, About us pages, gallery, contact details). It runs before the app starts listening.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<MongoContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    try
    {
        if (envConfig.SeedMode != "None") await db.WaitUntilWritableAsync(TimeSpan.FromMinutes(2), logger);
        await SeedService.RunAsync(db, envConfig, logger, app.Environment);
    }
    catch (Exception ex) when (envConfig.SeedMode == "None" &&
                               ex is MongoDB.Driver.MongoException or TimeoutException)
    {
        // Without initialization the API may start degraded. A failed seed must stop startup
        // so the next launch can finish it before any edits are accepted.
        logger.LogWarning(ex, "Seed skipped — MongoDB unreachable? Health endpoint will report degraded.");
    }
}

// Step 4 — HTTP pipeline (in the correct order) and the routes that are not attribute-routed.
app.UseHeritageTrail(envConfig);
app.MapHeritageTrail(envConfig);
app.Run();

/// <summary>Name the generated Program class so the integration tests can host the application.</summary>
public partial class Program;
