namespace HeritageTrail.Web.Models;

/// <summary>Unique upload URLs are never recycled. A staged job protects an unpublished upload.</summary>
public sealed class AssetDeletion
{
    public required string Id { get; init; }
    public DateTime DueAt { get; init; }
    public bool Staged { get; init; }
    public int Attempts { get; init; }
}
