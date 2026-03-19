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

public class AuthResult
{
    public bool Success { get; set; }
    public string ErrorMessage { get; set; }
}

/// <summary>
/// Manages the Bluesky authentication lifecycle within the Godot node tree.
/// Coordinates session loading, OAuth flow execution, and credential persistence.
/// Provides blocking methods suitable for GDScript integration.
/// </summary>
public partial class BSAgent : Node
{
    [Signal]
    public delegate void LoginStateChangedEventHandler(int state, string stateMessage);

    [Signal]
    public delegate void LoginSucceededEventHandler();

    [Signal]
    public delegate void LoginFailedEventHandler(string errorMessage);

    [Signal]
    public delegate void LoggedOutEventHandler();

    private readonly Log _log = new(nameof(BSAgent), new GDWriter());

    private BSInterface _agent = new();

    /// <summary>
    /// Gets the internal Bluesky interface. For internal use; prefer the public blocking methods.
    /// </summary>
    public BSInterface Agent
    {
        get => _agent;
        private set => _agent = value;
    }

    /// <summary>
    /// Client for interacting with the Bluesky API to separate data fetching from authentication.
    /// </summary>
    public BSClient Client { get; private set; }
    private readonly BSSessionManager _sessionManager = new();

    private CancellationTokenSource _loginCts;
    private bool _isAppPasswordSession = false;
    private CancellationTokenSource _networkCts;

    /// <summary>
    /// Tracks the current authentication state for easy checking from GDScript.
    /// Updated whenever the LoginStateChanged signal fires.
    /// </summary>
    private AuthState _currentAuthState = AuthState.None;

    /// <summary>
    /// Gets the current authentication state.
    /// Values: None, LoadingSession, WaitingBrowser, Finalizing, Succeeded, Failed, Canceled
    /// </summary>
    public AuthState CurrentAuthState => _currentAuthState;

    /// <summary>
    /// Gets whether the user is currently authenticated.
    /// True if CurrentAuthState == AuthState.Succeeded.
    /// </summary>
    public bool IsAuthenticated => _currentAuthState == AuthState.Succeeded;

    /// <summary>
    /// The DID (Decentralized Identifier) of the currently authenticated user.
    /// Returns the raw DID string (e.g., 'did:plc:12345'). Empty if not logged in.
    /// </summary>
    public string AuthenticatedDid => _agent?.GetAuthenticatedDid() ?? string.Empty;

    /// <summary>
    /// Tracks the result of the last login attempt.
    /// True if the most recent login succeeded, false if it failed, null if no login has been attempted.
    /// </summary>
    private bool? _lastLoginSuccess = null;
    /// <summary>
    /// Gets whether the last login attempt succeeded.
    /// Returns true if login succeeded, false if it failed, null if no login has been attempted yet.
    /// </summary>
    public bool? LastLoginSuccess => _lastLoginSuccess;

    /// <summary>
    /// Tracks error messages from failed login attempts.
    /// Null if the last login succeeded or no login has been attempted.
    /// </summary>
    private string _lastLoginError = null;

    /// <summary>
    /// Gets the error message from the last failed login attempt.
    /// Null if the last login succeeded or no login has been attempted yet.
    /// </summary>
    public string LastLoginError => _lastLoginError;


    [Export]
    public BlueskyAuthConfig AuthConfig { get; set; }

    public override void _EnterTree()
    {
        _networkCts = new CancellationTokenSource();
        Client = new BSClient(_agent, this);
    }

    public override void _Ready()
    {
        // Subscribe to background credential refreshes to ensure persistent sessions remain valid.
        _agent.CredentialsUpdated += OnCredentialsUpdated;

        // Fire-and-forget initialization prevents blocking the Godot main thread during network I/O.
        _ = InitializeAsync();
    }

    public override void _ExitTree()
    {
        CancelLogin();

        _networkCts?.Cancel();
        _networkCts?.Dispose();
        _networkCts = null;

        _agent?.CredentialsUpdated -= OnCredentialsUpdated;
    }

