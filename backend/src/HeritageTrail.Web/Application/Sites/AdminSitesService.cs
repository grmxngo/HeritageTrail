using System.Globalization;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Models.Forms;
using HeritageTrail.Web.Models.ViewModels;
using HeritageTrail.Web.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Sites;

public sealed class AdminSitesService(IHeritageTrailDb db, ImageUploadService uploads, AssetCleanup cleanup, PublicationMedia media)
{
    private static readonly EditResult DuplicateSlug =
        EditResult.Invalid(nameof(SiteInput.Name), "A site with this name or address already exists. Choose another name or address.");

    /// <summary>Loads either the main sites or the "other heritage locations", in name order.</summary>
    public async Task<AdminSites> ListAsync(bool associated)
    {
        var sites = await db.Sites.Find(s => s.IsAssociated == associated).SortBy(s => s.Name).ToListAsync();
        var venues = await db.Events.Find(e => e.SiteId != null).Project(e => e.SiteId!).ToListAsync();
        return new AdminSites { Sites = sites, ProgrammeCounts = venues.CountBy(id => id).ToDictionary() };
    }

    /// <summary>Finds one site, or null when it has been deleted.</summary>
    public async Task<HeritageSite?> FindAsync(string id) =>
        await db.Sites.Find(s => s.Id == id).FirstOrDefaultAsync();

    /// <summary>Prepares the add or edit form, or shows a refused form again with what was typed.</summary>
    public async Task<AdminSiteEdit> FormAsync(SiteInput? input = null, bool associated = false)
    {
        var categories = await db.Categories.Find(FilterDefinition<Category>.Empty).ToListAsync();
        input ??= new SiteInput { Category = categories.FirstOrDefault()?.Name ?? "", IsAssociated = associated };
        // Said beside the box before anything is sent: a refused form loses the chosen photographs.
        var id = InputRules.CleanOptional(input.Id);
        var full = input.ShowOnHomepage ? null
            : FullHomepage(await db.Sites.Find(s => s.HomePlace != null && s.Id != id).ToListAsync());
        return new AdminSiteEdit
        {
            HomepageFull = full?.Message,
            Input = input,
            Categories = categories,
            // Keep pending removals visible and checked until a save succeeds.
            Images = SiteInput.SplitList(input.ImagesCsv).Where(InputRules.IsSafeMediaUrl).ToList(),
            IsNew = string.IsNullOrWhiteSpace(input.Id)
        };
    }

    /// <summary>
    /// Finds every problem that can be seen in the form itself, so the editor can correct them in one go.
    /// SaveAsync runs the same checks before it writes anything.
    /// </summary>
    public async Task<List<EditResult>> CheckAsync(SiteInput input)
    {
        var problems = new List<EditResult>();
        var id = InputRules.CleanOptional(input.Id);

        if (input.CountryCode is null || !SiteSearch.Countries.ContainsKey(input.CountryCode))
            problems.Add(EditResult.Invalid(nameof(input.CountryCode), "Choose a country from the list."));
        var category = input.Category?.Trim() ?? "";
        if (!await db.Categories.Find(c => c.Name == category).AnyAsync())
            problems.Add(EditResult.Invalid(nameof(input.Category), "Choose a category."));

        var address = string.IsNullOrWhiteSpace(input.Slug) ? input.Name : input.Slug;
        if (!string.IsNullOrWhiteSpace(address))
        {
            var slug = Slug.Create(address);
            if (await db.Sites.Find(s => s.Slug == slug && s.Id != id).AnyAsync()) problems.Add(DuplicateSlug);
        }

        problems.AddRange(input.ParseHistory(out _, out _));
        if (string.IsNullOrWhiteSpace(input.CulturalBackground))
            problems.Add(EditResult.Invalid(nameof(input.CulturalBackground), "Cultural background is required before publication."));
        // A new site has no saved photographs to fall back on. SaveAsync checks the same rule for an edit.
        if (id is null && SiteInput.SplitList(input.ImagesCsv).Count == 0 && input.Photos?.Any(x => x.Length > 0) != true)
            problems.Add(EditResult.Invalid(nameof(input.Photos), "At least one photograph is required."));

        if (input.ShowOnHomepage && FullHomepage(await db.Sites.Find(s => s.HomePlace != null && s.Id != id).ToListAsync()) is { } full)
            problems.Add(full);

        var latitudeOk = TryParseCoordinate(input.Lat, 90, out var latitude);
        var longitudeOk = TryParseCoordinate(input.Lon, 180, out var longitude);
        if (!latitudeOk)
            problems.Add(EditResult.Invalid(nameof(input.Lat), "Latitude must be a number between -90 and 90."));
        if (!longitudeOk)
            problems.Add(EditResult.Invalid(nameof(input.Lon), "Longitude must be a number between -180 and 180."));
        if (latitudeOk && longitudeOk && latitude is null != longitude is null)
            problems.Add(EditResult.Invalid(latitude is null ? nameof(input.Lat) : nameof(input.Lon), "Enter both latitude and longitude, or leave both empty."));
        return problems;
    }

