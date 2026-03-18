using Godot;
using System;

namespace BadGodotSky;

/// <summary>
/// A universal Promise/Task bridge for asynchronous C# methods returning data to GDScript.
/// By returning this object from a C# method, GDScript can securely poll the `IsCompleted` flag 
/// in its idle frame, completely dodging all native C# <-> GDScript Callable garbage collection bugs.
/// </summary>
[GlobalClass]
public partial class GodotPromise : RefCounted
{
    public bool IsCompleted { get; private set; }
    public Variant Result { get; private set; }
    public string ErrorMessage { get; private set; } = "";

    /// <summary>
    /// Fulfills the promise and populates the result data.
    /// </summary>
    public void Resolve(Variant result)
    {
        if (IsCompleted) return;
        Result = result;
        // Toggle the completion flag last to ensure atomic accuracy during cross-thread polling
        IsCompleted = true;
    }

    /// <summary>
    /// Rejects the promise and populates the error string.
    /// </summary>
    public void Reject(string errorMessage)
    {
        if (IsCompleted) return;
        ErrorMessage = errorMessage;
        // Toggle the completion flag last to ensure atomic accuracy during cross-thread polling
        IsCompleted = true;
    }
}
