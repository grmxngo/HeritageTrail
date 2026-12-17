using HeritageTrail.Web.Application.Common;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Bson;

namespace HeritageTrail.Web.Models;

/// <summary>
/// A record of one "invite a friend" mail, stored in the <c>invitations</c> collection.
/// The brief asks members to "send mail to invite other friends to explore the heritage site".
/// </summary>
[BsonIgnoreExtraElements]
public sealed class Invitation
{
    /// <summary>Primary key: a MongoDB ObjectId kept as a 24-character hex string.</summary>
    [BsonId, BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = ObjectId.GenerateNewId().ToString();

    /// <summary>Id of the <see cref="User"/> who sent the invitation.</summary>
    public string FromUserId { get; set; } = "";

    /// <summary>E-mail address the invitation was sent to.</summary>
    public string ToEmail { get; set; } = "";

    /// <summary>Id of the <see cref="HeritageSite"/> the friend is invited to explore.</summary>
    public string SiteId { get; set; } = "";

    /// <summary>UTC moment the invitation was sent.</summary>
    public DateTime SentAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Result reported by the mail sender: "saved-to-outbox" when mail is only written to the local outbox,
    /// "accepted-by-mail-server" when the provider accepted the message.
    /// </summary>
    public string Status { get; set; } = DomainContracts.MailOutbox;
}
