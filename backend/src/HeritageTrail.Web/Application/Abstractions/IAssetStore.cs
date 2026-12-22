using HeritageTrail.Web.Application.Media;

namespace HeritageTrail.Web.Application.Abstractions;

/// <summary>Persists prepared images and removes images belonging to this store.</summary>
public interface IAssetStore
{
    Task<bool> VerifyAsync(string key, string contentType, string? expectedHash);
    Task<string> SaveAsync(PreparedImage image);
    Task DeleteAsync(string? url);
}