    // The refusal names the chosen places, because they can be in either of the two admin lists.
    private static EditResult? FullHomepage(List<HeritageSite> others) => others.Count < DomainContracts.HomepagePlaces ? null
        : EditResult.Invalid(nameof(SiteInput.ShowOnHomepage),
            $"The homepage is full: {string.Join(", ", others.OrderBy(s => s.HomePlace).Select(s => s.Name))}. Take one of them off first.");

    /// <summary>Checks the form, stores new photographs, then creates or updates the site.</summary>
    public async Task<EditResult> SaveAsync(SiteInput input)
    {
        var id = InputRules.CleanOptional(input.Id);
        if (id is not null && !ObjectId.TryParse(id, out _)) return EditResult.Missing;
        if ((await CheckAsync(input)).FirstOrDefault() is { } problem) return problem;

        var category = input.Category.Trim();
        var slug = Slug.Create(string.IsNullOrWhiteSpace(input.Slug) ? input.Name : input.Slug);
        if (id is null && string.IsNullOrWhiteSpace(input.Slug)) slug = await db.FreeAddressAsync("sites", slug);
        input.ParseHistory(out var timeline, out var quote);
        TryParseCoordinate(input.Lat, 90, out var latitude);
        TryParseCoordinate(input.Lon, 180, out var longitude);

        var images = SiteInput.SplitList(input.ImagesCsv);
        if (images.Any(image => !InputRules.IsSafeMediaUrl(image)))
            return EditResult.Invalid(nameof(input.ImagesCsv), "One or more image addresses are invalid.");

        // A missing or incomplete hidden field must never remove a photograph. Start with the
        // saved list, apply only explicit removals, then check the revision again at write time.
        HeritageSite? savedSite = null;
        if (id is not null)
        {
            savedSite = await FindAsync(id);
            if (savedSite is null) return EditResult.Missing;
            if (input.Slug != savedSite.Slug)
                return EditResult.Invalid(nameof(input.Slug), "The published address is permanent. Edit the display name instead.");
            if (savedSite.Revision != input.Revision) return EditResult.Conflict;
            images = savedSite.Images.Where(image => !input.RemoveImages.Contains(image)).ToList();
        }
        if (images.Count == 0 && input.Photos?.Any(x => x.Length > 0) != true)
            return EditResult.Invalid(nameof(input.Photos), "At least one photograph is required. Add a replacement before removing the last one.");
        if (!input.UseNewCover && input.CoverImage is { Length: > 0 } requested &&
            !images.Contains(requested) && !input.RemoveImages.Contains(requested))
            return EditResult.Invalid(nameof(input.CoverImage), "Choose a cover from this place’s photographs.");

        foreach (var (field, value, label) in new[]
                 {
                     (nameof(input.Video), input.Video, "film"),
                     (nameof(input.ExplainerVideo), input.ExplainerVideo, "explainer film")
                 })
        {
            if (!string.IsNullOrWhiteSpace(value) && !await media.AvailableAsync(value.Trim(), MediaUse.Film))
                return EditResult.Invalid(field, $"Enter a valid {label} address. Choose a verified catalogue film.");
        }

        foreach (var image in images.Distinct())
            if (!await media.AvailableAsync(image))
                return EditResult.Invalid(nameof(input.Photos), "A photograph or preview is unavailable. Restore storage or remove the broken image.");

        // Validate the entire batch before writing a single object. The store assigns new URLs.
        var files = input.Photos?.Where(p => p.Length > 0).ToList() ?? [];
        if (files.Count != input.NewNotes.Count || input.NewNotes.Any(n => !n.Valid) ||
            input.Notes.Any(n => !n.Valid || savedSite?.Images.Contains(n.Url ?? "") != true) ||
            input.Notes.Select(n => n.Url).Distinct().Count() != input.Notes.Count)
            return EditResult.Invalid(nameof(input.Photos),
                "Each upload needs a description and crop position between 0 and 100. Optional credits and sources need at least two characters. Reselect the files in the same order.");
        var notes = (savedSite?.PhotoNotes ?? []).Where(n => images.Contains(n.Url)).ToDictionary(n => n.Url);
        foreach (var note in input.Notes.Where(n => images.Contains(n.Url!)))
            notes[note.Url!] = note.Attach(note.Url!);

        var savedNow = new List<string>();
        async Task CleanupSavedAsync()
        {
            foreach (var saved in savedNow) await cleanup.DiscardAsync(saved);
        }

        foreach (var photo in files)
        {
            var (url, error) = await uploads.SaveAsync(photo);
            if (url is null)
            {
                await CleanupSavedAsync();
                return EditResult.Invalid(nameof(input.Photos), $"{photo.FileName}: {error}");
            }
            notes[url] = input.NewNotes[savedNow.Count].Attach(url);
            savedNow.Add(url);
        }

        images.AddRange(savedNow);
        if (images.Count == 0 || (input.UseNewCover && savedNow.Count == 0))
        {
            await CleanupSavedAsync();
            return EditResult.Invalid(nameof(input.Photos), "Select a photograph to upload.");
        }
        var selected = input.UseNewCover ? savedNow[0] : input.CoverImage ?? savedSite?.CoverImage;
        var cover = selected is not null && images.Contains(selected) ? selected : images[0];
        var key = id ?? ObjectId.GenerateNewId().ToString();
        // Only creation may upsert. A stale edit must never recreate a deleted document.
        var target = Builders<HeritageSite>.Filter.Eq(item => item.Id, key);
        if (id is not null) target &= EditRevision.Matches<HeritageSite>(input.Revision);
        var update = Builders<HeritageSite>.Update
            .Inc(item => item.Revision, 1)
            .Set(site => site.Name, input.Name.Trim())
            .SetOnInsert(site => site.Slug, slug)
            .Set(site => site.Category, category)
            .Set(site => site.Location, input.Location.Trim())
            .Set(site => site.CountryCode, input.CountryCode)
            .Set(site => site.Region, InputRules.CleanOptional(input.Region))
            .Set(site => site.SearchText, SiteSearch.Text(input.Name, input.Location, input.CountryCode, input.Region))
            .Set(site => site.HistoricalBackground, input.HistoricalBackground.Trim())
            .Set(site => site.ArchitectureSignificance, input.ArchitectureSignificance.Trim())
            .Set(site => site.CulturalBackground, InputRules.CleanOptional(input.CulturalBackground))
            .Set(site => site.Story, InputRules.CleanOptional(input.Story))
            .Set(site => site.Images, images)
            .Set(site => site.PhotoNotes, notes.Values.ToList())
            .Set(site => site.CoverImage, cover)
            .Set(site => site.Facts, SiteInput.SplitLines(input.FactsText))
            .Set(site => site.Video, InputRules.CleanOptional(input.Video))
            .Set(site => site.ExplainerVideo, InputRules.CleanOptional(input.ExplainerVideo))
            .Set(site => site.IsAssociated, input.IsAssociated)
            .Set(site => site.Timeline, timeline)
            .Set(site => site.Quote, quote)
            .Set(site => site.GuideName, InputRules.CleanOptional(input.GuideName))
            .Set(site => site.Lat, latitude)
            .Set(site => site.Lon, longitude)
            .SetOnInsert(site => site.CreatedAt, DateTime.UtcNow);

        EditResult result;
        try
        {
            result = await db.CatalogueWriteAsync(async session =>
            {
                if (id is null && await db.AddressRetiredAsync(session, "/sites/" + slug))
                    return EditResult.Invalid(nameof(input.Slug), "This address was retired. Choose a new address.");
                var selectedCategory = await db.Categories.Find(session, c => c.Name == category).FirstOrDefaultAsync();
                if (selectedCategory is null)
                    return EditResult.Invalid(nameof(input.Category), "Choose an existing category.");
                // A site keeps its position. A newly chosen one takes the first free position.
                int? place = null;
                if (input.ShowOnHomepage)
                {
                    var chosen = await db.Sites.Find(session, s => s.HomePlace != null).ToListAsync();
                    var others = chosen.Where(s => s.Id != id).ToList();
                    if (FullHomepage(others) is { } full) return full;
                    place = chosen.Find(s => s.Id == id)?.HomePlace ??
                        Enumerable.Range(1, DomainContracts.HomepagePlaces).First(n => others.TrueForAll(s => s.HomePlace != n));
                }
                var links = new[] { InputRules.CleanOptional(input.Video), InputRules.CleanOptional(input.ExplainerVideo) };
                foreach (var link in links.Concat(id is null ? images.Except(savedNow) : []))
                    if (!await cleanup.CanAttachAsync(session, link))
                        return EditResult.Error("This upload is no longer available. Choose another file.");

                var previous = await db.Sites.FindOneAndUpdateAsync(session,
                    target, update.Set(s => s.CategoryId, selectedCategory.Id).Set(s => s.HomePlace, place), new FindOneAndUpdateOptions<HeritageSite> { IsUpsert = id is null });
                if (id is not null && previous is null)
                    return await db.Sites.Find(session, item => item.Id == id).AnyAsync()
                        ? EditResult.Conflict : EditResult.Missing;
                foreach (var url in savedNow) await cleanup.PublishAsync(session, url);
                if (previous is not null)
                    foreach (var url in Assets(previous).Except(images.Cast<string?>().Concat(links)))
                        await cleanup.RetireAsync(session, url);
                return EditResult.Saved;
            });
        }
        catch (MongoException ex) when (MongoErrors.IsDuplicateKey(ex))
        {
            result = DuplicateSlug;
        }
        if (result.Outcome != Outcome.Success) await CleanupSavedAsync();
        else await cleanup.DrainAsync();
        return result;
    }

