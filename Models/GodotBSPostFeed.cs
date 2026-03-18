using Godot;
using System;
using System.Threading;
using System.Collections.Generic;
using idunno.Bluesky;

namespace BadGodotSky;

/// <summary>
/// Represents a paginated feed of posts with buffering and error tracking.
/// Use FetchNextPage() to retrieve batches of posts until HasMore is false, or GetNext() for individual posts.
/// </summary>
[GlobalClass]
public partial class GodotBSPostFeed : RefCounted
{
    internal BSFeed Feed;
    internal Queue<BSPost> Buffer = new();
    internal CancellationToken Token;

    /// <summary>
    /// Tracks the last error that occurred during a fetch operation.
    /// Null if no error has occurred.
    /// </summary>
    public string LastError { get; private set; }

    /// <summary>
    /// Gets whether the feed has been exhausted (no more items available).
    /// Safe to call even if Feed is null.
    /// </summary>
    public bool IsExhausted => Feed?.IsExhausted ?? true;

    /// <summary>
    /// Gets the number of items currently buffered and ready to return.
    /// </summary>
    public int BufferSize => Buffer.Count;

    /// <summary>
    /// Gets whether more items are available from the feed or buffer.
    /// Returns true if there are buffered items OR the feed is not exhausted.
    /// </summary>
    public bool HasMore => Buffer.Count > 0 || !IsExhausted;

    // --- GDScript Compatible Async Pagination (GodotPromise) ---

    /// <summary>
    /// Fetches the next batch of posts from the feed asynchronously.
    /// Emits completed(Godot.Collections.Array<GodotBSPost>, error_string)
    /// </summary>
    public GodotPromise FetchNextPage(int count = 10)
    {
        var promise = new GodotPromise();
        _FetchNextPageInternal(count, promise);
        return promise;
    }

    private async void _FetchNextPageInternal(int count, GodotPromise promise)
    {
        var arr = new Godot.Collections.Array<GodotBSPost>();

        if (count <= 0 || Feed == null)
        {
            if (Feed == null) 
            {
                LastError = "Feed is not initialized";
                promise.Reject(LastError);
            }
            else
            {
                promise.Resolve(arr);
            }
            return;
        }

        LastError = null;

        while (arr.Count < count)
        {
            if (Buffer.Count > 0)
            {
                var item = Buffer.Dequeue();
                if (item != null)
                {
                    arr.Add(new GodotBSPost(item));
                }
            }
            else if (!Feed.IsExhausted)
            {
                try
                {
                    using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(Token);
                    var page = await Feed.GetNextPageAsync(linkedCts.Token);
                    
                    if (page == null || page.Count == 0)
                    {
                        break;
                    }
                    foreach (var p in page)
                    {
                        if (p != null)
                        {
                            Buffer.Enqueue(p);
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    LastError = "Feed fetch was canceled";
                    if (arr.Count == 0 && Buffer.Count == 0)
                    {
                        promise.Reject(LastError);
                        return;
                    }
                    else break;
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    if (arr.Count == 0 && Buffer.Count == 0)
                    {
                        promise.Reject(LastError);
                        return;
                    }
                    else break;
                }
            }
            else
            {
                break;
            }
        }
        
        promise.Resolve(arr);
    }

    /// <summary>
    /// Fetches a single post from the feed asynchronously.
    /// Emits completed(GodotBSPost, error_string)
    /// </summary>
    public GodotPromise GetNext()
    {
        var promise = new GodotPromise();
        _GetNextInternal(promise);
        return promise;
    }

    private async void _GetNextInternal(GodotPromise promise)
    {
        LastError = null;

        if (Feed == null)
        {
            LastError = "Feed is not initialized";
            promise.Reject(LastError);
            return;
        }

        if (Buffer.Count > 0)
        {
            var item = Buffer.Dequeue();
            promise.Resolve(item != null ? new GodotBSPost(item) : null);
            return;
        }
        
        if (!Feed.IsExhausted)
        {
            try
            {
                using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(Token);
                var page = await Feed.GetNextPageAsync(linkedCts.Token);
                if (page != null && page.Count > 0)
                {
                    foreach (var p in page)
                    {
                        if (p != null) Buffer.Enqueue(p);
                    }
                    var item = Buffer.Count > 0 ? Buffer.Dequeue() : null;
                    promise.Resolve(item != null ? new GodotBSPost(item) : null);
                    return;
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
        }

        promise.Resolve(default(Variant));
    }

    // --- Hardcoded GDScript Reflection Bindings ---
    // Godot 4's C# Source Generators occasionally fail to expose overloaded or default-parameter methods
    // on custom RefCounted objects to GDScript. These explicit, parameterless/strongly-typed wrappers force exposure.
    
    public GodotPromise fetch_next_page(int count)
    {
        return FetchNextPage(count);
    }
    
    public GodotPromise get_next()
    {
        return GetNext();
    }
}
