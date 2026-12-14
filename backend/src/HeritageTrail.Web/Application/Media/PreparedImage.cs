namespace HeritageTrail.Web.Application.Media;

/// <summary>An image that passed every check and is ready to be stored: a unique file name and the WebP bytes.</summary>
public sealed record PreparedImage(string Key, byte[] Bytes);