    private void OnCredentialsUpdated(object sender, idunno.AtProto.Events.CredentialsUpdatedEventArgs e)
    {
        if (_isAppPasswordSession) return;

        if (e.AccessCredentials != null)
        {
            _log.Print("Credentials refreshed in background. Saving new tokens to disk...");
            _sessionManager.SaveCredentials(e.AccessCredentials);
        }
    }

    private async Task InitializeAsync()
    {
        try
        {
            // Signal loading state before starting asynchronous operations.
            _currentAuthState = AuthState.LoadingSession;
            EmitSignal(SignalName.LoginStateChanged, (int)AuthState.LoadingSession, "Loading saved session...");

            var config = AuthConfig ?? new BlueskyAuthConfig();
            _agent.InitializeAgent(config);

            var savedCreds = _sessionManager.LoadCredentials();
            bool hasSession = false;
            _isAppPasswordSession = false;
            string appPasswordHandle = null;
            string appPasswordToken = null;

            if (savedCreds != null)
            {
                hasSession = await _agent.ValidateSession(savedCreds);
            }
            else if (_sessionManager.TryLoadAppPasswordSession(out appPasswordHandle, out appPasswordToken))
            {
                _isAppPasswordSession = true;
                hasSession = await _agent.LoginAppPassword(appPasswordHandle, appPasswordToken, GetSafeNetworkToken());
            }

            if (!GodotObject.IsInstanceValid(this)) return;

            if (hasSession)
            {
                _log.Print("Successfully logged in using saved session!");
                if (!_isAppPasswordSession)
                {
                    // Re-save credentials to upgrade encryption format or refresh token data if necessary.
                    _sessionManager.SaveCredentials(_agent.Agent.Credentials);
                }
                _currentAuthState = AuthState.Succeeded;
                _lastLoginSuccess = true;
                _lastLoginError = null;
                EmitSignal(SignalName.LoginStateChanged, (int)AuthState.Succeeded, "Authenticated via saved session.");
                EmitSignal(SignalName.LoginSucceeded);
            }
            else
            {
                if (savedCreds != null || _isAppPasswordSession)
                {
                    _log.Print("Saved session was invalid or expired. Clearing local credentials.");
                    _sessionManager.ClearSession();
                }

                _log.Print("No valid session found. Awaiting manual login...");
                _currentAuthState = AuthState.None;
                _lastLoginSuccess = null;
                _lastLoginError = null;
                EmitSignal(SignalName.LoginStateChanged, (int)AuthState.None, "Ready for login.");
            }
        }
        catch (OperationCanceledException)
        {
            if (!GodotObject.IsInstanceValid(this)) return;
            _log.Print("Session initialization was canceled.");
            _currentAuthState = AuthState.None;
            _lastLoginSuccess = null;
            _lastLoginError = "Login canceled.";
            EmitSignal(SignalName.LoginStateChanged, (int)AuthState.Canceled, "Login canceled.");
        }
        catch (Exception ex)
        {
            if (!GodotObject.IsInstanceValid(this)) return;
            _log.Err($"BSAgent login failed: {ex.Message}");
            _currentAuthState = AuthState.Failed;
            _lastLoginSuccess = false;
            _lastLoginError = ex.Message;
            EmitSignal(SignalName.LoginFailed, $"Error: {ex.Message}");
            if (ex.InnerException != null)
            {
                _log.Err($"Inner exception: {ex.InnerException.Message}");
            }
        }
    }

