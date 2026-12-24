using HeritageTrail.Web.Models;

namespace HeritageTrail.Web.Models.ViewModels;

/// <summary>Data for the two admin contact pages: the editable office details and the messages visitors sent.</summary>
public sealed class AdminContact
{
    /// <summary>The single document with address, phone, e-mail and note; null before it is saved once.</summary>
    public ContactInfo? Info { get; init; }

    /// <summary>Messages from the public "Contact Us" form: waiting ones first, then the handled ones.</summary>
    public required List<ContactMessage> Messages { get; init; }
}
