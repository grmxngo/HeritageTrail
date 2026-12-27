using System.Security.Cryptography;
using System.Text;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Identity;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Authentication;

/// <summary>Sets a new password through a link sent by e-mail. AuthService changes it from the account page.</summary>
/// <remarks>
/// A link holds a random code that works once and only for one hour. Every new password also ends the sessions
/// on other devices, because it replaces the session stamp that their cookies carry.
/// </remarks>
public sealed class PasswordService(
    IHeritageTrailDb db, IEmailSender mail, EnvironmentConfig env, TimeProvider clock, ILogger<PasswordService> logger)
{
    public const int MinLength = 8;

    /// <summary>How long a link in a "forgot password" mail works.</summary>
    public static readonly TimeSpan LinkLifetime = TimeSpan.FromHours(1);

    /// <summary>One account receives at most one link in this time, so nobody can flood its mailbox.</summary>
    public static readonly TimeSpan LinkInterval = TimeSpan.FromMinutes(5);

    private readonly PasswordHasher<User> _hasher = new();

    public bool MailConfigured => mail.Configured;

    /// <summary>The problem with a new password, or null when it can be used.</summary>
    public static string? Problem(string? password) =>
        string.IsNullOrWhiteSpace(password) ? "Password is required."
        : password.Length < MinLength ? $"Password must be at least {MinLength} characters."
        : password.Length > FieldLimits.Max("/register", "password")
            ? $"Password must be {FieldLimits.Max("/register", "password")} characters or fewer."
        : null;

    /// <summary>
    /// Sends a link when the address belongs to an account. The caller gives the same answer in every case, so
    /// the form cannot be used to find out who is a member.
    /// </summary>
    public async Task SendLinkAsync(string email)
    {
        if (!MailConfigured) return;
        email = email.Trim().ToLowerInvariant();
        var now = clock.GetUtcNow().UtcDateTime;
        var recent = now - LinkInterval;
        await db.Users.UpdateOneAsync(u => u.Email == email && u.LockedAt == null &&
            (u.ResetSentAt == null || u.ResetSentAt <= recent) &&
            (u.ResetRequestedAt == null || u.ResetRequestedAt <= recent),
            Builders<User>.Update.Set(u => u.ResetRequestedAt, now));
    }

    // Claim the oldest fresh request atomically. Once SMTP may have seen a message,
    // never replay it automatically. A new request is possible after five minutes.
    internal async Task<bool> DispatchNextAsync(CancellationToken stop)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var recent = now - LinkInterval;
        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var hash = Hash(code);
        var user = await db.Users.FindOneAndUpdateAsync(
            Builders<User>.Filter.Where(u => u.ResetRequestedAt > recent && u.LockedAt == null),
            Builders<User>.Update.Unset(u => u.ResetRequestedAt)
                .Set(u => u.ResetTokenHash, hash).Set(u => u.ResetSentAt, now),
            new FindOneAndUpdateOptions<User> { Sort = Builders<User>.Sort.Ascending(u => u.ResetRequestedAt) },
            stop);
        if (user is null) return false;

        try
        {
            await mail.SendAsync(user.Email, "Choose a new HeritageTrail password",
                $"Hello {user.Name},\n\nSomeone asked for a new password for your HeritageTrail account. " +
                "To choose one, open this link within an hour. It works once.\n\n" +
                $"{env.PublicSiteUrl}/reset-password#{code}\n\n" +
                "If it was not you, ignore this mail and your password stays as it is.\n\nHeritageTrail");
        }
        catch (DeliveryRejectedException)
        {
            logger.LogWarning("Password email rejected before acceptance for member {MemberId}", user.Id);
            await db.Users.UpdateOneAsync(u => u.Id == user.Id && u.ResetTokenHash == hash,
                Builders<User>.Update.Unset(u => u.ResetTokenHash).Unset(u => u.ResetSentAt));
        }
        catch (Exception ex)
        {
            // Gmail may already have accepted the link. Keep it usable.
            logger.LogWarning("Password email acceptance unknown for member {MemberId} ({Reason})", user.Id, ex.GetType().Name);
        }
        return true;
    }

    /// <summary>Uses the code from a link. Returns null when it is unknown, too old or already used.</summary>
    public async Task<User?> ResetAsync(string code, string newPassword)
    {
        var hash = Hash(code.Trim());
        var oldest = clock.GetUtcNow().UtcDateTime - LinkLifetime;
        var open = Builders<User>.Filter.Where(u => u.ResetTokenHash == hash && u.ResetSentAt > oldest && u.LockedAt == null);
        var user = await db.Users.Find(open).FirstOrDefaultAsync();
        return user is null ? null : await SaveAsync(user, newPassword, open);
    }

    private async Task<User?> SaveAsync(User user, string password, FilterDefinition<User> condition) =>
        await db.Users.FindOneAndUpdateAsync(condition,
            Builders<User>.Update.Set(u => u.PasswordHash, _hasher.HashPassword(user, password))
                .Set(u => u.EmailVerifiedAt, clock.GetUtcNow().UtcDateTime)
                .Set(u => u.SessionStamp, Guid.NewGuid().ToString("N"))
                .Unset(u => u.VerificationHash).Unset(u => u.EmailChangeHash).Unset(u => u.ResetRequestedAt).Unset(u => u.ResetTokenHash).Unset(u => u.ResetSentAt),
            new FindOneAndUpdateOptions<User> { ReturnDocument = ReturnDocument.After });

    private static string Hash(string code) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
}
