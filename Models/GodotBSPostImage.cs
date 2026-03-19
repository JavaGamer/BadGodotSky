using Godot;
using System;

namespace BadGodotSky;

/// <summary>
/// Represents an image attached to a Bluesky post.
/// </summary>
public record BSPostImage(
    string ThumbnailUri,
    string FullSizeUri,
    string AltText
);

/// <summary>
/// GDScript-compatible wrapper for BSPostImage.
/// </summary>
public partial class GodotBSPostImage : RefCounted
{
    public string ThumbnailUri { get; set; }
    public string FullSizeUri { get; set; }
    public string AltText { get; set; }

    public GodotBSPostImage(BSPostImage image)
    {
        if (image == null) return;
        ThumbnailUri = image.ThumbnailUri;
        FullSizeUri = image.FullSizeUri;
        AltText = image.AltText;
    }
}