    private async Task<AuthResult> RunOAuthFlow(string handle, int timeoutSeconds = 120)
    {
        var cts = new CancellationTokenSource();
        cts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        _loginCts = cts;
        var token = cts.Token;

        var config = AuthConfig ?? new BlueskyAuthConfig();
        using var server = new OAuthCallbackServer(config);

        _isAppPasswordSession = false;

        try
        {
            var oAuthClient = _agent.CreateOAuthClient();

            string redirectUriStr = server.Start();

            _currentAuthState = AuthState.WaitingBrowser;
            EmitSignal(SignalName.LoginStateChanged, (int)AuthState.WaitingBrowser, "Waiting for browser authorization...");

            var startUri = await _agent.BuildOAuth2LoginUri(
                oAuthClient,
                handle,
                redirectUriStr,
                token
            );

            if (!GodotObject.IsInstanceValid(this)) return new AuthResult { Success = false, ErrorMessage = "Node disposed" };

            _log.Print($"Starting OAuth flow. Browser URL: {startUri}");
            // Rely on the Godot engine to handle OS-specific browser opening safely across all Godot-supported platforms
            OS.ShellOpen(startUri.ToString());

            // Block until the local server receives the OAuth redirect or the cancellation token triggers.
            string callbackData = await server.WaitForCallbackAsync(token);

            if (!GodotObject.IsInstanceValid(this)) return new AuthResult { Success = false, ErrorMessage = "Node disposed" };

            if (string.IsNullOrWhiteSpace(callbackData))
            {
                _log.Err("LoginOAuth failed: empty callback data.");
                _currentAuthState = AuthState.Failed;
                _lastLoginSuccess = false;
                _lastLoginError = "OAuth login failed (empty data).";
                EmitSignal(SignalName.LoginStateChanged, (int)AuthState.Failed, "OAuth login failed (empty data).");
                EmitSignal(SignalName.LoginFailed, "OAuth login failed (empty data).");
                return new AuthResult { Success = false, ErrorMessage = "OAuth login failed (empty data)." };
            }

            _currentAuthState = AuthState.Finalizing;
            EmitSignal(SignalName.LoginStateChanged, (int)AuthState.Finalizing, "Finalizing authorization...");

            bool loginResult = await _agent.ProcessOAuth2LoginResponse(
                oAuthClient,
                callbackData,
                token
            );

            if (!GodotObject.IsInstanceValid(this)) return new AuthResult { Success = false, ErrorMessage = "Node disposed" };

            if (loginResult)
            {
                _isAppPasswordSession = false;
                // Persist the newly acquired session tokens for future auto-login.
                if (_agent.Agent.Credentials != null)
                {
                    _sessionManager.SaveCredentials(_agent.Agent.Credentials);
                }
                _currentAuthState = AuthState.Succeeded;
                _lastLoginSuccess = true;
                _lastLoginError = null;
                EmitSignal(SignalName.LoginStateChanged, (int)AuthState.Succeeded, "Authenticated successfully!");
                EmitSignal(SignalName.LoginSucceeded);
                return new AuthResult { Success = true };
            }
            else
            {
                _currentAuthState = AuthState.Failed;
                _lastLoginSuccess = false;
                _lastLoginError = "OAuth login failed.";
                EmitSignal(SignalName.LoginFailed, "OAuth login failed.");
                return new AuthResult { Success = false, ErrorMessage = "OAuth login failed." };
            }
        }
        catch (OperationCanceledException)
        {
            if (!GodotObject.IsInstanceValid(this)) return new AuthResult { Success = false, ErrorMessage = "Node disposed" };
            if (_loginCts == cts)
            {
                // Handle expected cancellation from timeouts or explicit user aborts without treating as an error.
                _currentAuthState = AuthState.Canceled;
                _lastLoginSuccess = false;
                _lastLoginError = "Login canceled by user or timed out.";
                EmitSignal(SignalName.LoginStateChanged, (int)AuthState.Canceled, "Login canceled by user or timed out.");
                EmitSignal(SignalName.LoginFailed, "Login canceled by user or timed out.");
            }
            return new AuthResult { Success = false, ErrorMessage = "Login canceled by user or timed out." };
        }
        catch (Exception ex)
        {
            if (!GodotObject.IsInstanceValid(this)) return new AuthResult { Success = false, ErrorMessage = "Node disposed" };
            _log.Err($"RunOAuthFlow exception: {ex.Message}");
            if (_loginCts == cts)
            {
                _currentAuthState = AuthState.Failed;
                _lastLoginSuccess = false;
                _lastLoginError = ex.Message;
                EmitSignal(SignalName.LoginStateChanged, (int)AuthState.Failed, $"OAuth error: {ex.Message}");
                EmitSignal(SignalName.LoginFailed, $"OAuth error: {ex.Message}");
            }
            return new AuthResult { Success = false, ErrorMessage = ex.Message };
        }
        finally
        {
            if (_loginCts == cts)
            {
                _loginCts = null;
            }
            cts.Dispose();
        }
    }

