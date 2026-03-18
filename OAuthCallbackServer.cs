using System;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using BadGodotSky;
using Godot;

namespace BadGodotSky;

/// <summary>
/// Encapsulates the parsed parameters returned from the OAuth authorization provider via the loopback redirect.
/// </summary>
public record OAuthCallbackResult(string Code, string State, string Error, string ErrorDescription)
{
    public bool IsError => !string.IsNullOrEmpty(Error) || string.IsNullOrEmpty(Code) || string.IsNullOrEmpty(State);

    public static OAuthCallbackResult Parse(string query)
    {
        string code = null, state = null, error = null, errorDescription = null;
        if (string.IsNullOrEmpty(query)) return new OAuthCallbackResult(code, state, error, errorDescription);

        if (query.StartsWith('?')) query = query[1..];

        var pairs = query.Split('&', StringSplitOptions.RemoveEmptyEntries);
        foreach (var pair in pairs)
        {
            var kv = pair.Split('=', 2);
            if (kv.Length == 2)
            {
                var key = Uri.UnescapeDataString(kv[0]);
                var value = Uri.UnescapeDataString(kv[1]);

                switch (key)
                {
                    case "code": code = value; break;
                    case "state": state = value; break;
                    case "error": error = value; break;
                    case "error_description": errorDescription = value; break;
                }
            }
        }

        return new OAuthCallbackResult(code, state, error, errorDescription);
    }
}

/// <summary>
/// Provides a local loopback HTTP server to receive the authorization response during the OAuth 2.0 PKCE flow.
/// </summary>
public class OAuthCallbackServer(BlueskyAuthConfig config) : IDisposable
{
    private HttpListener _listener;
    private readonly BlueskyAuthConfig _config = config;

    public string Start()
    {
        const int maxAttempts = 10;
        int[] fixedPorts = _config?.FallbackPorts ?? new[] { 51234, 8080 };
        Random random = new();

        for (int i = 0; i < maxAttempts; i++)
        {
            _listener = new HttpListener();

            int port;
            if (i < fixedPorts.Length)
            {
                port = fixedPorts[i];
            }
            else
            {
                // Utilize ephemeral ports if preferred static ports are bound by other local processes.
                port = random.Next(49152, 65535);
            }

            string redirectUriStr = $"http://127.0.0.1:{port}/";
            _listener.Prefixes.Add(redirectUriStr);

            try
            {
                _listener.Start();
                return redirectUriStr;
            }
            catch (HttpListenerException)
            {
                _listener.Close();
                _listener = null;

                // Provide a brief window for the OS to release socket resources before retrying bind.
                Thread.Sleep(100);
            }
        }

        throw new Exception("Unable to find an open port for the local login server. Please check your firewall or network settings.");
    }

    public async Task<string> WaitForCallbackAsync(CancellationToken token)
    {
        if (_listener == null || !_listener.IsListening)
        {
            throw new InvalidOperationException("OAuthCallbackServer is not running.");
        }

        try
        {
            while (true)
            {
                // Bypassing HttpListener.GetContextAsync's lack of native cancellation support.
                // Awaiting Task.WhenAny with a delay tied to the cancellation token forces early return upon cancellation.
                var contextTask = _listener.GetContextAsync();

                // Suppress exceptions arising from listener disposal during a pending GetContextAsync call to avoid unobserved task faults.
                _ = contextTask.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);

                var completedTask = await Task.WhenAny(contextTask, Task.Delay(Timeout.Infinite, token));

                token.ThrowIfCancellationRequested();

                var context = await contextTask;

                // Ignore browser favicon requests that might hijack the single-use listener.
                if (context.Request.Url?.AbsolutePath.EndsWith("favicon.ico", StringComparison.OrdinalIgnoreCase) == true)
                {
                    try
                    {
                        context.Response.StatusCode = 404;
                        context.Response.Close();
                    }
                    catch
                    {
                        // Ignore connection errors on early close
                    }
                    continue;
                }

                // Extract the authorization code and state parameters appended by the authorization server.
                string callbackData = context.Request.Url?.Query ?? string.Empty;

                var parsed = OAuthCallbackResult.Parse(callbackData);
                if (!string.IsNullOrEmpty(parsed.Error))
                {
                    GD.PrintErr($"OAuth error: {parsed.Error} - {parsed.ErrorDescription}");
                }
                else if (string.IsNullOrEmpty(parsed.Code) || string.IsNullOrEmpty(parsed.State))
                {
                    GD.PrintErr("OAuth error: missing code or state");
                }

                await SendBrowserResponse(context.Response, parsed, token);

                return callbackData;
            }
        }
        finally
        {
            Stop();
        }
    }

    /// <summary>
    /// Serves an embedded HTML response to the user's browser confirming the authentication status.
    /// </summary>
    private static async Task SendBrowserResponse(HttpListenerResponse response, OAuthCallbackResult parsedResult, CancellationToken token)
    {
        try
        {
            bool isError = parsedResult.IsError;

            // Use a C# raw string literal to embed the HTML directly.
            // This prevents issues where Godot doesn't export .html files in the .pck by default.
            string responseString = """
<!doctype html>
<html>
    <head>
        <title>{{PAGE_TITLE}}</title>
        <style>
            body { background-color: #1e1e2e; color: #cdd6f4; font-family: 'Segoe UI', Tahoma, Geneva, Verdana, sans-serif; display: flex; flex-direction: column; align-items: center; justify-content: center; height: 100vh; margin: 0; }
            .container { background-color: #313244; padding: 40px; border-radius: 12px; box-shadow: 0 4px 15px rgba(0,0,0,0.3); text-align: center; }
            h1 { color: {{HEADER_COLOR}}; margin-top: 0; }
            p { font-size: 1.1em; color: #bac2de; }
        </style>
    </head>
    <body>
        <div class="container">
            <h1>{{HEADER_TEXT}}</h1>
            <p>{{BODY_TEXT}}</p>
            <p>{{FOOTER_TEXT}}</p>
        </div>
    </body>
</html>
""";

            responseString = responseString
                .Replace("{{PAGE_TITLE}}", isError ? "Login Failed" : "Login Successful")
                .Replace("{{HEADER_COLOR}}", isError ? "#f38ba8" : "#a6e3a1")
                .Replace("{{HEADER_TEXT}}", isError ? "Authorization Failed!" : "Authorization Successful!")
                .Replace("{{BODY_TEXT}}", isError ? "You denied the request or an error occurred." : "Atmospheric Scavengers has been linked successfully.")
                .Replace("{{FOOTER_TEXT}}", "You can safely close this browser window and return to the game.");

            byte[] buffer = Encoding.UTF8.GetBytes(responseString);
            response.ContentLength64 = buffer.Length;

            using var responseOutput = response.OutputStream;
            await responseOutput.WriteAsync(buffer, token);
        }
        catch
        {
            // Ignore write failures resulting from the browser aggressively closing the connection.
        }
        finally
        {
            try
            {
                response.Close();
            }
            catch
            {
                // Safely ignore errors from already closed/aborted connections
            }
        }
    }

    public void Stop()
    {
        try
        {
            if (_listener != null)
            {
                if (_listener.IsListening)
                {
                    _listener.Stop();
                }
                _listener.Close();
                _listener = null;
            }
        }
        catch
        {
            // Ignored if already closed or disposed
            _listener = null;
        }
    }

    public void Dispose()
    {
        Stop();
        GC.SuppressFinalize(this);
    }
}
