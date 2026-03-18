using System;
using idunno.Bluesky.Feed;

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
    DateTimeOffset CreatedAt,
    long ReplyCount,
    long RepostCount,
    long LikeCount
)
{
    /// <summary>
    /// Creates a BSPost model from the underlying idunno library PostView object.
    /// </summary>
    public static BSPost FromPostView(PostView post)
    {
        if (post == null) return null;

        return new BSPost(
            Cid: post.Cid?.ToString() ?? string.Empty,
            Uri: post.Uri?.ToString() ?? string.Empty,
            AuthorHandle: post.Author?.Handle?.ToString() ?? string.Empty,
            AuthorDisplayName: post.Author?.DisplayName ?? string.Empty,
            AuthorAvatarUrl: post.Author?.Avatar?.ToString() ?? string.Empty,
            Text: post.Record?.Text ?? string.Empty,
            CreatedAt: post.Record?.CreatedAt ?? DateTimeOffset.MinValue,
            ReplyCount: post.ReplyCount,
            RepostCount: post.RepostCount,
            LikeCount: post.LikeCount
        );
    }
}
