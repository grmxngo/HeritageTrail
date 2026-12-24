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

    /// <summary>What was typed in the add form before a refused upload. Empty otherwise.</summary>
    public GalleryItem Draft { get; set; } = new();
}

/// <summary>Data for the "edit photograph" form. The add form uses it too, with an empty photograph.</summary>
public sealed class AdminGalleryEdit
{
    /// <summary>The photograph being edited, or the rejected values after a refused save.</summary>
    public required GalleryItem Item { get; init; }

    /// <summary>Heritage sites the photograph can link to.</summary>
    public required List<HeritageSite> Sites { get; init; }

    /// <summary>Programmes the photograph can link to.</summary>
    public required List<Event> Events { get; init; }
}
