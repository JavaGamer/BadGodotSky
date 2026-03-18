using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using idunno.Bluesky.Actor;

namespace BadGodotSky;

/// <summary>
/// An object responsible for managing cursor state and fetching paginated sets of profiles
/// (e.g., followers, follows, or actor search results).
/// </summary>
public class BSProfileFeed
{
    private readonly Func<string, CancellationToken, Task<(IEnumerable<ProfileView> Profiles, string Cursor)>> _fetchFunc;

    private string _currentCursor;

    /// <summary>
    /// Indicates whether the feed has reached its end (no more cursors are returned by the API).
    /// </summary>
    public bool IsExhausted { get; private set; }

    /// <summary>
    /// Initializes a new BSProfileFeed bound to a specific fetch function.
    /// </summary>
    /// <param name="fetchFunc">A delegate that takes a cursor and returns a tuple containing the fetched profiles and the next cursor.</param>
    public BSProfileFeed(Func<string, CancellationToken, Task<(IEnumerable<ProfileView> Profiles, string Cursor)>> fetchFunc)
    {
        _fetchFunc = fetchFunc ?? throw new ArgumentNullException(nameof(fetchFunc));
    }

    /// <summary>
    /// Fetches the next set of profiles from the collection and automatically advances the internal cursor.
    /// Returns an empty list if the feed is exhausted or an error occurs.
    /// </summary>
    public async Task<List<BSProfile>> GetNextPageAsync(CancellationToken cancellationToken = default)
    {
        if (IsExhausted)
        {
            return new List<BSProfile>();
        }

        try
        {
            var result = await _fetchFunc(_currentCursor, cancellationToken);

            _currentCursor = result.Cursor;

            if (string.IsNullOrWhiteSpace(_currentCursor))
            {
                IsExhausted = true;
            }

            var profiles = new List<BSProfile>();
            if (result.Profiles != null)
            {
                foreach (var view in result.Profiles)
                {
                    if (view != null)
                    {
                        // Map the base ProfileView properties.
                        // Advanced metrics (Followers, etc.) are omitted in standard list endpoints, defaulting to 0.
                        profiles.Add(new BSProfile(
                            Handle: view.Handle?.ToString() ?? string.Empty,
                            DisplayName: view.DisplayName ?? string.Empty,
                            Description: view.Description ?? string.Empty,
                            AvatarUrl: view.Avatar?.ToString() ?? string.Empty,
                            FollowersCount: 0,
                            FollowsCount: 0,
                            PostsCount: 0
                        ));
                    }
                }
            }

            return profiles;
        }
        catch (Exception)
        {
            throw; // Bubble up to GodotBSProfileFeed which officially handles Rejections and ErrorMessage routing
        }
    }

    /// <summary>
    /// Resets the feed to the beginning, clearing the current cursor and exhaustion state.
    /// </summary>
    public void Reset()
    {
        _currentCursor = null;
        IsExhausted = false;
    }
}
