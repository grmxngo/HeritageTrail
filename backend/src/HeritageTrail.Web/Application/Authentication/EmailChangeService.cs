using System.Security.Cryptography;
using System.Text;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Authentication;

public sealed class EmailChangeService(IHeritageTrailDb db, IEmailSender mail, TimeProvider clock,
    ILogger<EmailChangeService> log)
{
    public const int Attempts = 5;
    private static string Code() => RandomNumberGenerator.GetInt32(100_000_000).ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
    private static string Proof(string address, string currentCode, string newCode) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{address}\n{currentCode}\n{newCode}")));

    private static FilterDefinition<User> Owner(string id, string email, string? stamp) =>
        Builders<User>.Filter.Where(u => u.Id == id && u.Email == email && u.SessionStamp == stamp &&
            u.LockedAt == null && u.Role == DomainContracts.MemberRole);

    public async Task<int> RequestVerificationAsync(string id, string email, string? stamp)
    {
        if (!mail.Configured) return 503;
        var code = Code();
        var now = clock.GetUtcNow().UtcDateTime;
        var proof = Proof(email, id, code);
        var match = Owner(id, email, stamp) & Builders<User>.Filter.Where(u =>
            u.EmailVerifiedAt == null && (u.VerificationSentAt == null || u.VerificationSentAt <= now.AddMinutes(-5)));
        var reserved = await db.Users.UpdateOneAsync(match, Builders<User>.Update
            .Set(u => u.VerificationHash, proof).Set(u => u.VerificationSentAt, now).Set(u => u.VerificationFailures, 0));
        if (reserved.MatchedCount == 0) return 429;
        try
        {
            await mail.SendAsync(email, "Verify your HeritageTrail email",
                $"Your verification code: {code}\n\nEnter it in Account within 10 minutes. Do not share it. " +
                "If you did not request this, ignore the message.");
            return 200;
        }
        catch (Exception ex)
        {
            log.LogWarning("Verification delivery failed for {UserId} ({Reason})", id, ex.GetType().Name);
            await db.Users.UpdateOneAsync(u => u.Id == id && u.VerificationHash == proof,
                Builders<User>.Update.Unset(u => u.VerificationHash));
            return 503;
        }
    }

    public async Task<bool> VerifyAsync(string id, string email, string? stamp, string code)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var proof = Proof(email, id, code);
        var open = Owner(id, email, stamp) & Builders<User>.Filter.Where(u => u.EmailVerifiedAt == null &&
            u.VerificationHash != null && u.VerificationSentAt > now.AddMinutes(-10) && u.VerificationFailures < Attempts);
        var wrong = await db.Users.UpdateOneAsync(open & Builders<User>.Filter.Ne(u => u.VerificationHash, proof),
            Builders<User>.Update.Inc(u => u.VerificationFailures, 1));
        if (wrong.MatchedCount != 0) return false;
        var result = await db.Users.UpdateOneAsync(open & Builders<User>.Filter.Eq(u => u.VerificationHash, proof),
            Builders<User>.Update.Set(u => u.EmailVerifiedAt, now).Unset(u => u.VerificationHash)
                .Unset(u => u.VerificationSentAt).Unset(u => u.VerificationFailures));
        return result.ModifiedCount == 1;
    }

    public async Task<int> StartAsync(User user, string address)
    {
        if (!mail.Configured) return 503;
        if (await db.Users.Find(u => u.Email == address).AnyAsync()) return 409;
        var now = clock.GetUtcNow().UtcDateTime;
        var currentCode = Code();
        var newCode = Code();
        var proof = Proof(address, currentCode, newCode);
        var reserved = await db.Users.UpdateOneAsync(
            Owner(user.Id, user.Email, user.SessionStamp) & Builders<User>.Filter.Where(u =>
                u.EmailChangeAt == null || u.EmailChangeAt <= now.AddMinutes(-5)),
            Builders<User>.Update.Set(u => u.EmailChangeAt, now).Set(u => u.EmailChangeHash, proof)
                .Set(u => u.EmailChangeFailures, 0));
        if (reserved.MatchedCount == 0) return 429;
        try
        {
            await mail.SendAsync(user.Email, "HeritageTrail: confirm your current email",
                $"A request was made to change your login to {address}. Current email code: {currentCode}\n" +
                "Valid for 10 minutes. Enter it only in your HeritageTrail account. Never share it. " +
                "If this was not you, change your password immediately to cancel the request.");
            await mail.SendAsync(address, "HeritageTrail: verify your new email",
                $"New email code: {newCode}\nValid for 10 minutes. Enter it only in your HeritageTrail account. " +
                "If you did not request this change, ignore this message. Never share your code.");
            return 200;
        }
        catch (Exception ex)
        {
            log.LogWarning("Email change delivery failed for {UserId} ({Reason})", user.Id, ex.GetType().Name);
            await db.Users.UpdateOneAsync(u => u.Id == user.Id && u.EmailChangeHash == proof,
                Builders<User>.Update.Unset(u => u.EmailChangeHash));
            return 503;
        }
    }

    public async Task<User?> ConfirmAsync(string id, string email, string? stamp, string address, string currentCode, string newCode)
    {
        var since = clock.GetUtcNow().UtcDateTime.AddMinutes(-10);
        var proof = Proof(address, currentCode, newCode);
        var open = Owner(id, email, stamp) & Builders<User>.Filter.Where(u =>
            u.EmailChangeAt > since && u.EmailChangeHash != null && u.EmailChangeFailures < Attempts);
        // Consume a wrong attempt atomically. Never invalidate a newer request after a separate read.
        var wrong = await db.Users.UpdateOneAsync(open & Builders<User>.Filter.Ne(u => u.EmailChangeHash, proof),
            Builders<User>.Update.Inc(u => u.EmailChangeFailures, 1));
        if (wrong.MatchedCount != 0) return null;
        var change = Builders<User>.Update.Set(u => u.Email, address).Set(u => u.EmailVerifiedAt, clock.GetUtcNow().UtcDateTime)
            .Unset(u => u.VerificationHash).Unset(u => u.VerificationSentAt).Unset(u => u.VerificationFailures).Inc(u => u.ProfileVersion, 1)
            .Set(u => u.SessionStamp, Guid.NewGuid().ToString("N"))
            .Unset(u => u.EmailChangeHash).Unset(u => u.EmailChangeAt).Unset(u => u.EmailChangeFailures)
            .Unset(u => u.ResetTokenHash).Unset(u => u.ResetRequestedAt).Unset(u => u.ResetSentAt);
        return await db.Users.FindOneAndUpdateAsync(open & Builders<User>.Filter.Eq(u => u.EmailChangeHash, proof),
            change, new FindOneAndUpdateOptions<User> { ReturnDocument = ReturnDocument.After });
    }

    public Task CancelAsync(string id, string email, string? stamp) =>
        db.Users.UpdateOneAsync(Owner(id, email, stamp), Builders<User>.Update.Unset(u => u.EmailChangeHash));
}