    /// <summary>
    /// Initiates a new App Password login flow.
    /// The result will be signaled via LoginSucceeded or LoginFailed.
    /// Check LastLoginSuccess and LastLoginError properties for the result.
    /// </summary>
    /// <param name="handle">The user's Bluesky handle (e.g., user.bsky.social)</param>
    /// <param name="appPassword">The app password generated on the Bluesky website</param>
    public async Task<AuthResult> LoginAppPassword(string handle, string appPassword)
    {
        if (_currentAuthState == AuthState.LoadingSession || _currentAuthState == AuthState.WaitingBrowser)
        {
            _log.Print("A login attempt is already in progress.");
            return new AuthResult { Success = false, ErrorMessage = "A login attempt is already in progress." };
        }
        CancelLogin();
        var config = AuthConfig ?? new BlueskyAuthConfig();
        return await RunAppPasswordFlow(handle, appPassword, config.TimeoutSeconds);
    }

    private async Task<AuthResult> RunAppPasswordFlow(string handle, string appPassword, int timeoutSeconds = 120)
    {
        var cts = new CancellationTokenSource();
        cts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        _loginCts = cts;
        var token = cts.Token;

        try
        {
            _currentAuthState = AuthState.LoadingSession;
            EmitSignal(SignalName.LoginStateChanged, (int)AuthState.LoadingSession, "Logging in with App Password...");

            _isAppPasswordSession = true;
            bool success = await _agent.LoginAppPassword(handle, appPassword, token);

            if (!GodotObject.IsInstanceValid(this)) return new AuthResult { Success = false, ErrorMessage = "Node disposed" };

            if (success)
            {
                _sessionManager.SaveAppPasswordSession(handle, appPassword);
                _currentAuthState = AuthState.Succeeded;
                _lastLoginSuccess = true;
                _lastLoginError = null;
                EmitSignal(SignalName.LoginStateChanged, (int)AuthState.Succeeded, "Authenticated successfully!");
                EmitSignal(SignalName.LoginSucceeded);
                return new AuthResult { Success = true };
            }
            else
            {
                _isAppPasswordSession = false;
                _currentAuthState = AuthState.Failed;
                _lastLoginSuccess = false;
                _lastLoginError = "App Password login failed.";
                EmitSignal(SignalName.LoginStateChanged, (int)AuthState.Failed, "App Password login failed.");
                EmitSignal(SignalName.LoginFailed, "App Password login failed.");
                return new AuthResult { Success = false, ErrorMessage = "App Password login failed." };
            }
        }
        catch (OperationCanceledException)
        {
            _isAppPasswordSession = false;
            if (!GodotObject.IsInstanceValid(this)) return new AuthResult { Success = false, ErrorMessage = "Node disposed" };
            if (_loginCts == cts)
            {
                _currentAuthState = AuthState.Canceled;
                _lastLoginSuccess = false;
                _lastLoginError = "Login canceled by user or timed out.";
                EmitSignal(SignalName.LoginStateChanged, (int)AuthState.Canceled, "Login canceled by user or timed out.");
                EmitSignal(SignalName.LoginFailed, "Login canceled by user or timed out.");
            }
            return new AuthResult { Success = false, ErrorMessage = "Login canceled by user or timed out." };
        }
        catch (Exception ex)
        {
            _isAppPasswordSession = false;
            if (!GodotObject.IsInstanceValid(this)) return new AuthResult { Success = false, ErrorMessage = "Node disposed" };
            _log.Err($"RunAppPasswordFlow exception: {ex.Message}");
            if (_loginCts == cts)
            {
                _currentAuthState = AuthState.Failed;
                _lastLoginSuccess = false;
                _lastLoginError = ex.Message;
                EmitSignal(SignalName.LoginStateChanged, (int)AuthState.Failed, $"Login error: {ex.Message}");
                EmitSignal(SignalName.LoginFailed, $"Login error: {ex.Message}");
            }
            return new AuthResult { Success = false, ErrorMessage = ex.Message };
        }
        finally
        {
            if (_loginCts == cts)
            {
                _loginCts = null;
            }
            cts.Dispose();
        }
    }

