using HeritageTrail.Web.Configuration;
using Microsoft.Extensions.FileProviders;
using Serilog;

namespace HeritageTrail.Web.Hosting;

/// <summary>
/// Configures the ASP.NET Core HTTP middleware pipeline in execution order.
/// </summary>
public static class HttpPipeline
{
    /// <summary>Registers middleware before route mapping.</summary>
    public static void UseHeritageTrail(this WebApplication app, EnvironmentConfig envConfig)
    {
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
                var sameOrigin = $"{request.Scheme}://{request.Host}";
                var foreignOrigin = origin.Length > 0 && origin != sameOrigin && !envConfig.CorsOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase);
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

        // 3b. The media library shipped with the application (site photographs, films, admin styles).
        //     Images and films may be cached for a day by browsers and proxies; styles and scripts are always
        //     revalidated so an update is picked up immediately.
        app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = ctx =>
            {
                var path = ctx.Context.Request.Path.Value ?? "";
                if (path.StartsWith("/images/") || path.StartsWith("/videos/"))
                    ctx.Context.Response.Headers.CacheControl = "public, max-age=86400";
                else if (path.StartsWith("/css/") || path.StartsWith("/js/"))
                    ctx.Context.Response.Headers.CacheControl = "no-cache";
            }
        });

        if (envConfig.Storage.Provider == "local")
        {
            var uploads = Directory.CreateDirectory(Path.Combine(WorkspacePaths.DataRoot, envConfig.Uploads));
            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = new PhysicalFileProvider(uploads.FullName),
                RequestPath = "/uploads"
            });
        }

        // 4. Friendly pages for plain HTTP errors: a 404 for a page is re-executed at /error/404, where
        //    ErrorController renders the error view. Re-execution only runs the middleware that comes after this
        //    one, so it has to sit BEFORE routing for /error/{code} to be matched at all. API responses are
        //    excluded: they keep their raw status codes so the website's code can react to them.
        app.UseWhen(ctx => !ctx.Request.Path.StartsWithSegments("/api"),
            branch => branch.UseStatusCodePagesWithReExecute("/error/{0}"));

        // 5. Routing decides which endpoint matches the request (nothing executes yet).
        app.UseRouting();

        // 6. Swagger UI and its JSON document, outside Production only.
        if (!app.Environment.IsProduction())
        {
            app.UseSwagger();
            app.UseSwaggerUI(options =>
            {
                options.SwaggerEndpoint("/swagger/v1/swagger.json", "HeritageTrail API v1");
                options.RoutePrefix = "swagger";
            });
        }

        // 7. Rate limiting (registered in ServiceRegistration) rejects excess API calls with 429.
        app.UseRateLimiter();

        // 8. CORS adds the headers that let the public website's browser code read API responses.
        app.UseCors(b => b.WithOrigins(envConfig.CorsOrigins)
                         .AllowAnyHeader()
                         .AllowAnyMethod()
                         .AllowCredentials());

        // 9. One compact log line per finished request.
        app.UseSerilogRequestLogging();

        // 10. Authentication reads the sign-in cookie and fills User; authorization enforces [Authorize].
        app.UseAuthentication();
        app.UseAuthorization();
    }
}
