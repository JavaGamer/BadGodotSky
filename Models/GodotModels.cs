using Godot;
using System;

namespace BadGodotSky;

public partial class GodotBSProfile : RefCounted
{
    public string Handle { get; set; }
    public string DisplayName { get; set; }
    public string Description { get; set; }
    public string AvatarUrl { get; set; }
    public long FollowersCount { get; set; }
    public long FollowsCount { get; set; }
    public long PostsCount { get; set; }

    public GodotBSProfile(BSProfile profile)
    {
        if (profile == null) return;
        Handle = profile.Handle;
        DisplayName = profile.DisplayName;
        Description = profile.Description;
        AvatarUrl = profile.AvatarUrl;
        FollowersCount = profile.FollowersCount;
        FollowsCount = profile.FollowsCount;
        PostsCount = profile.PostsCount;
    }
}

public partial class GodotBSPost : RefCounted
{
    public string Cid { get; set; }
    public string Uri { get; set; }
    public string AuthorHandle { get; set; }
    public string AuthorDisplayName { get; set; }
    public string AuthorAvatarUrl { get; set; }
    public string Text { get; set; }
    public string BbcodeText { get; set; }
    public string CreatedAt { get; set; }
    public long ReplyCount { get; set; }
    public long RepostCount { get; set; }
    public long LikeCount { get; set; }
    public Godot.Collections.Array<GodotBSPostImage> Images { get; set; } = new();

    public GodotBSPost(BSPost post)
    {
        if (post == null) return;
        Cid = post.Cid;
        Uri = post.Uri;
        AuthorHandle = post.AuthorHandle;
        AuthorDisplayName = post.AuthorDisplayName;
        AuthorAvatarUrl = post.AuthorAvatarUrl;
        Text = post.Text;
        BbcodeText = post.BbcodeText;
        CreatedAt = post.CreatedAt.ToString("o");
        ReplyCount = post.ReplyCount;
        RepostCount = post.RepostCount;
        LikeCount = post.LikeCount;

        if (post.Images != null)
        {
            foreach (var img in post.Images)
            {
                Images.Add(new GodotBSPostImage(img));
            }
        }
    }
}

public partial class GodotBSReplyThread : RefCounted
{
    public GodotBSPost Post { get; set; }
    public GodotBSReplyThread Parent { get; set; }
    public Godot.Collections.Array<GodotBSReplyThread> Replies { get; set; } = new();

    public GodotBSReplyThread(BSReplyThread thread)
    {
        if (thread == null) return;
        if (thread.Post != null) Post = new GodotBSPost(thread.Post);
        if (thread.Parent != null) Parent = new GodotBSReplyThread(thread.Parent);

        if (thread.Replies != null)
        {
            foreach (var reply in thread.Replies)
            {
                Replies.Add(new GodotBSReplyThread(reply));
            }
        }
    }
}