    // Every file that belongs to a site, for cleaning up after a change or a deletion.
    private static IEnumerable<string?> Assets(HeritageSite site) =>
        site.Images.Cast<string?>().Append(site.Video).Append(site.ExplainerVideo).Distinct();

    /// <summary>Deletes a site. The result also says which of the two lists it was in, so the admin returns there.</summary>
    public async Task<(bool Associated, EditResult Result)> DeleteAsync(string id, long? version)
    {
        var result = await db.CatalogueWriteAsync(async session =>
        {
            var site = await db.Sites.Find(session, s => s.Id == id).FirstOrDefaultAsync();
            if (site is null) return (false, EditResult.Missing);
            if (await db.Events.Find(session, e => e.SiteId == id).AnyAsync())
                return (site.IsAssociated, EditResult.Error($"Cannot delete \"{site.Name}\" — programmes still take place at this site."));

            var sending = DateTime.UtcNow - InvitationService.SendWindow;
            if (await db.Invitations.Find(session, i => i.SiteId == id && i.Status == DomainContracts.MailUnconfirmed && i.SentAt > sending).AnyAsync())
                return (site.IsAssociated, EditResult.Error("An invitation to this place is still being sent. Try again in ten minutes."));
            if (site.Version != version) return (site.IsAssociated, EditResult.Error("Cannot delete a changed site. Review the latest version."));
            await db.Sites.DeleteOneAsync(session, s => s.Id == id);
            await db.RetireAddressAsync(session, "/sites/" + site.Slug);
            await db.Gallery.UpdateManyAsync(session, g => g.RefType == "site" && g.RefId == id,
                Builders<GalleryItem>.Update.Unset(g => g.RefId));
            await db.Stories.UpdateManyAsync(session, s => s.SiteId == id,
                Builders<Story>.Update.Unset(s => s.SiteId));
            await db.Invitations.DeleteManyAsync(session, i => i.SiteId == id);
            foreach (var url in Assets(site)) await cleanup.RetireAsync(session, url);
            return (site.IsAssociated, EditResult.Notice(site.IsAssociated ? "Location deleted." : "Site deleted."));
        });
        await cleanup.DrainAsync();
        return result;
    }

    /// <summary>Reads an optional coordinate; empty text is accepted as "not given".</summary>
    private static bool TryParseCoordinate(string? text, double limit, out double? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) return false;
        if (!double.IsFinite(number) || Math.Abs(number) > limit) return false;
        value = number;
        return true;
    }
}
