using System.Globalization;
using System.Security.Claims;
using MongoDB.Driver;
using System.Threading.RateLimiting;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Accounts;
using HeritageTrail.Web.Application.Authentication;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Contact;
using HeritageTrail.Web.Application.Content;
using HeritageTrail.Web.Application.Events;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Application.Sites;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Hosting.Authentication;
using HeritageTrail.Web.Hosting.Mvc;
using HeritageTrail.Web.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace HeritageTrail.Web.Hosting;

/// <summary>
/// Registers application services, MongoDB, auth, email, asset storage, and rate limiting.
/// </summary>
public static class ServiceRegistration
{
    /// <summary>Adds HeritageTrail's own services and the framework services they rely on.</summary>
    public static void AddHeritageTrail(this WebApplicationBuilder builder, EnvironmentConfig envConfig)
    {
        // ---- Configuration and cross-cutting services -----------------------------------------------------------------
        builder.Services.AddSingleton(envConfig);
        builder.Services.AddSingleton(TimeProvider.System);

        // Data Protection encrypts the sign-in cookie and the anti-forgery tokens. Keys are saved to the data root
        // so members stay signed in after a restart (in a container, the folder must be a volume shared by replicas).
        builder.Services.AddDataProtection()
            .SetApplicationName("HeritageTrail")
            .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(WorkspacePaths.DataRoot, "keys", envConfig.Database)));

        // ---- Database: one MongoContext for the whole application; services depend on the interface ---------------
        builder.Services.AddSingleton<MongoContext>();
        builder.Services.AddSingleton<IHeritageTrailDb>(sp => sp.GetRequiredService<MongoContext>());

        // ---- Authentication: account creation and sign-in checks ---------------------------------------------------------------
        builder.Services.AddSingleton<AuthService>();
        builder.Services.AddSingleton<PasswordService>();
        builder.Services.AddSingleton(new LoginThrottle(TimeProvider.System));

        builder.Services.AddIntegrations(builder.Configuration, envConfig.Storage);

        // ---- MVC (API controllers + Razor views for the admin console) and CORS --------------------------------------
        builder.Services.AddControllersWithViews();

        // One-time messages between two requests ("Site created.") travel in a cookie of our own provider, which
        // — unlike the default one — sets no cookie on responses that carry no message. Must come after MVC,
        // whose default registration it replaces.
        builder.Services.AddSingleton<ITempDataProvider, FlashCookieTempDataProvider>();
        builder.Services.AddCors();

        // ---- Application services (one per request) ---------------------------------------------------------------------
        builder.Services.AddScoped<AccountService>();
        builder.Services.AddScoped<ContactService>();
        builder.Services.AddScoped<ContentService>();
        builder.Services.AddScoped<EventsService>();
        builder.Services.AddScoped<ProgrammeOperations>();
        builder.Services.AddScoped<SitesService>();
        builder.Services.AddScoped<InvitationService>();
        builder.Services.AddScoped<AdminAboutService>();
        builder.Services.AddScoped<AdminCategoriesService>();
        builder.Services.AddScoped<AdminContactService>();
        builder.Services.AddScoped<AdminDashboardService>();
        builder.Services.AddScoped<AdminEventsService>();
        builder.Services.AddScoped<AdminGalleryService>();
        builder.Services.AddScoped<AdminMembersService>();
        builder.Services.AddScoped<AdminQueriesService>();
        builder.Services.AddScoped<AdminSitesService>();

        // ---- Rate limiting: strict 100/min on API mutations/auth, generous 600/min on SSR GET reads -----------------
        // Pages and static files are not limited. API rejections always return a valid JSON error payload so
        // fetch() clients never crash on an empty 429 body.
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (ctx, cancellationToken) =>
            {
                var response = ctx.HttpContext.Response;
                response.Headers.CacheControl = "no-store";
                if (ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait))
                    response.Headers.RetryAfter = Math.Max(1, Math.Ceiling(wait.TotalSeconds))
                        .ToString(CultureInfo.InvariantCulture);
                await response.WriteAsJsonAsync(
                    new { error = "Too many requests. Please try again shortly." }, cancellationToken);
            };
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                if (!context.Request.Path.StartsWithSegments("/api"))
                    return RateLimitPartition.GetNoLimiter("non-api");

                // Count IPv4 and mapped IPv4 as one peer. Never trust a caller-supplied address.
                var peer = context.Connection.RemoteIpAddress;
                var ip = peer?.IsIPv4MappedToIPv6 == true ? peer.MapToIPv4().ToString() : peer?.ToString() ?? "unknown";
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
        // The member's identity lives in an encrypted, HttpOnly cookie named "heritagetrail.auth". HttpOnly means page
        // scripts cannot read it; SameSite=Lax means other sites cannot send it with their forms.
        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = DomainContracts.AuthCookieName;
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;

                // A signed-in member stays signed in for 14 days; every visit moves the expiry forward.
                options.ExpireTimeSpan = TimeSpan.FromDays(14);
                options.SlidingExpiration = true;

                // A new password, a changed role or a lock ends the sessions that are open elsewhere.
                options.Events.OnValidatePrincipal = MemberSession.ValidateAsync;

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
                    // After login the browser returns to the page it asked for. A form that was sent too late cannot be sent
                    // again, so that leads to the start of its section.
                    var asked = HttpMethods.IsGet(ctx.Request.Method) ? ctx.Request.Path + ctx.Request.QueryString
                        : ctx.Request.Path.StartsWithSegments("/coordinator") ? "/coordinator" : "/admin";
                    ctx.Response.Redirect(OnWebsite(ctx.Request, "/login?next=" + Uri.EscapeDataString(asked)));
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
                    var home = ctx.HttpContext.User.IsInRole(DomainContracts.CoordinatorRole) ? "/coordinator" : "/account";
                    ctx.Response.Redirect(OnWebsite(ctx.Request, home));
                    return Task.CompletedTask;
                };
            });
        builder.Services.AddAuthorization();

        // Behind the web proxy an address on this site is enough. It also keeps the internal Docker hostname private.
        string OnWebsite(HttpRequest request, string path) =>
            request.Headers.ContainsKey("X-Forwarded-Host") ? path : envConfig.PublicSiteUrl + path;
    }
}
