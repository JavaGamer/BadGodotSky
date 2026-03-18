using Godot;
using System;
using System.Threading;
using System.Threading.Tasks;
using Chickensoft.Log;
using Chickensoft.Log.Godot;
using idunno.Bluesky;
using idunno.AtProto.Authentication;
using BadGodotSky;

namespace BadGodotSky;

[GlobalClass]
public partial class BSClient : RefCounted
{
    private readonly BSInterface _agent;
    private readonly BSAgent _bsAgent;
    private readonly Log _log = new(nameof(BSClient), new GDWriter());

    public BSClient() { }

    public BSClient(BSInterface agent, BSAgent bsAgent)
    {
        _agent = agent;
        _bsAgent = bsAgent;
    }

    // --- Async Data Fetching Methods (GodotPromise Architecture) ---
    // These methods return a generic GodotPromise object immediately.
    // GDScript can then securely `await promise.completed` to receive the data.

    /// <summary>
    /// Fetches a single random post from the Bluesky feed.
    /// Emits completed(GodotBSPost, error_string)
    /// </summary>
    public GodotPromise GetRandomPostAsync()
    {
        var promise = new GodotPromise();
        _GetRandomPostAsyncInternal(promise);
        return promise;
    }

    private async void _GetRandomPostAsyncInternal(GodotPromise promise)
    {
        if (_agent == null)
        {
            promise.Reject("Agent not initialized.");
            return;
        }

        try
        {
            var result = await _agent.GetAPost();
            promise.Resolve(result ?? "");
        }
        catch (Exception ex)
        {
            _log.Err($"GetRandomPostAsync failed: {ex.Message}");
            promise.Reject(ex.Message);
        }
    }

    /// <summary>
    /// Fetches a user profile by handle.
    /// Emits completed(GodotBSProfile, error_string)
    /// </summary>
    public GodotPromise GetProfileAsync(string handle)
    {
        var promise = new GodotPromise();
        _GetProfileAsyncInternal(handle, promise);
        return promise;
    }

    private async void _GetProfileAsyncInternal(string handle, GodotPromise promise)
    {
        if (_agent == null || _bsAgent == null)
        {
            promise.Reject("Agent not initialized.");
            return;
        }

        try
        {
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(_bsAgent.GetSafeNetworkToken());
            var result = await _agent.GetProfile(handle, linkedCts.Token);
            promise.Resolve(result != null ? new GodotBSProfile(result) : null);
        }
        catch (Exception ex)
        {
            _log.Err($"GetProfileAsync failed: {ex.Message}");
            promise.Reject(ex.Message);
        }
    }

    /// <summary>
    /// Fetches a post and its thread.
    /// Emits completed(GodotBSReplyThread, error_string)
    /// </summary>
    public GodotPromise GetPostThreadAsync(string uri, int depth = 10, int parentHeight = 10)
    {
        var promise = new GodotPromise();
        _GetPostThreadAsyncInternal(uri, depth, parentHeight, promise);
        return promise;
    }

    private async void _GetPostThreadAsyncInternal(string uri, int depth, int parentHeight, GodotPromise promise)
    {
        if (_agent == null || _bsAgent == null)
        {
            promise.Reject("Agent not initialized.");
            return;
        }

        try
        {
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(_bsAgent.GetSafeNetworkToken());
            var result = await _agent.GetPostThread(uri, depth, parentHeight, linkedCts.Token);
            promise.Resolve(result != null ? new GodotBSReplyThread(result) : null);
        }
        catch (Exception ex)
        {
            _log.Err($"GetPostThreadAsync failed: {ex.Message}");
            promise.Reject(ex.Message);
        }
    }

    // --- Stateful Feed Management API ---
    // These methods return convenient feed objects with built-in methods for pagination.
    // Use GetNext() to fetch individual items or FetchNextPage() for batches.

    /// <summary>
    /// Creates a feed of posts by a specific author.
    /// </summary>
    /// <param name="handle">The author's Bluesky handle (e.g., user.bsky.social)</param>
    /// <param name="limit">Maximum number of posts to fetch per page (default 50)</param>
    /// <returns>GodotBSPostFeed object for pagination</returns>
    public GodotBSPostFeed CreateAuthorFeed(string handle, int limit = 50)
    {
        return new GodotBSPostFeed { Feed = _agent?.GetAuthorFeed(handle, limit), Token = _bsAgent?.GetSafeNetworkToken() ?? CancellationToken.None };
    }

    /// <summary>
    /// Creates a feed of posts from your timeline (posts from followed users).
    /// Requires authentication.
    /// </summary>
    /// <param name="limit">Maximum number of posts to fetch per page (default 50)</param>
    /// <returns>GodotBSPostFeed object for pagination</returns>
    public GodotBSPostFeed CreateTimelineFeed(int limit = 50)
    {
        return new GodotBSPostFeed { Feed = _agent?.GetTimeline(limit), Token = _bsAgent?.GetSafeNetworkToken() ?? CancellationToken.None };
    }

    /// <summary>
    /// Creates a feed of user profiles matching a search query.
    /// </summary>
    /// <param name="query">Search query string</param>
    /// <param name="limit">Maximum number of profiles to fetch per page (default 50)</param>
    /// <returns>GodotBSProfileFeed object for pagination</returns>
    public GodotBSProfileFeed CreateSearchUsersFeed(string query, int limit = 50)
    {
        return new GodotBSProfileFeed { Feed = _agent?.SearchUsers(query, limit), Token = _bsAgent?.GetSafeNetworkToken() ?? CancellationToken.None };
    }

    /// <summary>
    /// Creates a feed of users that a specified user follows.
    /// </summary>
    /// <param name="handle">The user's Bluesky handle (e.g., user.bsky.social)</param>
    /// <param name="limit">Maximum number of profiles to fetch per page (default 50)</param>
    /// <returns>GodotBSProfileFeed object for pagination</returns>
    public GodotBSProfileFeed CreateFollowsFeed(string handle, int limit = 50)
    {
        return new GodotBSProfileFeed { Feed = _agent?.GetFollows(handle, limit), Token = _bsAgent?.GetSafeNetworkToken() ?? CancellationToken.None };
    }

    /// <summary>
    /// Creates a feed of users who follow a specified user.
    /// </summary>
    /// <param name="handle">The user's Bluesky handle (e.g., user.bsky.social)</param>
    /// <param name="limit">Maximum number of profiles to fetch per page (default 50)</param>
    /// <returns>GodotBSProfileFeed object for pagination</returns>
    public GodotBSProfileFeed CreateFollowersFeed(string handle, int limit = 50)
    {
        return new GodotBSProfileFeed { Feed = _agent?.GetFollowers(handle, limit), Token = _bsAgent?.GetSafeNetworkToken() ?? CancellationToken.None };
    }
}
