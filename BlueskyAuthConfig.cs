using Godot;

namespace BadGodotSky;

/// <summary>
/// Configures the OAuth connection parameters for the Bluesky client.
/// Implemented as a Godot Resource to allow parameter tuning via the inspector without recompilation.
/// </summary>
[GlobalClass]
public partial class BlueskyAuthConfig : Resource
{
    /// <summary>
        /// The target Bluesky handle to authenticate against during the OAuth flow.
        /// </summary>
        [Export]
        public string ClientHandle { get; set; } = "";

        /// <summary>
        /// Space-separated OAuth scopes required for token generation.
        /// 'atproto' and 'transition:generic' are standard for general API access.
        /// </summary>
        [Export]
        public string Scopes { get; set; } = "atproto transition:generic";

        /// <summary>
        /// Maximum duration to keep the local HTTP listener alive while waiting for the browser callback.
        /// Enforces termination of stalled login attempts.
        /// </summary>
        [Export]
        public int TimeoutSeconds { get; set; } = 120;

        /// <summary>
        /// Prioritized list of TCP ports to attempt binding the local callback server.
        /// Sequential fallback mitigates AddressAlreadyInUse exceptions in the local environment.
        /// </summary>
        [Export]
        public int[] FallbackPorts { get; set; } = new[] { 51234, 8080 };

        /// <summary>
        /// OAuth client ID.
        /// Should typically resolve to 'http://localhost' for desktop/native applications.
        /// Empty values will be overridden by the runtime default.
        /// </summary>
        [Export]
        public string ClientId { get; set; } = "";
    }
