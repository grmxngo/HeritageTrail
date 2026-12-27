using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Models;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Sites;

/// <summary>Validates a site invitation, claims a single send and records delivery.</summary>
public sealed class InvitationService(
    IHeritageTrailDb db, IEmailSender mail, EnvironmentConfig env, ILogger<InvitationService> logger)
    : ApplicationService
{
    /// <summary>Invitations one member may send in any 24 hours, so the mailbox cannot be used for spam.</summary>
    public const int DailyLimit = 20;

    /// <summary>A send takes seconds. After this long an unconfirmed one is history and blocks nothing any more.</summary>
    public static readonly TimeSpan SendWindow = TimeSpan.FromMinutes(10);

    /// <summary>The same friend can be invited to the same place again after this long.</summary>
    public static readonly TimeSpan RepeatAfter = TimeSpan.FromDays(7);

    /// <summary>Body of the "invite a friend" request: recipient and identity seen when composing.</summary>
    public sealed record InviteRequest(string Email, string ExpectedMemberId, Guid OperationId);

    /// <summary>
    /// Checks the composing account and site before delivery, then records the provider outcome.
    /// </summary>
    /// <param name="slug">Site the friend is invited to.</param>
    /// <param name="body">Recipient, expected account and operation ID.</param>
    /// <param name="memberId">Id of the signed-in member who invites.</param>
    /// <param name="memberName">Name of that member, used in the mail text.</param>
    public async Task<OperationResult> Invite(string slug, InviteRequest? body, string memberId, string? memberName)
    {
        // A different account may have signed in on another tab. Only the cookie authorizes
        // sending. The submitted ID is a precondition and cannot grant access.
        if (body is null || string.IsNullOrWhiteSpace(body.ExpectedMemberId))
            return BadRequest(new { error = "Reload the site to confirm your account before sending." });
        if (body.ExpectedMemberId != memberId)
            return new OperationResult(Outcome.Conflict, new { error = "Account changed. Review the invitation." });

        // 1. The site must exist.
        var site = await db.Sites.Find(s => s.Slug == slug).FirstOrDefaultAsync();
        if (site is null) return NotFound(new { error = $"Site '{slug}' not found" });

        // 2. The address must be well formed.
        var friend = body?.Email?.Trim() ?? "";
        if (friend.Length == 0 || !InputRules.IsEmail(friend))
            return BadRequest(new { error = "Enter a valid email address." });

        if (body is null || body.OperationId == Guid.Empty)
            return BadRequest(new { error = "Reload the invitation form before sending." });

        // The committed record is also the exclusive send claim. A crash between SMTP
        // acceptance and acknowledgement leaves an honest unconfirmed state. Never
        // repeat an uncertain provider call by itself. The member may do so once the send window has passed.
        var key = memberId + ":" + body.OperationId.ToString("N");
        var invitation = new Invitation
        {
            OperationId = key, FromUserId = memberId, ToEmail = friend, SiteId = site.Id,
            Status = DomainContracts.MailUnconfirmed
        };
        OperationResult Result(string status)
        {
            if (status == DomainContracts.MailAccepted) return Ok(new { ok = true, delivery = status });
            if (status == DomainContracts.MailFailed)
                return Unavailable(new { error = "Could not deliver the invitation email right now. Please try again shortly.", delivery = status });
            return Unavailable(new { error = "Delivery is uncertain. Check with the recipient before sending again. Wait ten minutes from the first attempt to avoid a duplicate.", delivery = status });
        }
        var prior = await db.CatalogueWriteAsync<OperationResult?>(async session =>
        {
            var existing = await db.Invitations.Find(session, i => i.OperationId == key).FirstOrDefaultAsync();
            if (existing != null)
            {
                if (existing.SiteId != site.Id || existing.ToEmail != friend)
                    return BadRequest(new { error = "Invitation details changed. Review the recipient." });
                return Result(existing.Status);
            }
            var sending = DateTime.UtcNow - SendWindow;
            if (await db.Invitations.Find(session, i => i.SiteId == site.Id && i.FromUserId == memberId &&
                i.ToEmail == friend && i.Status == DomainContracts.MailUnconfirmed && i.SentAt > sending).AnyAsync())
                return Result(DomainContracts.MailUnconfirmed);
            // The friend already has this mail. A second one looks like spam.
            var recent = DateTime.UtcNow - RepeatAfter;
            var sent = await db.Invitations.Find(session, i => i.SiteId == site.Id && i.FromUserId == memberId &&
                i.ToEmail == friend && i.Status == DomainContracts.MailAccepted && i.SentAt > recent).FirstOrDefaultAsync();
            if (sent is not null)
                return BadRequest(new { error = $"You already invited {friend} to {site.Name} on {sent.SentAt.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture)}." });
            var since = DateTime.UtcNow.AddDays(-1);
            if (await db.Invitations.CountDocumentsAsync(session, i => i.FromUserId == memberId && i.SentAt > since && i.Status != DomainContracts.MailFailed) >= DailyLimit)
                return BadRequest(new { error = $"You can send {DailyLimit} invitations a day. Try again tomorrow." });
            var claimed = await db.Sites.UpdateOneAsync(session, Builders<HeritageSite>.Filter.Eq(s => s.Id, site.Id) & EditRevision.Matches<HeritageSite>(site.Revision),
                Builders<HeritageSite>.Update.Inc(s => s.Activity, 1));
            if (claimed.MatchedCount == 0)
                return BadRequest(new { error = "The site changed. Reload it to review the invitation." });
            await db.Invitations.InsertOneAsync(session, invitation);
            return null;
        });
        if (prior != null) return prior;

        var link = $"{env.PublicSiteUrl}/sites/{site.Slug}";
        string delivery;
        try
        {
            delivery = await mail.SendAsync(
                friend,
                $"{memberName} invites you to explore {site.Name}",
                $"Hello,\n\n{memberName} thought you would like to explore {site.Name}.\n\n" +
                $"{site.Name} — {site.Location}\n" +
                "Read about its history, architecture and cultural background, and the programmes coming up:\n" +
                $"{link}\n\n" +
                $"You are receiving this mail because {memberName} entered your address on HeritageTrail.");
        }
        catch (DeliveryRejectedException)
        {
            delivery = DomainContracts.MailFailed;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Uncertain delivery for invitation {InvitationId} ({Reason})", invitation.Id, ex.GetType().Name);
            return Result(DomainContracts.MailUnconfirmed);
        }

        var recorded = await db.Invitations.WithWriteConcern(WriteConcern.WMajority.With(journal: true))
            .UpdateOneAsync(i => i.Id == invitation.Id && i.Status == DomainContracts.MailUnconfirmed,
                Builders<Invitation>.Update.Set(i => i.Status, delivery));
        return Result(recorded.MatchedCount == 1 ? delivery : DomainContracts.MailUnconfirmed);
    }
}
