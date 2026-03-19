using System;
using System.Collections.Generic;
using System.Linq;
using idunno.Bluesky.Feed;
using idunno.Bluesky.RichText;

namespace BadGodotSky;

/// <summary>
/// A simplified representation of a Bluesky post, providing clean access to common properties for Godot UI binding.
/// </summary>
public record BSPost(
    string Cid,
    string Uri,
    string AuthorHandle,
    string AuthorDisplayName,
    string AuthorAvatarUrl,
    string Text,
    string BbcodeText,
    DateTimeOffset CreatedAt,
    long ReplyCount,
    long RepostCount,
    long LikeCount,
    IReadOnlyList<BSPostImage> Images
)
{
    private static string GenerateBbcodeFromFacets(string rawText, ICollection<Facet> facets)
    {
        if (string.IsNullOrEmpty(rawText) || facets == null || facets.Count == 0) return rawText;

        byte[] textBytes = System.Text.Encoding.UTF8.GetBytes(rawText);
        
        // Sort facets by starting byte index descending so we can replace from back to front
        // without affecting the string char indices of earlier facets
        var sortedFacets = facets.OrderByDescending(f => f.Index.ByteStart).ToList();
        string modifiedText = rawText;

        foreach (var facet in sortedFacets)
        {
            if (facet.Features == null || facet.Features.Count == 0) continue;
            
            // Safeguard against malformed facet indices from third-party clients crashing the UI
            if (facet.Index.ByteStart < 0 || facet.Index.ByteEnd > textBytes.Length || facet.Index.ByteStart > facet.Index.ByteEnd) continue;
            
            // Map UTF-8 byte indices to UTF-16 char indices safely
            int charStart = System.Text.Encoding.UTF8.GetString(textBytes, 0, (int)facet.Index.ByteStart).Length;
            int segmentLengthBytes = (int)(facet.Index.ByteEnd - facet.Index.ByteStart);
            string segmentStr = System.Text.Encoding.UTF8.GetString(textBytes, (int)facet.Index.ByteStart, segmentLengthBytes);
            int charEnd = charStart + segmentStr.Length;

            var feature = facet.Features.FirstOrDefault();
            string tagOpen = "";
            string tagClose = "";

            if (feature is LinkFacetFeature linkFeature)
            {
                tagOpen = $"[url={linkFeature.Uri}]";
                tagClose = "[/url]";
            }
            else if (feature is MentionFacetFeature mentionFeature)
            {
                tagOpen = $"[url={mentionFeature.Did}][color=#89b4fa]";
                tagClose = "[/color][/url]";
            }
            else if (feature is TagFacetFeature)
            {
                tagOpen = $"[color=#8bd5ca]";
                tagClose = "[/color]";
            }

            if (!string.IsNullOrEmpty(tagOpen))
            {
                modifiedText = modifiedText.Substring(0, charStart) + 
                               tagOpen + 
                               modifiedText.Substring(charStart, charEnd - charStart) + 
                               tagClose + 
                               modifiedText.Substring(charEnd);
            }
        }

        return modifiedText;
    }

    /// <summary>
    /// Creates a BSPost model from the underlying idunno library PostView object.
    /// </summary>
    public static BSPost FromPostView(PostView post)
    {
        if (post == null) return null;

        string rawText = post.Record?.Text ?? string.Empty;
        string bbcodeText = rawText;
        var images = new List<BSPostImage>();

        if (post.Record is idunno.Bluesky.Post bskyPost && bskyPost.Facets != null && bskyPost.Facets.Count > 0)
        {
            bbcodeText = GenerateBbcodeFromFacets(rawText, bskyPost.Facets);
        }

        // Extract embedded images
        if (post.Embed is idunno.Bluesky.Embed.EmbeddedImagesView imagesView && imagesView.Images != null)
        {
            foreach (var img in imagesView.Images)
            {
                images.Add(new BSPostImage(
                    ThumbnailUri: img.ThumbnailUri?.ToString() ?? string.Empty,
                    FullSizeUri: img.FullSizeUri?.ToString() ?? string.Empty,
                    AltText: img.AltText ?? string.Empty
                ));
            }
        }
        else if (post.Embed is idunno.Bluesky.Embed.EmbeddedRecordWithMediaView medView && medView.Media is idunno.Bluesky.Embed.EmbeddedImagesView nestedImagesView && nestedImagesView.Images != null)
        {
            // Handle Edge-Case: Images attached to a Quote Repost
            foreach (var img in nestedImagesView.Images)
            {
                images.Add(new BSPostImage(
                    ThumbnailUri: img.ThumbnailUri?.ToString() ?? string.Empty,
                    FullSizeUri: img.FullSizeUri?.ToString() ?? string.Empty,
                    AltText: img.AltText ?? string.Empty
                ));
            }
        }

        return new BSPost(
            Cid: post.Cid?.ToString() ?? string.Empty,
            Uri: post.Uri?.ToString() ?? string.Empty,
            AuthorHandle: post.Author?.Handle?.ToString() ?? string.Empty,
            AuthorDisplayName: post.Author?.DisplayName ?? string.Empty,
            AuthorAvatarUrl: post.Author?.Avatar?.ToString() ?? string.Empty,
            Text: rawText,
            BbcodeText: bbcodeText,
            CreatedAt: post.Record?.CreatedAt ?? DateTimeOffset.MinValue,
            ReplyCount: post.ReplyCount,
            RepostCount: post.RepostCount,
            LikeCount: post.LikeCount,
            Images: images
        );
    }
}
