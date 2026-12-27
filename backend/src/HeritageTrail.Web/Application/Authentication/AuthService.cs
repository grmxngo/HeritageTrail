using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Identity;
using MongoDB.Driver;
using MongoDB.Driver.Linq;

namespace HeritageTrail.Web.Application.Authentication;

/// <summary>
/// Creates member accounts and checks sign-in credentials.
/// </summary>
/// <remarks>
/// Passwords are hashed with ASP.NET Core Identity's <see cref="PasswordHasher{TUser}"/> using a random salt.
/// The hash string embeds its own algorithm parameters,
/// so no separate salt column is needed. The plain password is never stored.
/// </remarks>
public sealed class AuthService
{
    private readonly IHeritageTrailDb _db;
    private readonly PasswordHasher<User> _hasher = new();

    public AuthService(IHeritageTrailDb db) => _db = db;

    public sealed record SessionInfo(string Id, string Name, string Email, string Role, bool HasAvatar, long ProfileVersion);

    public Task<SessionInfo?> SessionAsync(string id) =>
        _db.Users.Find(u => u.Id == id)
            .Project(u => new SessionInfo(u.Id, u.Name, u.Email, u.Role, !Mql.IsNullOrMissing(u.AvatarWebP), u.ProfileVersion))
            .FirstOrDefaultAsync()!;

    // Only the password just verified may be replaced, even if two devices submit together.
    public Task<User?> ChangePasswordAsync(User verified, string password)
    {
        var update = Builders<User>.Update
            .Set(u => u.PasswordHash, _hasher.HashPassword(verified, password))
            .Set(u => u.SessionStamp, Guid.NewGuid().ToString("N"))
            .Unset(u => u.VerificationHash).Unset(u => u.EmailChangeHash).Unset(u => u.ResetRequestedAt).Unset(u => u.ResetTokenHash).Unset(u => u.ResetSentAt);
        return _db.Users.FindOneAndUpdateAsync(u => u.Id == verified.Id && u.PasswordHash == verified.PasswordHash,
            update, new FindOneAndUpdateOptions<User> { ReturnDocument = ReturnDocument.After })!;
    }

    /// <summary>
    /// Registers a new member. Returns the created user, or an error text when the e-mail address is already in use.
    /// </summary>
    public async Task<(User? User, string? Error)> RegisterAsync(
        string name, string email, string password,
        string? phone, string? address, string? occupation, string? organization)
    {
        // Addresses are stored in lower case so that A@x.com and a@x.com are the same account.
        email = email.Trim().ToLowerInvariant();

        // A friendly check first gives a clear message; the unique index on users.email is the guarantee that
        // two requests arriving at the same moment still cannot create the same account twice.
        if (await _db.Users.CountDocumentsAsync(user => user.Email == email) > 0)
        {
            return (null, "Email already registered.");
        }

        var user = new User
        {
            Name = name.Trim(),
            Email = email,
            Phone = phone,
            Address = address,
            Occupation = occupation,
            Organization = organization,
            Role = DomainContracts.MemberRole
        };

        // HashPassword generates a new random salt each time, so two members with the same password get
        // different hash strings.
        user.PasswordHash = _hasher.HashPassword(user, password);

        try
        {
            await _db.Users.InsertOneAsync(user);
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            // The unique index rejected a concurrent registration with the same address.
            return (null, "Email already registered.");
        }

        return (user, null);
    }

    /// <summary>
    /// What a member with a locked account is told, or null when the account is open. Shown only after the
    /// right password, so a stranger never learns that the account exists.
    /// </summary>
    public static string? LockMessage(User user) => user.LockedAt is null ? null
        : $"This account is locked. Reason: {user.LockReason?.TrimEnd('.')}. To talk about it, write to us through the contact page.";

    /// <summary>
    /// Checks an e-mail address and password. Returns the member when they match, otherwise null.
    /// One result for "unknown address" and "wrong password" keeps the two cases indistinguishable to callers.
    /// </summary>
    public async Task<User?> ValidateAsync(string email, string password)
    {
        email = email.Trim().ToLowerInvariant();
        var user = await _db.Users.Find(u => u.Email == email).FirstOrDefaultAsync();
        if (user is null || string.IsNullOrEmpty(user.PasswordHash)) return null;

        // VerifyHashedPassword re-computes the hash with the salt stored inside the saved string and compares.
        var result = _hasher.VerifyHashedPassword(user, user.PasswordHash, password);
        return result == PasswordVerificationResult.Failed ? null : user;
    }
}
