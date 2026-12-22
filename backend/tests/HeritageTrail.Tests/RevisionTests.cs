using System.Net;
using HeritageTrail.Web.Models;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class RevisionTests(TestAppFactory factory) : IntegrationTest(factory)
{
    [Theory]
    [InlineData("sites", "Input.Id")]
    [InlineData("events", "Input.Id")]
    [InlineData("sites", "Input.TimelineText")]
    [InlineData("sites", "Input.IsAssociated")]
    [InlineData("sites", "Input.Region")]
    [InlineData("events", "Input.ItineraryText")]
    [InlineData("events", "Input.SiteId")]
    public async Task Save_MissingFormField_PreservesExistingContent(string section, string omitted)
    {
        var slug = "partial-" + Guid.NewGuid().ToString("N");
        var site = new HeritageSite
        {
            Slug = slug, Name = "Original", Category = "Temples", IsAssociated = true,
            Timeline = [new TimelinePoint { Year = "1400", Text = "Built" }]
        };
        var ev = new Event { Slug = slug, Title = "Original", SiteId = site.Id, Itinerary = ["Meet at gate"] };
        var id = section == "sites" ? site.Id : ev.Id;
        var route = "/admin/" + section;
        try
        {
            await _db.Sites.InsertOneAsync(site);
            if (section == "events") await _db.Events.InsertOneAsync(ev);
            await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
            var token = await Http.TokenAsync(_client, $"{route}/{id}/edit");
            var form = section == "sites" ? SiteForm(token, "My draft", slug, "York") : new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token, ["Input.Slug"] = slug, ["Input.SiteId"] = site.Id,
                ["Input.Description"] = "Tour of the gates", ["Input.Venue"] = "Gate", ["Input.GuideName"] = "",
                ["Input.ItineraryText"] = "Meet at the gate", ["Input.MeetingTime"] = "",
                ["Input.Title"] = "My draft", ["Input.Type"] = "walk", ["Input.TimeZone"] = "UTC",
                ["Input.StartDate"] = "2030-03-02T11:00", ["Input.EndDate"] = "2030-03-02T12:00"
            };
            if (section == "sites")
            {
                form["Input.IsAssociated"] = "true";
                form["Input.TimelineText"] = "1400 | Built";
            }
            else form["Input.ItineraryText"] = "Meet at gate";
            form["Input.Id"] = id;
            form["Input.Revision"] = "0";
            if (omitted == "Input.Id") form["Input.Slug"] = slug + "-copy";
            Assert.True(form.Remove(omitted));
            using var response = await _client.PostAsync(route, new FormUrlEncodedContent(form));
            var saved = await _db.Sites.Find(s => s.Id == site.Id).SingleAsync();
            Assert.True(saved.IsAssociated);
            Assert.Equal("Built", Assert.Single(saved.Timeline).Text);
            Assert.Equal(0, saved.Revision);
            if (section == "events")
            {
                var stored = await _db.Events.Find(e => e.Id == id).SingleAsync();
                Assert.Equal(site.Id, stored.SiteId);
                Assert.Equal("Meet at gate", Assert.Single(stored.Itinerary));
                Assert.Equal(0, stored.Revision);
            }
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var html = await response.BodyAsync();
            Assert.Contains("My draft", html);
            Assert.Contains(omitted == "Input.Id" ? "no record ID" : "incomplete", html);
            Assert.False(await _db.Events.Find(e => e.Slug == slug + "-copy").AnyAsync());
            Assert.False(await _db.Sites.Find(s => s.Slug == slug + "-copy").AnyAsync());
        }
        finally
        {
            await _db.Events.DeleteOneAsync(x => x.Id == ev.Id);
            await _db.Sites.DeleteOneAsync(x => x.Id == site.Id);
        }
    }

    [Fact]
    public async Task Save_ConcurrentEdits_AllowsOneWriter()
    {
        var site = new HeritageSite { Name = "Original", Slug = "race-" + Guid.NewGuid().ToString("N"), Category = "Temples", Images = ["/images/sites/petra/img0.jpg"] };
        try
        {
            await _db.Sites.InsertOneAsync(site);
            await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
            var token = await Http.TokenAsync(_client, $"/admin/sites/{site.Id}/edit");
            async Task<(string Name, HttpStatusCode Status)> Save(string name)
            {
                var form = SiteForm(token, name, site.Slug, name);
                form["Input.Id"] = site.Id;
                form["Input.Revision"] = "0";
                using var response = await _client.PostAsync("/admin/sites", new FormUrlEncodedContent(form));
                if (response.StatusCode == HttpStatusCode.Conflict) Assert.Contains(name, await response.BodyAsync());
                return (name, response.StatusCode);
            }
            var results = await Task.WhenAll(Save("First"), Save("Second"));
            var winner = Assert.Single(results, r => r.Status == HttpStatusCode.Redirect);
            Assert.Single(results, r => r.Status == HttpStatusCode.Conflict);
            var saved = await _db.Sites.Find(s => s.Id == site.Id).SingleAsync();
            Assert.Equal(1, saved.Revision);
            Assert.Equal(winner.Name, saved.Name);
            Assert.Equal(winner.Name, saved.Location);
        }
        finally { await _db.Sites.DeleteOneAsync(x => x.Id == site.Id); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Save_StaleForm_ProtectsNewerMediaAndRecord(bool site)
    {
        // Start with legacy data. The first revision must work without a database migration.
        var slug = "revision-" + Guid.NewGuid().ToString("N");
        const string photo = "/images/sites/petra/img0.jpg";
        var place = new HeritageSite { Slug = slug, Name = "Old", Category = "Temples", Images = [photo] };
        var programme = new Event { Slug = slug, Title = "Old", PosterUrl = photo };
        var id = site ? place.Id : programme.Id;
        var section = site ? "sites" : "events";
        var route = "/admin/" + section;
        var detail = "/api/v1/" + section + "/" + slug;
        var edit = $"{route}/{id}/edit";
        if (site) await _db.Sites.InsertOneAsync(place);
        else await _db.Events.InsertOneAsync(programme);
        try
        {
            await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
            var token = await Http.TokenAsync(_client, edit);
            var fields = site ? SiteForm(token, "First save", slug, "York") : new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token, ["Input.Slug"] = slug,
                ["Input.Description"] = "Tour of the gates", ["Input.Venue"] = "Gate", ["Input.GuideName"] = "",
                ["Input.ItineraryText"] = "Meet at the gate", ["Input.MeetingTime"] = "",
                ["Input.SiteId"] = "", ["Input.Title"] = "First save", ["Input.Type"] = "walk", ["Input.TimeZone"] = "UTC",
                ["Input.StartDate"] = "2030-03-02T11:00", ["Input.EndDate"] = "2030-03-02T12:00"
            };
            fields["Input.Id"] = id;
            fields["Input.Revision"] = "0";
            using var first = await _client.PostAsync(route, new FormUrlEncodedContent(fields));
            Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
            var published = await _client.GetStringAsync(detail);
            Assert.Contains("First save", published);
            // A missing browser copy of an image URL is never consent to delete an attachment.
            Assert.Contains(photo, published);

            // A stale form with an upload must leave neither a lost edit nor a new orphaned object.
            var keys = _factory.Assets.Objects.Keys.Order().ToArray();
            fields[site ? "Input.Name" : "Input.Title"] = "Second draft";
            using var body = new MultipartFormDataContent();
            foreach (var (key, value) in fields) body.Add(new StringContent(value), key);
            body.Add(new ByteArrayContent(PixelPng), site ? "Input.Photos" : "Input.Poster", "draft.png");
            using var stale = await _client.PostAsync(route, body);
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
            Assert.Contains("Second draft", await stale.BodyAsync());
            Assert.Equal(published, await _client.GetStringAsync(detail));
            Assert.Equal(keys, _factory.Assets.Objects.Keys.Order());

            // Neither a missing revision nor a stale list's delete can bypass the edit check.
            fields.Remove("Input.Revision");
            Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsync(route, new FormUrlEncodedContent(fields))).StatusCode);
            fields["revision"] = "0";
            await _client.PostAsync($"{route}/{id}/delete", new FormUrlEncodedContent(fields));
            Assert.Equal(published, await _client.GetStringAsync(detail));
            var form = await _client.GetStringAsync(edit);
            Assert.Matches("name=\"Input.Revision\"[^>]*value=\"1\"", form);
        }
        finally
        {
            if (site) await _db.Sites.DeleteOneAsync(x => x.Id == id);
            else await _db.Events.DeleteOneAsync(x => x.Id == id);
        }
    }
}
