using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using idunno.AtProto;
using idunno.AtProto.Authentication;
using idunno.Bluesky;
using Chickensoft.Log;
using Chickensoft.Log.Godot;
using BadGodotSky;

namespace BadGodotSky;

/// <summary>
/// Bypasses Microsoft.Extensions.Http initialization to prevent Godot runtime crashes.
/// Godot's Mono implementation lacks certain modern .NET networking APIs (e.g., SocketsHttpHandler.MeterFactory).
/// </summary>
public class SimpleHttpClientFactory : IHttpClientFactory
{
    // Share the handler to prevent socket exhaustion, but return a new HttpClient instance
    // to prevent concurrency collisions with DefaultRequestHeaders or unexpected Disposes.
    private static readonly System.Net.Http.HttpMessageHandler _handler = new System.Net.Http.HttpClientHandler();
    public System.Net.Http.HttpClient CreateClient(string name) => new System.Net.Http.HttpClient(_handler, disposeHandler: false);
}

/// <summary>
/// Wraps the underlying BlueskyAgent to provide a simplified interface for Godot components.
/// Handles initialization, session validation, and OAuth setup.
/// </summary>
public partial class BSInterface
{
    private readonly Log _log = new(nameof(BSInterface), new GDWriter());

    private BlueskyAgent _agent;
    private BlueskyAuthConfig _config;

    public event EventHandler<idunno.AtProto.Events.CredentialsUpdatedEventArgs> CredentialsUpdated;

    public void InitializeAgent(BlueskyAuthConfig config)
    {
        _config = config;
        _agent ??= CreateAgent(_config);
    }

    public BlueskyAgent Agent
    {
        get
        {
            _agent ??= CreateAgent(_config);
            return _agent;
        }
    }

    private BlueskyAgent CreateAgent(BlueskyAuthConfig config)
    {
        var oauthOptions = new OAuthOptions
        {
            // "http://localhost" is the required standard ClientId for desktop/native applications
            ClientId = string.IsNullOrEmpty(config?.ClientId) ? "http://localhost" : config.ClientId,
			Scopes = (config?.Scopes ?? "atproto transition:generic").Split(' ')
        };

        var options = new BlueskyAgentOptions
        {
            OAuthOptions = oauthOptions
        };

        var agent = new BlueskyAgent(new SimpleHttpClientFactory(), options);

		// Reflection workaround: idunno.Bluesky's IHttpClientFactory constructor fails to assign the Options property internally.
		// Manually injecting the options ensures OAuth operations can correctly resolve the required scopes and ClientId.
		var optionsProperty = typeof(AtProtoAgent).GetProperty(
			"Options",
			BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public
		);

		if (optionsProperty != null && optionsProperty.CanWrite)
		{
			optionsProperty.SetValue(agent, options);
		}

		agent.CredentialsUpdated += (sender, args) => CredentialsUpdated?.Invoke(this, args);

		return agent;
	}

	public void Logout()
	{
		// Reset the agent instance to clear in-memory credentials
		_agent = null;
		_log.Print("Agent in-memory credentials cleared.");
	}

	public string GetAuthenticatedDid()
	{
		return Agent.Did?.ToString();
	}

	public async Task<bool> ValidateSession(AccessCredentials credentials)
	{
		if (credentials == null) return false;

		bool result = await Agent.Login(credentials);
		if (result)
		{
			// The agent login command only verifies local token format validity.
			// A network request is required to confirm the tokens have not been revoked or expired remotely.
			var sessionCheck = await RetryTransientNetworkErrors(() => Agent.GetSession());
			if (sessionCheck.Succeeded)
			{
				_log.Print("Successfully loaded and validated saved session.");
				return true;
			}
			else
			{
				_log.Warn("Session loaded but API validation failed (token may be expired/revoked). Logging out.");
				Logout();
				return false;
			}
		}
		else
		{
			_log.Warn("Failed to login with saved session (invalid format). Logging out.");
			Logout();
			return false;
		}
	}

	public async Task<bool> LoginAppPassword(string handle, string password, CancellationToken cancellationToken = default)
	{
		var result = await RetryTransientNetworkErrors(() => Agent.Login(handle, password, cancellationToken: cancellationToken), cancellationToken: cancellationToken);
		return result.Succeeded;
	}

	/// <summary>
	/// Creates a new text post on the authenticated user's account.
	/// </summary>
	public async Task<string> CreatePost(string text, CancellationToken cancellationToken = default)
	{
		var result = await RetryTransientNetworkErrors(() => Agent.Post(text, cancellationToken: cancellationToken), cancellationToken: cancellationToken);
		if (result.Succeeded && result.Result != null)
		{
			return result.Result.Uri?.ToString() ?? string.Empty;
		}
		_log.Warn($"Failed to create post: {result.StatusCode}");
		return string.Empty;
	}

