namespace BadGodotSky;

    /// <summary>
    /// Represents the current phase of the Bluesky OAuth authentication lifecycle.
    /// Consumed by UI components to reflect accurate connection status without relying on freeform strings.
    /// </summary>
    public enum AuthState
    {
        /// <summary>Default state before authentication begins or after logout.</summary>
        None,

        /// <summary>Reading local storage to validate previously saved session credentials.</summary>
        LoadingSession,

        /// <summary>OAuth initiated. Awaiting user authorization via the external web browser.</summary>
        WaitingBrowser,

        /// <summary>Browser callback received. Exchanging the authorization code for access tokens.</summary>
        Finalizing,

        /// <summary>Authentication completed successfully. Tokens are active and persisted.</summary>
        Succeeded,

        /// <summary>Authentication failed due to network errors, invalid callbacks, or server rejection.</summary>
        Failed,

        /// <summary>Authentication was explicitly canceled by the user or timed out.</summary>
        Canceled
    }
