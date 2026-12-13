using System.Threading.RateLimiting;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Accounts;
using HeritageTrail.Web.Application.Authentication;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Contact;
using HeritageTrail.Web.Application.Content;
using HeritageTrail.Web.Application.Events;
using HeritageTrail.Web.Application.Sites;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Hosting.Mvc;
using HeritageTrail.Web.Infrastructure.Persistence;
using HeritageTrail.Web.Presentation.Branding;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace HeritageTrail.Web.Hosting;

/// <summary>
/// Registers application services, MongoDB, auth, email, asset storage, rate limiting, and Swagger.
/// </summary>
public static class ServiceRegistration
{
    /// <summary>Adds HeritageTrail's own services and the framework services they rely on.</summary>
    public static void AddHeritageTrail(this WebApplicationBuilder builder, EnvironmentConfig envConfig)
    {
        // ---- Configuration and cross-cutting services -----------------------------------------------------------------
        builder.Services.AddSingleton(envConfig);

        // Data Protection encrypts the sign-in cookie and the anti-forgery tokens. Keys are saved to the data root
        // so members stay signed in after a restart (in a container, the folder must be a volume shared by replicas).
        builder.Services.AddDataProtection()
            .SetApplicationName("HeritageTrail")
            .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(WorkspacePaths.DataRoot, "keys", envConfig.Database)));

        builder.Services.AddSingleton<EnvironmentInfo>();
        builder.Services.AddSingleton<TokenProvider>();

        // ---- Database: one MongoContext for the whole application; services depend on the interface ---------------
        builder.Services.AddSingleton<MongoContext>();
        builder.Services.AddSingleton<IHeritageTrailDb>(sp => sp.GetRequiredService<MongoContext>());

        // ---- Authentication: account creation and sign-in checks ---------------------------------------------------------------
        builder.Services.AddSingleton<AuthService>();

        builder.Services.AddIntegrations(builder.Configuration, envConfig);

        // ---- MVC (API controllers + Razor views for the admin console) and CORS --------------------------------------
        builder.Services.AddControllersWithViews();

        // One-time messages between two requests ("Site created.") travel in a cookie of our own provider, which
        // — unlike the default one — sets no cookie on responses that carry no message. Must come after MVC,
        // whose default registration it replaces.
        builder.Services.AddSingleton<ITempDataProvider, FlashCookieTempDataProvider>();
        builder.Services.AddCors();

        // ---- Application services (one per request) ---------------------------------------------------------------------
        builder.Services.AddScoped<SitesService>();
        builder.Services.AddScoped<EventsService>();
        builder.Services.AddScoped<AccountService>();
        builder.Services.AddScoped<ContactService>();
        builder.Services.AddScoped<ContentService>();

        // ---- Swagger: interactive API documentation at /swagger while developing (not available in Production) ----------
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new() { Title = "HeritageTrail API", Version = "v1", Description = "REST API for the HeritageTrail heritage sites platform." });
        });

        // ---- Rate limiting: strict 100/min on API mutations/auth, generous 600/min on SSR GET reads -----------------
        // Pages and static files are not limited. API rejections always return a valid JSON error payload so
        // fetch() clients never crash on an empty 429 body.
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (ctx, cancellationToken) =>
            {
                ctx.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                if (ctx.HttpContext.Request.Path.StartsWithSegments("/api"))
                {
                    ctx.HttpContext.Response.ContentType = "application/json";
                    await ctx.HttpContext.Response.WriteAsJsonAsync(
                        new { error = "Too many requests. Please try again shortly." },
                        cancellationToken);
                }
            };
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                if (!context.Request.Path.StartsWithSegments("/api"))
                    return RateLimitPartition.GetNoLimiter("non-api");

                var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                var isRead = HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method);
                return RateLimitPartition.GetFixedWindowLimiter(
                    isRead ? $"api-read:{ip}" : $"api-write:{ip}",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = isRead ? 600 : 100,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    });
            });
        });

        // ---- Cookie authentication -------------------------------------------------------------------------------------
        // The member's identity lives in an encrypted, HttpOnly cookie named "ht.semester.auth". HttpOnly means page
        // scripts cannot read it; SameSite=Lax means other sites cannot send it with their forms.
        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = DomainContracts.AuthCookieName;
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                // "Secure" is switched on only when the public site is served over https, so local http demos still work.
                options.Cookie.SecurePolicy = envConfig.PublicSiteUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                    ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;

                // A signed-in member stays signed in for 14 days; every visit moves the expiry forward.
                options.ExpireTimeSpan = TimeSpan.FromDays(14);
                options.SlidingExpiration = true;

                // Where to send a browser that asks for a protected page without being signed in.
                options.LoginPath = "/auth/login";
                options.AccessDeniedPath = "/auth/login";

                // The public website calls the API with fetch(). For those calls a redirect to an HTML login page
                // is useless, so /api requests receive JSON status codes instead; pages still get the redirect.
                options.Events.OnRedirectToLogin = ctx =>
                {
                    if (ctx.Request.Path.StartsWithSegments("/api"))
                    {
                        ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        ctx.Response.ContentType = "application/json";
                        return ctx.Response.WriteAsJsonAsync(new { error = "Sign in required." });
                    }
                    ctx.Response.Redirect(ctx.RedirectUri);
                    return Task.CompletedTask;
                };
                options.Events.OnRedirectToAccessDenied = ctx =>
                {
                    if (ctx.Request.Path.StartsWithSegments("/api"))
                    {
                        ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                        ctx.Response.ContentType = "application/json";
                        return ctx.Response.WriteAsJsonAsync(new { error = "You do not have permission to do this." });
                    }
                    ctx.Response.Redirect(ctx.RedirectUri);
                    return Task.CompletedTask;
                };
            });
        builder.Services.AddAuthorization();
    }
}
