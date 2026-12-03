#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MuWinGL;

/// <summary>
/// Checks Aliyun OSS version.json on Windows startup and performs a seamless,
/// lightweight hot-update (preserving Data/ and local settings) before relaunching MuMono.exe.
/// </summary>
internal static class WindowsAutoUpdater
{
    private const string DefaultManifestUrl = "https://luopeng.oss-cn-beijing.aliyuncs.com/mobile/version.json";
    private const string LocalVersionFileName = "win_version.txt";
    private const int EmbeddedBuildVersionCode = 201;

    private sealed class RemoteVersionManifest
    {
        [JsonPropertyName("winVersionCode")]
        public int WinVersionCode { get; set; }

        [JsonPropertyName("winPatchUrl")]
        public string? WinPatchUrl { get; set; }

        [JsonPropertyName("winUrl")]
        public string? WinUrl { get; set; }
    }

    public static bool TryRunAutoUpdate(string[] args)
    {
        try
        {
            foreach (string arg in args)
            {
                if (string.Equals(arg, "--skip-update", StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            if (Environment.GetEnvironmentVariable("MU_STRESS") == "1")
                return false;

            string appDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string exePath = Environment.ProcessPath ?? Path.Combine(appDir, "MuMono.exe");
            if (!File.Exists(exePath))
                return false;

            if (appDir.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                return false;

            int localCode = ReadLocalVersionCode(appDir);
            string manifestUrl = ReadManifestUrlFromAppSettings(appDir) ?? DefaultManifestUrl;

            RemoteVersionManifest? remote = FetchManifestSync(manifestUrl);
            if (remote == null)
                return false;

            int remoteCode = remote.WinVersionCode;
            string? downloadUrl = !string.IsNullOrWhiteSpace(remote.WinPatchUrl)
                ? remote.WinPatchUrl
                : remote.WinUrl;

            if (remoteCode <= localCode || string.IsNullOrWhiteSpace(downloadUrl))
                return false;

            return DownloadAndApplySync(appDir, exePath, remoteCode, downloadUrl);
        }
        catch
        {
            return false;
        }
    }

    private static int ReadLocalVersionCode(string appDir)
    {
        try
        {
            string verFile = Path.Combine(appDir, LocalVersionFileName);
            if (File.Exists(verFile))
            {
                string raw = File.ReadAllText(verFile, Encoding.UTF8).Trim();
                if (int.TryParse(raw, out int parsed) && parsed > 0)
                    return parsed;
            }
        }
        catch { }

        return EmbeddedBuildVersionCode;
    }

    private static string? ReadManifestUrlFromAppSettings(string appDir)
    {
        try
        {
            string path = Path.Combine(appDir, "appsettings.json");
            if (!File.Exists(path))
                return null;

            using var doc = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
            if (doc.RootElement.TryGetProperty("MuOnlineSettings", out var settings) &&
                settings.TryGetProperty("MobileUpdateManifestUrl", out var urlProp))
            {
                string? url = urlProp.GetString();
                if (!string.IsNullOrWhiteSpace(url))
                    return url;
            }
        }
        catch { }

        return null;
    }

    private static RemoteVersionManifest? FetchManifestSync(string manifestUrl)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("MuMono-WinGLUpdater/1.0");
        string sep = manifestUrl.Contains('?') ? "&" : "?";
        string url = $"{manifestUrl}{sep}t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
        string json = http.GetStringAsync(url).GetAwaiter().GetResult();
        return JsonSerializer.Deserialize<RemoteVersionManifest>(json);
    }

    private static bool DownloadAndApplySync(string appDir, string exePath, int remoteCode, string downloadUrl)
    {
        string stageRoot = Path.Combine(appDir, "_update_stage");
        string zipPath = Path.Combine(stageRoot, "update.zip");
        string extractDir = Path.Combine(stageRoot, "files");

        try
        {
            if (Directory.Exists(stageRoot))
                Directory.Delete(stageRoot, recursive: true);
            Directory.CreateDirectory(extractDir);

            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("MuMono-WinGLUpdater/1.0");
            string sep = downloadUrl.Contains('?') ? "&" : "?";
            string url = $"{downloadUrl}{sep}v={remoteCode}";

            using var resp = http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
            resp.EnsureSuccessStatusCode();
            using (var src = resp.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
            using (var dst = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
            {
                src.CopyTo(dst);
            }

            ZipFile.ExtractToDirectory(zipPath, extractDir, overwriteFiles: true);
            string stagedLocal = Path.Combine(extractDir, "appsettings.local.json");
            if (File.Exists(stagedLocal))
                File.Delete(stagedLocal);
            File.WriteAllText(Path.Combine(extractDir, LocalVersionFileName), remoteCode.ToString(), new UTF8Encoding(false));

            int pid = Environment.ProcessId;
            string scriptPath = Path.Combine(Path.GetTempPath(), $"mumono_gl_update_{pid}.cmd");
            string script = $"""
@echo off
chcp 65001 >nul
:waitloop
tasklist /FI "PID eq {pid}" 2>nul | find "{pid}" >nul
if not errorlevel 1 (
    timeout /t 1 /nobreak >nul
    goto waitloop
)
xcopy "{extractDir}\*" "{appDir}\" /E /Y /I /Q >nul
rmdir /S /Q "{stageRoot}" >nul 2>&1
start "" "{exePath}" --skip-update
del "%~f0" >nul 2>&1
""";
            File.WriteAllText(scriptPath, script, new UTF8Encoding(false));

            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"\"{scriptPath}\"\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
            return true;
        }
        catch
        {
            try
            {
                if (Directory.Exists(stageRoot))
                    Directory.Delete(stageRoot, recursive: true);
            }
            catch { }
            return false;
        }
    }
}