	/// <summary>
	/// Likes a specific post.
	/// </summary>
	public async Task<string> LikePost(string uri, string cid, CancellationToken cancellationToken = default)
	{
		var result = await RetryTransientNetworkErrors(() => Agent.Like(new idunno.AtProto.AtUri(uri), new idunno.AtProto.Cid(cid), cancellationToken: cancellationToken), cancellationToken: cancellationToken);
		if (result.Succeeded && result.Result != null)
		{
			return result.Result.Uri?.ToString() ?? string.Empty;
		}
		_log.Warn($"Failed to like post: {result.StatusCode}");
		return string.Empty;
	}

	/// <summary>
	/// Reposts a specific post to the authenticated user's profile.
	/// </summary>
	public async Task<string> Repost(string uri, string cid, CancellationToken cancellationToken = default)
	{
		var result = await RetryTransientNetworkErrors(() => Agent.Repost(new idunno.AtProto.AtUri(uri), new idunno.AtProto.Cid(cid), cancellationToken: cancellationToken), cancellationToken: cancellationToken);
		if (result.Succeeded && result.Result != null)
		{
			return result.Result.Uri?.ToString() ?? string.Empty;
		}
		_log.Warn($"Failed to repost: {result.StatusCode}");
		return string.Empty;
	}

	/// <summary>
	/// Deletes a post created by the authenticated user.
	/// </summary>
	public async Task<bool> DeletePost(string uri, CancellationToken cancellationToken = default)
	{
		var result = await RetryTransientNetworkErrors(() => Agent.DeletePost(new idunno.AtProto.AtUri(uri), cancellationToken: cancellationToken), cancellationToken: cancellationToken);
		if (result.Succeeded)
		{
			return true;
		}
		_log.Warn($"Failed to delete post: {result.StatusCode}");
		return false;
	}

	/// <summary>
	/// Retrieves a single post from the authenticated user's timeline.
    /// Utilized primarily as a connection test after authentication.
    /// </summary>
    public async Task<string> GetAPost()
    {
        var result = await RetryTransientNetworkErrors(() => Agent.GetTimeline());

        if (!result.Succeeded || result.Result.Count == 0)
        {
            return string.Empty;
        }

		// Return the first post author's display name to confirm successful data retrieval and authorization scopes.
		foreach (var timelineView in result.Result)
		{
			var displayName = timelineView.Post.Author.DisplayName ?? string.Empty;
			_log.Print(displayName);
			return displayName;
		}

		return string.Empty;
	}

	/// <summary>
	/// Retrieves a user's detailed profile by their handle or DID.
    /// </summary>
    public async Task<BSProfile> GetProfile(string handle, CancellationToken cancellationToken = default)
    {
        var result = await RetryTransientNetworkErrors(() => Agent.GetProfile(handle, cancellationToken: cancellationToken), cancellationToken: cancellationToken);
        if (result.Succeeded)
        {
            return BSProfile.FromProfileViewDetailed(result.Result);
        }
        _log.Warn($"Failed to get profile for {handle}: {result.StatusCode}");
        return null;
    }

    /// <summary>
    /// Retrieves a feed of posts authored by the specified user.
    /// Returns a BSFeed object that manages pagination state.
    /// </summary>
    public BSFeed GetAuthorFeed(string handle, int limit = 50)
    {
        return new BSFeed(async (cursor, ct) =>
        {
            string actor = handle;
            
            // The idunno.Bluesky SDK frequently fails to parse domain handles properly on GetAuthorFeed.
            // By resolving the raw handle into a persistent Decentralized Identifier (DID) first via GetProfile,
            // we structurally bypass the raw string parsing bug!
            if (!actor.StartsWith("did:"))
            {
                var profileResult = await RetryTransientNetworkErrors(() => Agent.GetProfile(handle, cancellationToken: ct), cancellationToken: ct);
                if (profileResult.Succeeded && profileResult.Result != null && !string.IsNullOrEmpty(profileResult.Result.Did))
                {
                    actor = profileResult.Result.Did;
                }
                else
                {
					throw new Exception($"Bluesky Handle Resolution Failed: Profile not found for '{handle}'");
                }
            }
            
            var result = await RetryTransientNetworkErrors(() => Agent.GetAuthorFeed(actor, limit: limit, cursor: cursor, cancellationToken: ct), cancellationToken: ct);
            if (result.Succeeded && result.Result != null)
            {
                return (result.Result, result.Result.Cursor);
            }
            
            _log.Warn($"Failed to get author feed for {actor}: {result.StatusCode}");
            throw new Exception($"Bluesky API Error: {result.StatusCode}");
        });
    }

    /// <summary>
	/// Retrieves the authenticated user's home timeline (following feed).
	/// Returns a BSFeed object that manages pagination state.
	/// </summary>
	public BSFeed GetTimeline(int limit = 50)
	{
		return new BSFeed(async (cursor, ct) =>
		{
			var result = await RetryTransientNetworkErrors(() => Agent.GetTimeline(limit: limit, cursor: cursor, cancellationToken: ct), cancellationToken: ct);
			if (result.Succeeded && result.Result != null)
			{
				return (result.Result, result.Result.Cursor);
			}
			_log.Warn($"Failed to get timeline: {result.StatusCode}");
			return (new List<idunno.Bluesky.Feed.FeedViewPost>(), null);
		});
	}

