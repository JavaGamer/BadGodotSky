using Godot;
using System;
using BadGodotSky; 

/// <summary>
/// Demonstrates how to use the BadGodotSky plugin using native Godot C#.
/// Attach this script to a Node in your scene to test.
/// </summary>
public partial class Example_CSharp : Node
{
    // The C# Autoload Node is named "BlueskyCS". 
    // It must be enabled in Project Settings -> Autoloads!
    private BSAgent _bluesky;

    public override void _Ready()
    {
        // 1. Grab the Autoload instance from the active scene tree.
        _bluesky = GetNodeOrNull<BSAgent>("/root/BlueskyCS");

        if (_bluesky == null)
        {
            GD.PrintErr("Example_CSharp: BlueskyCS Autoload not found! Ensure the badgodotsky plugin is enabled.");
            return;
        }

        // 2. Connect to the Authentication events.
        _bluesky.LoginSucceeded += OnLoginSucceeded;
        _bluesky.LoginFailed += OnLoginFailed;

        // 3. Trigger the OAuth2 Login flow (This will open the user's web browser).
        // By default, this assumes you have configured your OAuth credentials inside badgodotsky/plugin.cfg
        GD.Print("Attempting Bluesky Login...");
        _bluesky.StartLoginOAuth("bsky.app");
    }

    private async void OnLoginSucceeded()
    {
        GD.Print($"Success! Logged in natively.");

        // 4. Fetch a user's profile asynchronously. 
        // We use C# native 'await Tasks' for all network calls, keeping the game thread unfrozen.
        var profile = await _bluesky.Agent.GetProfile("bsky.app");
        if (profile != null)
        {
            GD.Print($"Profile Name: {profile.DisplayName}");
            GD.Print($"Followers: {profile.FollowersCount}");
            GD.Print($"Status: {profile.Description}");
        }

        // 5. Fetch a paginated feed of posts from the official 'bsky.app' account.
        GD.Print("Fetching recent posts...");
        var feed = _bluesky.Agent.GetAuthorFeed("bsky.app");
        
        // Grab the first 5 posts
        var posts = await feed.GetNextPageAsync();
        if (posts != null)
        {
            foreach (var post in posts)
            {
                GD.Print($"- {post.Text}");
            }
        }
    }

    private void OnLoginFailed(string error)
    {
        GD.PrintErr($"Failed to login: {error}");
    }
}
