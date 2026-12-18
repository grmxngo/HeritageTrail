using System.Net;
using System.Text;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Sites;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Controllers.Api;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using System.Security.Claims;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class InvitationTests(TestAppFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task Invitation_records_acceptance_and_includes_the_site_link()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var email = UniqueEmail("friend");
        var response = await _client.PostAsync("/api/v1/sites/angkor-wat/invite",
            new StringContent($"{{\"email\":\"{email}\"}}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(DomainContracts.MailAccepted, await response.Content.ReadAsStringAsync());
        var invitation = await _db.Invitations.Find(item => item.ToEmail == email).FirstOrDefaultAsync();
        Assert.NotNull(invitation);
        Assert.Equal(DomainContracts.MailAccepted, invitation.Status);
        var sent = Assert.Single(_factory.Mail.Messages, m => m.To == email);
        Assert.Contains("http://127.0.0.1:3200/sites/angkor-wat", sent.Body);
    }

    [Fact]
    public async Task Invite_InvalidEmail_IsNotRecorded()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var before = await _db.Invitations.CountDocumentsAsync(FilterDefinition<Invitation>.Empty);

        var resp = await _client.PostAsync("/api/v1/sites/angkor-wat/invite",
            new StringContent("{\"email\":\"not-an-email\"}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);

        var after = await _db.Invitations.CountDocumentsAsync(FilterDefinition<Invitation>.Empty);
        Assert.Equal(before, after);
    }

    private sealed class FailingEmailSender : IEmailSender
    {
        public Task<string> SendAsync(string to, string subject, string body) =>
            throw new IOException("Simulated email provider outage");
    }

    [Fact]
    public async Task MailFailureReturns503AndRecordsStatus()
    {
        var member = await _db.Users.Find(u => u.Email == TestAppFactory.MemberEmail).SingleAsync();
        var env = _factory.Services.GetRequiredService<EnvironmentConfig>();
        var service = new SitesService(_db, new FailingEmailSender(), env, NullLogger<SitesService>.Instance);
        var controller = new SitesApiController(service)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim(ClaimTypes.NameIdentifier, member.Id),
                        new Claim(ClaimTypes.Name, member.Name),
                        new Claim(ClaimTypes.Role, member.Role)
                    }, "Test"))
                }
            }
        };

        var recipient = $"failed-{Guid.NewGuid():N}@example.test";
        try
        {
            var action = await controller.Invite("petra", new SitesService.InviteRequest(recipient));
            var objectResult = Assert.IsType<ObjectResult>(action);
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, objectResult.StatusCode);

            var recorded = await _db.Invitations.Find(i => i.ToEmail == recipient).SingleOrDefaultAsync();
            Assert.NotNull(recorded);
            Assert.Equal("delivery-failed", recorded.Status);
        }
        finally
        {
            await _db.Invitations.DeleteManyAsync(i => i.ToEmail == recipient);
        }
    }
}
