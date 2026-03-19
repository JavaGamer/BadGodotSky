using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using idunno.AtProto.Authentication;
using Chickensoft.Log;
using Chickensoft.Log.Godot;

namespace BadGodotSky;

public class BSSessionManager
{
    private const string SessionFilePath = "user://bsky_session.json";

    private readonly Log _log = new(nameof(BSSessionManager), new GDWriter());

    private static string GetEncryptionKey()
    {
        // Generates a unique key locked to this device's hardware and specific to this Godot project
        string projectName = ProjectSettings.GetSetting("application/config/name").AsString();
        if (string.IsNullOrWhiteSpace(projectName))
        {
            projectName = "badgodotsky";
        }
        return OS.GetUniqueId() + $"_bsky_{projectName}_salt";
    }

    public void SaveAppPasswordSession(string handle, string appPassword)
    {
        var dict = new Dictionary<string, string>
        {
            { "SchemaVersion", "1" },
            { "SessionType", "AppPassword" },
            { "Handle", handle },
            { "AppPassword", appPassword }
        };

        using var file = FileAccess.OpenEncryptedWithPass(SessionFilePath, FileAccess.ModeFlags.Write, GetEncryptionKey());
        if (file == null)
        {
            _log.Err($"Failed to open session file for writing: {FileAccess.GetOpenError()}");
            return;
        }

        file.StoreString(JsonSerializer.Serialize(dict));
        _log.Print("App password session saved securely to disk.");
    }

    public bool TryLoadAppPasswordSession(out string handle, out string appPassword)
    {
        handle = null;
        appPassword = null;

        if (!FileAccess.FileExists(SessionFilePath))
        {
            return false;
        }

        try
        {
            string jsonText = null;

            using var encryptedFile = FileAccess.OpenEncryptedWithPass(SessionFilePath, FileAccess.ModeFlags.Read, GetEncryptionKey());
            if (encryptedFile != null)
            {
                jsonText = encryptedFile.GetAsText();
            }
            else
            {
                using var unencryptedFile = FileAccess.Open(SessionFilePath, FileAccess.ModeFlags.Read);
                if (unencryptedFile != null)
                {
                    jsonText = unencryptedFile.GetAsText();
                }
            }

            if (string.IsNullOrWhiteSpace(jsonText))
            {
                return false;
            }

            var dict = JsonSerializer.Deserialize<Dictionary<string, string>>(jsonText);

            if (dict != null &&
                dict.TryGetValue("SessionType", out var sessionType) &&
                sessionType == "AppPassword" &&
                dict.TryGetValue("Handle", out handle) &&
                dict.TryGetValue("AppPassword", out appPassword))
            {
                return true;
            }
        }
        catch (Exception ex)
        {
            _log.Err($"Failed to load app password session: {ex}");
        }

        return false;
    }

    public void SaveCredentials(AccessCredentials creds)
    {
        if (creds == null) return;

        var dict = new Dictionary<string, string>
        {
            { "SchemaVersion", "1" },
            { "SessionType", "OAuth" },
            { "Service", creds.Service.ToString() },
            { "AccessJwt", creds.AccessJwt },
            { "RefreshToken", creds.RefreshToken }
        };

        if (creds is DPoPAccessCredentials dpop)
        {
            dict["DPoPProofKey"] = dpop.DPoPProofKey;
            if (dpop.DPoPNonce != null)
            {
                dict["DPoPNonce"] = dpop.DPoPNonce;
            }
        }

        using var file = FileAccess.OpenEncryptedWithPass(SessionFilePath, FileAccess.ModeFlags.Write, GetEncryptionKey());
        if (file == null)
        {
            _log.Err($"Failed to open session file for writing: {FileAccess.GetOpenError()}");
            return;
        }

        file.StoreString(JsonSerializer.Serialize(dict));
        _log.Print($"Session saved securely to disk (DPoP: {creds is DPoPAccessCredentials}).");
    }

    public AccessCredentials LoadCredentials()
    {
        if (!FileAccess.FileExists(SessionFilePath))
        {
            return null;
        }

        try
        {
            string jsonText = null;

            // Try reading as encrypted first
            using var encryptedFile = FileAccess.OpenEncryptedWithPass(SessionFilePath, FileAccess.ModeFlags.Read, GetEncryptionKey());
            if (encryptedFile != null)
            {
                jsonText = encryptedFile.GetAsText();
            }
            else
            {
                // Fallback to unencrypted (for backwards compatibility with previous versions)
                using var unencryptedFile = FileAccess.Open(SessionFilePath, FileAccess.ModeFlags.Read);
                if (unencryptedFile != null)
                {
                    jsonText = unencryptedFile.GetAsText();
                    _log.Print("Loaded unencrypted session file. It will be securely encrypted on the next save.");
                }
            }

            if (string.IsNullOrWhiteSpace(jsonText))
            {
                return null;
            }

            var dict = JsonSerializer.Deserialize<Dictionary<string, string>>(jsonText);

            // Parse schema version for potential future migrations
            dict?.TryGetValue("SchemaVersion", out var schemaVersion);

            if (dict != null &&
                (!dict.TryGetValue("SessionType", out var sessionType) || sessionType == "OAuth") &&
                dict.TryGetValue("Service", out var serviceVal) &&
                !string.IsNullOrWhiteSpace(serviceVal) &&
                dict.TryGetValue("AccessJwt", out var jwtVal) &&
                dict.TryGetValue("RefreshToken", out var refreshVal))
            {
                if (dict.TryGetValue("DPoPProofKey", out var proofKeyVal))
                {
                    dict.TryGetValue("DPoPNonce", out var nonceVal); // DPoPNonce is optional
                    return new DPoPAccessCredentials(
                        new Uri(serviceVal),
                        jwtVal,
                        refreshVal,
                        proofKeyVal,
                        nonceVal
                    );
                }
                else
                {
                    return new AccessCredentials(
                        new Uri(serviceVal),
                        AuthenticationType.OAuth,
                        jwtVal,
                        refreshVal
                    );
                }
            }
        }
        catch (Exception ex)
        {
            _log.Err($"Failed to load session credentials: {ex}");
        }

        return null;
    }

    public void ClearSession()
    {
        if (FileAccess.FileExists(SessionFilePath))
        {
            DirAccess.RemoveAbsolute(SessionFilePath);
            _log.Print("Session file securely deleted.");
        }
    }
}
