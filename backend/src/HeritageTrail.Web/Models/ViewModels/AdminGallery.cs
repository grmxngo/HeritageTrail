using HeritageTrail.Web.Models;

namespace HeritageTrail.Web.Models.ViewModels;

/// <summary>Data for the admin "Gallery" page: the images the admin has added to the public gallery, plus sites and programmes they may link to.</summary>
public sealed class AdminGallery
{
    /// <summary>Every gallery image with its thumbnail, caption and reference type.</summary>
    public required List<GalleryItem> Items { get; init; }

    /// <summary>Heritage sites available for optional gallery linkage.</summary>
    public List<HeritageSite> Sites { get; init; } = new();

    /// <summary>Programmes available for optional gallery linkage.</summary>
    public List<Event> Events { get; init; } = new();
}
