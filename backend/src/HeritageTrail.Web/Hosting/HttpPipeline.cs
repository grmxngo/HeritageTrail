using HeritageTrail.Web.Configuration;
using Microsoft.Extensions.FileProviders;
using Serilog;
using Serilog.Events;

namespace HeritageTrail.Web.Hosting;

/// <summary>
/// Configures the ASP.NET Core HTTP middleware pipeline in execution order.
/// </summary>
public static class HttpPipeline
{
    /// <summary>Registers middleware before route mapping.</summary>
    public static void UseHeritageTrail(this WebApplication app, EnvironmentConfig envConfig)
    {
        // Only the production gateway can supply a visitor address. Local requests use the socket peer.
        if (app.Configuration["HT_TRUSTED_PROXY"] is { Length: > 0 } address)
        {
            var options = new ForwardedHeadersOptions
            {
                ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor,
                ForwardLimit = 1
            };
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
            options.KnownProxies.Add(System.Net.IPAddress.Parse(address));
            app.UseForwardedHeaders(options);
        }

        // TLS can terminate at the proxy. Protect session, form and flash cookies alike.
        var publicHttps = envConfig.PublicSiteUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        if (publicHttps) app.UseCookiePolicy(new CookiePolicyOptions { Secure = CookieSecurePolicy.Always });

        // Security headers and origin check on state-changing /api requests.
        app.Use(async (context, next) =>
        {
            context.Response.Headers.XContentTypeOptions = "nosniff";
            context.Response.Headers.XFrameOptions = "DENY";
            context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";

            var request = context.Request;
            var changesState = !HttpMethods.IsGet(request.Method)
                && !HttpMethods.IsHead(request.Method)
                && !HttpMethods.IsOptions(request.Method);
            if (request.Path.StartsWithSegments("/api") && changesState)
            {
                var origin = request.Headers.Origin.ToString();
                var directOrigin = !publicHttps && origin == $"{request.Scheme}://{request.Host}";
                var foreignOrigin = origin.Length > 0 && !directOrigin
                    && !origin.Equals(envConfig.PublicSiteUrl, StringComparison.OrdinalIgnoreCase);
                var crossSiteWithoutOrigin = origin.Length == 0 && request.Headers["Sec-Fetch-Site"] == "cross-site";
                if (foreignOrigin || crossSiteWithoutOrigin)
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    await context.Response.WriteAsJsonAsync(new { error = "Request origin is not allowed." });
                    return;
                }
            }
            await next();
        });

        // 2. Last-resort error handling. Visitors never see a stack trace: API callers get a JSON message,
        //    everyone else is sent to /error/500. The real exception goes to the log through Serilog.
        app.UseExceptionHandler(errorApp =>
        {
            errorApp.Run(async context =>
            {
                if (context.Request.Path.StartsWithSegments("/api"))
                {
                    context.Response.StatusCode = 500;
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsJsonAsync(new { error = "An unexpected error occurred. Please try again." });
                }
                else
                {
                    context.Response.Redirect("/error/500");
                }
            });
        });

        // The project copies shared/brand to the build output for local runs and tests.
        // A published app already serves that folder through wwwroot.
        var brandPath = Path.Combine(AppContext.BaseDirectory, "wwwroot", "brand");
        if (AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar) != app.Environment.ContentRootPath)
        {
            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = new PhysicalFileProvider(brandPath),
                RequestPath = "/brand"
            });
        }

        // Only the UI assets are local. Catalogue photos and films come from object storage.
        app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "no-cache"
        });

        // 4. Friendly pages for plain HTTP errors: a 404 for a page is re-executed at /error/404, where
        //    ErrorController renders the error view. Re-execution only runs the middleware that comes after this
        //    one, so it has to sit BEFORE routing for /error/{code} to be matched at all. API responses are
        //    excluded: they keep their raw status codes so the website's code can react to them.
        app.UseWhen(ctx => !ctx.Request.Path.StartsWithSegments("/api"),
            branch => branch.UseStatusCodePagesWithReExecute("/error/{0}"));

        // 5. Routing decides which endpoint matches the request (nothing executes yet).
        app.UseRouting();

        // 6. Rate limiting (registered in ServiceRegistration) rejects excess API calls with 429.
        app.UseRateLimiter();

        // 7. CORS adds the headers that let the public website's browser code read API responses.
        app.UseCors(b => b.WithOrigins(envConfig.PublicSiteUrl)
                         .AllowAnyHeader()
                         .AllowAnyMethod()
                         .AllowCredentials());

        // 8. One compact log line per finished request.
        // A visitor who leaves before a picture has arrived is not a fault of the server.
        app.UseSerilogRequestLogging(options => options.GetLevel = (context, _, error) =>
            error is OperationCanceledException && context.RequestAborted.IsCancellationRequested ? LogEventLevel.Debug
            : error is not null || context.Response.StatusCode > 499 ? LogEventLevel.Error : LogEventLevel.Information);

        // 9. Authentication reads the sign-in cookie and fills User; authorization enforces [Authorize].
        app.UseAuthentication();
        app.UseAuthorization();
    }
}