    /// <summary>
    /// Initiates a new OAuth login flow for the specified handle.
    /// The result will be signaled via LoginSucceeded or LoginFailed.
    /// Opens the user's default browser for authentication.
    /// Check LastLoginSuccess and LastLoginError properties for the result.
    /// </summary>
    /// <param name="handle">The user's Bluesky handle (e.g., user.bsky.social). If empty, uses the configured client handle.</param>
    public async Task<AuthResult> LoginOAuth(string handle)
    {
        if (_currentAuthState == AuthState.LoadingSession || _currentAuthState == AuthState.WaitingBrowser)
        {
            _log.Print("A login attempt is already in progress.");
            return new AuthResult { Success = false, ErrorMessage = "A login attempt is already in progress." };
        }
        CancelLogin();

        var config = AuthConfig ?? new BlueskyAuthConfig();
        string targetHandle = string.IsNullOrWhiteSpace(handle) ? config.ClientHandle : handle;
        return await RunOAuthFlow(targetHandle, config.TimeoutSeconds);
    }

    /// <summary>
    /// GDScript wrapper for LoginOAuth. 
    /// Emits LoginSucceeded or LoginFailed signals upon completion.
    /// </summary>
    public async void StartLoginOAuth(string handle = "")
    {
        await LoginOAuth(handle);
    }

    /// <summary>
    /// GDScript wrapper for LoginAppPassword.
    /// Emits LoginSucceeded or LoginFailed signals upon completion.
    /// </summary>
    public async void StartLoginAppPassword(string handle, string appPassword)
    {
        await LoginAppPassword(handle, appPassword);
    }

    /// <summary>
    /// Aborts an in-progress login flow.
    /// Safe to call even if no login is in progress.
    /// </summary>
    public void CancelLogin()
    {
        try
        {
            if (_loginCts != null)
            {
                if (!_loginCts.IsCancellationRequested)
                {
                    _log.Print("Canceling login flow...");
                    _loginCts.Cancel();
                }

                // Note: We don't dispose here because the async flow's 'finally' block
                // is responsible for disposing its own CancellationTokenSource.
            }
        }
        catch (ObjectDisposedException)
        {
            // Ignored if already disposed
        }
    }

    /// <summary>
    /// Clears local session state and removes persisted credentials.
    /// Emits LoggedOut signal when complete.
    /// </summary>
    public void Logout()
    {
        _isAppPasswordSession = false;
        _log.Print("Logging out and clearing session...");
        _agent.Logout();
        _sessionManager.ClearSession();
        _currentAuthState = AuthState.None;
        _lastLoginSuccess = null;
        _lastLoginError = null;
        EmitSignal(SignalName.LoggedOut);
        EmitSignal(SignalName.LoginStateChanged, (int)AuthState.None, "Logged out.");
    }

    /// <summary>
    /// Gets a network token safely, returning CancellationToken.None if disposed.
    /// </summary>
    internal CancellationToken GetSafeNetworkToken()
    {
        try
        {
            return _networkCts?.Token ?? CancellationToken.None;
        }
        catch (ObjectDisposedException)
        {
            return CancellationToken.None;
        }
    }
}