	/// <summary>
	/// Retrieves a specific post and its reply thread hierarchy.
	/// </summary>
	public async Task<BSReplyThread> GetPostThread(string uri, int depth = 10, int parentHeight = 10, CancellationToken cancellationToken = default)
	{
		var result = await RetryTransientNetworkErrors(() => Agent.GetPostThread(uri, depth: depth, parentHeight: parentHeight, cancellationToken: cancellationToken), cancellationToken: cancellationToken);
		if (result.Succeeded)
		{
			return BSReplyThread.FromPostThread(result.Result);
		}
		_log.Warn($"Failed to get post thread for {uri}: {result.StatusCode}");
		return null;
	}

	/// <summary>
	/// Searches for Bluesky users (actors) matching a specific query string.
	/// Returns a BSProfileFeed object that manages pagination state.
	/// </summary>
	public BSProfileFeed SearchUsers(string query, int limit = 50)
	{
		return new BSProfileFeed(async (cursor, ct) =>
		{
			var result = await RetryTransientNetworkErrors(() => Agent.SearchActors(query, limit: limit, cursor: cursor, cancellationToken: ct), cancellationToken: ct);
			if (result.Succeeded && result.Result != null)
			{
				return (result.Result, result.Result.Cursor);
			}
			_log.Warn($"Failed to search users for query '{query}': {result.StatusCode}");
			return (new List<idunno.Bluesky.Actor.ProfileView>(), null);
		});
	}

	/// <summary>
	/// Retrieves a list of users that the specified handle is following.
	/// Returns a BSProfileFeed object that manages pagination state.
	/// </summary>
	public BSProfileFeed GetFollows(string handle, int limit = 50)
	{
		return new BSProfileFeed(async (cursor, ct) =>
		{
			var result = await RetryTransientNetworkErrors(() => Agent.GetFollows(handle, limit: limit, cursor: cursor, cancellationToken: ct), cancellationToken: ct);
			if (result.Succeeded && result.Result != null)
			{
				return (result.Result, result.Result.Cursor);
			}
			_log.Warn($"Failed to get follows for {handle}: {result.StatusCode}");
			return (new List<idunno.Bluesky.Actor.ProfileView>(), null);
		});
	}

	/// <summary>
	/// Retrieves a list of users that follow the specified handle.
	/// Returns a BSProfileFeed object that manages pagination state.
	/// </summary>
	public BSProfileFeed GetFollowers(string handle, int limit = 50)
	{
		return new BSProfileFeed(async (cursor, ct) =>
		{
			var result = await RetryTransientNetworkErrors(() => Agent.GetFollowers(handle, limit: limit, cursor: cursor, cancellationToken: ct), cancellationToken: ct);
			if (result.Succeeded && result.Result != null)
			{
				return (result.Result, result.Result.Cursor);
			}
			_log.Warn($"Failed to get followers for {handle}: {result.StatusCode}");
			return (new List<idunno.Bluesky.Actor.ProfileView>(), null);
		});
	}

	public OAuthClient CreateOAuthClient()
	{
		return Agent.CreateOAuthClient();
	}

	public async Task<Uri> BuildOAuth2LoginUri(OAuthClient oAuthClient, string handle, string redirectUriStr, CancellationToken token)
	{
		return await Agent.BuildOAuth2LoginUri(
			oAuthClient,
			new Handle(handle),
			scopes: null, // Null falls back to default scopes defined in OAuthOptions
			new Uri(redirectUriStr),
			cancellationToken: token
		);
	}

	public async Task<bool> ProcessOAuth2LoginResponse(OAuthClient oAuthClient, string callbackData, CancellationToken token)
	{
		await RetryTransientNetworkErrors(() => Agent.ProcessOAuth2LoginResponse(
			oAuthClient,
			callbackData,
			token
		), cancellationToken: token);
		_log.Print("LoginOAuth succeeded.");
		return true;
	}

	private async Task<T> RetryTransientNetworkErrors<T>(Func<Task<T>> action, int maxRetries = 2, CancellationToken cancellationToken = default)
	{
		int retryCount = 0;
		while (true)
		{
			try
			{
				return await action();
			}
			catch (HttpRequestException ex) when (retryCount < maxRetries)
			{
				_log.Warn($"Transient network error, retrying ({retryCount + 1}/{maxRetries}): {ex.Message}");
				retryCount++;
				await Task.Delay(500 * retryCount, cancellationToken);
			}
		}
	}

	private async Task RetryTransientNetworkErrors(Func<Task> action, int maxRetries = 2, CancellationToken cancellationToken = default)
	{
		int retryCount = 0;
		while (true)
		{
			try
			{
				await action();
				return;
			}
			catch (HttpRequestException ex) when (retryCount < maxRetries)
			{
				_log.Warn($"Transient network error, retrying ({retryCount + 1}/{maxRetries}): {ex.Message}");
				retryCount++;
				await Task.Delay(500 * retryCount, cancellationToken);
			}
		}
	}
}
