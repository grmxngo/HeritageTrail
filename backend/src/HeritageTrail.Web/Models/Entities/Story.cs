namespace HeritageTrail.Web.Models;

public sealed class Story
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Intro { get; set; } = "";
    public string Body { get; set; } = "";
    public string Author { get; set; } = "";
    public string? OwnerId { get; set; }
    public string? SiteId { get; set; }
    public string? EventId { get; set; }
    public string? Note { get; set; }
    public bool Submitted { get; set; }
    public DateTime? PublishedAt { get; set; }
    public long Revision { get; set; }
    public string Status => PublishedAt != null ? "Published" : Submitted ? "In review" : Note != null ? "Changes requested" : "Draft";
}
