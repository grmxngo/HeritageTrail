using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Infrastructure.Persistence;

namespace HeritageTrail.Web.Hosting;

/// <summary>
/// Maps the routes that are not declared on controllers with attributes (Program.cs, step 4).
/// Controllers map their own routes with [HttpGet]/[HttpPost].
/// </summary>
public static class RouteRegistration
{
    /// <summary>Adds health, public-site redirects and default routes.</summary>
    public static void MapHeritageTrail(this WebApplication app, EnvironmentConfig envConfig)
    {
        app.MapMethods("/images/{**file}", ["GET", "HEAD"], CatalogueMedia.ServeAsync);
        app.MapMethods("/videos/{**file}", ["GET", "HEAD"], CatalogueMedia.ServeAsync);

        app.MapGet("/healthz", (MongoContext db) =>
        {
            var healthy = db.Ping();
            return Results.Json(new
            {
                status = healthy ? "ok" : "degraded",
                environment = app.Environment.EnvironmentName,
                database = db.DatabaseName
            }, statusCode: healthy ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
        });

        // Friendly addresses on the backend host that lead to the matching public page. The public website is a
        // separate application, so "/" and the page names here simply redirect to it.
        var publicSite = envConfig.PublicSiteUrl;
        app.MapGet("/", () => Results.Redirect(publicSite));
        app.MapGet("/heritage-sites", () => Results.Redirect($"{publicSite}/sites"));
        app.MapGet("/heritage-sites/{slug}", (string slug) => Results.Redirect($"{publicSite}/sites/{slug}"));
        app.MapGet("/explore", () => Results.Redirect($"{publicSite}/explore"));
        app.MapGet("/events", () => Results.Redirect($"{publicSite}/events"));
        app.MapGet("/events/{slug}", (string slug) => Results.Redirect($"{publicSite}/events/{slug}"));
        app.MapGet("/stories", () => Results.Redirect($"{publicSite}/stories"));
        app.MapGet("/stories/{id}", (string id) => Results.Redirect($"{publicSite}/stories/{id}"));
        app.MapGet("/about", () => Results.Redirect($"{publicSite}/about"));
        app.MapGet("/about/{slug}", (string slug) => Results.Redirect($"{publicSite}/about/{slug}"));
        app.MapGet("/gallery", () => Results.Redirect($"{publicSite}/gallery"));
        app.MapGet("/contact", () => Results.Redirect($"{publicSite}/contact"));
        app.MapGet("/account", () => Results.Redirect($"{publicSite}/account"));
        app.MapGet("/auth/register", () => Results.Redirect($"{publicSite}/register"));

        // Conventional MVC route: /{controller}/{action}/{id} → for example /error/404.
        app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");
    }
}
