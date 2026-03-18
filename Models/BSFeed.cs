using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using idunno.Bluesky.Feed;

namespace BadGodotSky;

/// <summary>
/// An object responsible for managing cursor state and fetching paginated sets of posts from a specific feed or timeline.
/// </summary>
public class BSFeed
{
    private readonly Func<string, CancellationToken, Task<(IReadOnlyList<FeedViewPost> Posts, string Cursor)>> _fetchFunc;

    private string _currentCursor;

    /// <summary>
    /// Indicates whether the feed has reached its end (no more cursors are returned by the API).
    /// </summary>
    public bool IsExhausted { get; private set; }

    /// <summary>
    /// Initializes a new BSFeed bound to a specific fetch function.
    /// </summary>
    /// <param name="fetchFunc">A delegate that takes a cursor and returns a tuple containing the fetched posts and the next cursor.</param>
    public BSFeed(Func<string, CancellationToken, Task<(IReadOnlyList<FeedViewPost> Posts, string Cursor)>> fetchFunc)
    {
        _fetchFunc = fetchFunc ?? throw new ArgumentNullException(nameof(fetchFunc));
    }

    /// <summary>
    /// Fetches the next set of posts from the feed and automatically advances the internal cursor.
    /// Returns an empty list if the feed is exhausted or an error occurs.
    /// </summary>
    public async Task<List<BSPost>> GetNextPageAsync(CancellationToken cancellationToken = default)
    {
        if (IsExhausted)
        {
            return new List<BSPost>();
        }

        try
        {
            var result = await _fetchFunc(_currentCursor, cancellationToken);

            _currentCursor = result.Cursor;

            if (string.IsNullOrWhiteSpace(_currentCursor))
            {
                IsExhausted = true;
            }

            var posts = new List<BSPost>();
            if (result.Posts != null)
            {
                foreach (var feedView in result.Posts)
                {
                    if (feedView?.Post != null)
                    {
                        var mappedPost = BSPost.FromPostView(feedView.Post);
                        if (mappedPost != null)
                        {
                            posts.Add(mappedPost);
                        }
                    }
                }
            }

            return posts;
        }
        catch (Exception)
        {
            throw; // Bubble up to GodotBSPostFeed which officially handles Rejections and ErrorMessage routing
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
