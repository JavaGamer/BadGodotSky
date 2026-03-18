using System;
using idunno.Bluesky.Actor;

namespace BadGodotSky;

/// <summary>
/// A simplified representation of a Bluesky profile, containing basic user information.
/// </summary>
public record BSProfile(
    string Handle,
    string DisplayName,
    string Description,
    string AvatarUrl,
    long FollowersCount,
    long FollowsCount,
    long PostsCount
)
{
    /// <summary>
    /// Creates a BSProfile model from the underlying idunno library ProfileViewDetailed object.
    /// </summary>
    public static BSProfile FromProfileViewDetailed(ProfileViewDetailed profile)
    {
        if (profile == null) return null;

        return new BSProfile(
            Handle: profile.Handle?.ToString() ?? string.Empty,
            DisplayName: profile.DisplayName ?? string.Empty,
            Description: profile.Description ?? string.Empty,
            AvatarUrl: profile.Avatar?.ToString() ?? string.Empty,
            FollowersCount: profile.FollowersCount,
            FollowsCount: profile.FollowsCount,
            PostsCount: profile.PostsCount
        );
    }
}
