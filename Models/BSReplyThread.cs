using System;
using System.Collections.Generic;
using idunno.Bluesky.Feed;

namespace BadGodotSky;

/// <summary>
/// A hierarchical representation of a Bluesky post thread, abstracting away library-specific structures.
/// Provides helper methods to traverse parents and replies easily for UI population.
/// </summary>
public class BSReplyThread
{
    /// <summary>
    /// The focal post for this thread node.
    /// </summary>
    public BSPost Post { get; }

    /// <summary>
    /// The parent post thread node, if this post is a reply to another post.
    /// </summary>
    public BSReplyThread Parent { get; }

    /// <summary>
    /// A collection of direct replies to this post.
    /// </summary>
    public IReadOnlyList<BSReplyThread> Replies { get; }

    public BSReplyThread(BSPost post, BSReplyThread parent, IReadOnlyList<BSReplyThread> replies)
    {
        Post = post;
        Parent = parent;
        Replies = replies ?? new List<BSReplyThread>();
    }

    /// <summary>
    /// Recursively flattens all nested replies into a single linear list (depth-first traversal).
    /// </summary>
    public List<BSPost> GetAllReplies()
    {
        var list = new List<BSPost>();
        FlattenRepliesRecursive(this, list);
        return list;
    }

    private void FlattenRepliesRecursive(BSReplyThread node, List<BSPost> list)
    {
        if (node.Replies == null) return;
        foreach (var reply in node.Replies)
        {
            if (reply.Post != null)
            {
                list.Add(reply.Post);
            }
            FlattenRepliesRecursive(reply, list);
        }
    }

    /// <summary>
    /// Returns the linear chain of parent posts leading up to this post.
    /// The root of the conversation will be at index 0.
    /// </summary>
    public List<BSPost> GetAncestors()
    {
        var list = new List<BSPost>();
        var current = Parent;
        while (current != null)
        {
            if (current.Post != null)
            {
                // Insert at the beginning to maintain top-to-bottom chronological reading order
                list.Insert(0, current.Post);
            }
            current = current.Parent;
        }
        return list;
    }

    /// <summary>
    /// Constructs a clean BSReplyThread hierarchy from the underlying library's PostThread model.
    /// </summary>
    public static BSReplyThread FromPostThread(PostThread thread)
    {
        if (thread?.Thread is ThreadViewPost viewPost)
        {
            return FromThreadViewPost(viewPost);
        }
        return null;
    }

    private static BSReplyThread FromThreadViewPost(ThreadViewPost viewPost)
    {
        if (viewPost == null) return null;

        var post = BSPost.FromPostView(viewPost.Post);

        BSReplyThread parent = null;
        if (viewPost.Parent is ThreadViewPost parentView)
        {
            parent = FromThreadViewPost(parentView);
        }

        var replies = new List<BSReplyThread>();
        if (viewPost.Replies != null)
        {
            foreach (var replyObj in viewPost.Replies)
            {
                if (replyObj is ThreadViewPost replyView)
                {
                    var mappedReply = FromThreadViewPost(replyView);
                    if (mappedReply != null)
                    {
                        replies.Add(mappedReply);
                    }
                }
            }
        }

        return new BSReplyThread(post, parent, replies);
    }
}
