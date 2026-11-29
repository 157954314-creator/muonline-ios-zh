#nullable enable
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MuWinDX;

/// <summary>
/// Checks Aliyun OSS version.json on Windows startup and performs a seamless,
/// lightweight hot-update (preserving Data/ and local settings) before relaunching MuMono.exe.
/// </summary>
internal static class WindowsAutoUpdater
{
    private const string DefaultManifestUrl = "https://luopeng.oss-cn-beijing.aliyuncs.com/mobile/version.json";
    private const string LocalVersionFileName = "win_version.txt";
    private const int EmbeddedBuildVersionCode = 51;

    private sealed class RemoteVersionManifest
    {
        [JsonPropertyName("versionCode")]
        public int VersionCode { get; set; }

        [JsonPropertyName("versionName")]
        public string? VersionName { get; set; }

        [JsonPropertyName("winVersionCode")]
        public int WinVersionCode { get; set; }

        [JsonPropertyName("winPatchUrl")]
        public string? WinPatchUrl { get; set; }

        [JsonPropertyName("winUrl")]
        public string? WinUrl { get; set; }

        [JsonPropertyName("notes")]
        public string? Notes { get; set; }
    }

    /// <summary>
    /// Returns true if an update was downloaded and a self-relaunch script was launched
    /// (caller should exit immediately without starting MuGame).
    /// </summary>
    public static bool TryRunAutoUpdate(string[] args)
    {
        try
        {
            // Avoid infinite loop if we just relaunched after applying an update
            foreach (string arg in args)
            {
                if (string.Equals(arg, "--skip-update", StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            string appDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string exePath = Environment.ProcessPath ?? Path.Combine(appDir, "MuMono.exe");
            if (!File.Exists(exePath))
                return false;

            // Skip auto-update when running inside Visual Studio / dotnet build bin folder
            if (appDir.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                return false;

            int localCode = ReadLocalVersionCode(appDir);
            string manifestUrl = ReadManifestUrlFromAppSettings(appDir) ?? DefaultManifestUrl;

            RemoteVersionManifest? remote = FetchManifestSync(manifestUrl);
            if (remote == null)
                return false;

            int remoteCode = remote.WinVersionCode > 0 ? remote.WinVersionCode : remote.VersionCode;
            string? downloadUrl = !string.IsNullOrWhiteSpace(remote.WinPatchUrl)
                ? remote.WinPatchUrl
                : remote.WinUrl;

            if (remoteCode <= localCode || string.IsNullOrWhiteSpace(downloadUrl))
                return false;

            return DownloadAndApplyWithUi(appDir, exePath, remote, remoteCode, downloadUrl);
        }
        catch
        {
            // Never block game launch if update check fails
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
                string raw = File.ReadAllText(verFile).Trim();
                if (int.TryParse(raw, out int parsed) && parsed > 0)
                    return Math.Max(parsed, EmbeddedBuildVersionCode);
            }
        }
        catch { }

        return EmbeddedBuildVersionCode;
    }

    private static string? ReadManifestUrlFromAppSettings(string appDir)
    {
        try
        {
            string cfgPath = Path.Combine(appDir, "appsettings.json");
            if (!File.Exists(cfgPath))
                return null;

            using var doc = JsonDocument.Parse(File.ReadAllText(cfgPath));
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
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("MuMono-WinUpdater/1.0");
            string sep = manifestUrl.Contains('?') ? "&" : "?";
            string json = http.GetStringAsync($"{manifestUrl}{sep}t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}")
                .GetAwaiter().GetResult();
            return JsonSerializer.Deserialize<RemoteVersionManifest>(json);
        }
        catch
        {
            return null;
        }
    }

    private static bool DownloadAndApplyWithUi(
        string appDir,
        string exePath,
        RemoteVersionManifest remote,
        int remoteCode,
        string downloadUrl)
    {
        bool applied = false;
        using var cts = new CancellationTokenSource();

        string verDisplay = string.IsNullOrWhiteSpace(remote.VersionName)
            ? $"v1.0.{remoteCode}"
            : $"v{remote.VersionName}";

        using var form = new Form
        {
            Text = $"MuMono 自动更新 ({verDisplay})",
            Width = 460,
            Height = 205,
            StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = Color.FromArgb(18, 20, 28),
            ForeColor = Color.FromArgb(238, 232, 218),
            TopMost = true
        };

        var titleLabel = new Label
        {
            Text = $"发现新版本 {verDisplay}，正在自动更新...",
            Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(242, 202, 102),
            Location = new Point(20, 16),
            Size = new Size(405, 24)
        };

        var notesLabel = new Label
        {
            Text = string.IsNullOrWhiteSpace(remote.Notes)
                ? "正在下载最新更新包（不会清除游戏资源与配置）..."
                : remote.Notes.Trim(),
            Font = new Font("Microsoft YaHei UI", 8.5f),
            ForeColor = Color.FromArgb(200, 205, 215),
            Location = new Point(20, 44),
            Size = new Size(405, 42)
        };

        var progressBar = new ProgressBar
        {
            Location = new Point(20, 94),
            Size = new Size(405, 22),
            Minimum = 0,
            Maximum = 100,
            Style = ProgressBarStyle.Continuous
        };

        var statusLabel = new Label
        {
            Text = "正在连接更新服务器...",
            Font = new Font("Microsoft YaHei UI", 8.5f),
            ForeColor = Color.FromArgb(175, 185, 200),
            Location = new Point(20, 124),
            Size = new Size(310, 22)
        };

        var cancelBtn = new Button
        {
            Text = "跳过本次",
            Location = new Point(340, 120),
            Size = new Size(85, 28),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(40, 44, 56),
            ForeColor = Color.White
        };
        cancelBtn.Click += (_, _) =>
        {
            cts.Cancel();
            form.Close();
        };

        form.Controls.Add(titleLabel);
        form.Controls.Add(notesLabel);
        form.Controls.Add(progressBar);
        form.Controls.Add(statusLabel);
        form.Controls.Add(cancelBtn);

        form.Shown += async (_, _) =>
        {
            string stageRoot = Path.Combine(appDir, "_update_stage");
            string zipPath = Path.Combine(stageRoot, "update.zip");
            string extractDir = Path.Combine(stageRoot, "files");

            try
            {
                if (Directory.Exists(stageRoot))
                    Directory.Delete(stageRoot, recursive: true);
                Directory.CreateDirectory(extractDir);

                using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("MuMono-WinUpdater/1.0");
                string sep = downloadUrl.Contains('?') ? "&" : "?";
                string url = $"{downloadUrl}{sep}v={remoteCode}";

                using var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token);
                resp.EnsureSuccessStatusCode();

                long total = resp.Content.Headers.ContentLength ?? -1;
                await using (var src = await resp.Content.ReadAsStreamAsync(cts.Token))
                await using (var dst = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, true))
                {
                    byte[] buffer = new byte[65536];
                    long downloaded = 0;
                    var sw = Stopwatch.StartNew();
                    long lastUiMs = 0;
                    int read;
                    while ((read = await src.ReadAsync(buffer, cts.Token)) > 0)
                    {
                        await dst.WriteAsync(buffer.AsMemory(0, read), cts.Token);
                        downloaded += read;
                        if (sw.ElapsedMilliseconds - lastUiMs >= 100)
                        {
                            lastUiMs = sw.ElapsedMilliseconds;
                            double mb = downloaded / 1048576.0;
                            double speed = sw.Elapsed.TotalSeconds > 0.1 ? mb / sw.Elapsed.TotalSeconds : 0;
                            if (total > 0)
                            {
                                int pct = (int)Math.Clamp(downloaded * 100L / total, 0, 100);
                                progressBar.Value = pct;
                                statusLabel.Text = $"已下载 {mb:F1} / {total / 1048576.0:F1} MB ({pct}%)  {speed:F1} MB/s";
                            }
                            else
                            {
                                statusLabel.Text = $"已下载 {mb:F1} MB  {speed:F1} MB/s";
                            }
                        }
                    }
                }

                progressBar.Value = 100;
                statusLabel.Text = "下载完成，正在解压并自动重启游戏...";
                cancelBtn.Enabled = false;

                await Task.Run(() =>
                {
                    ZipFile.ExtractToDirectory(zipPath, extractDir, overwriteFiles: true);
                    // Preserve player's local Data/ and appsettings.local.json unconditionally
                    string stagedLocal = Path.Combine(extractDir, "appsettings.local.json");
                    if (File.Exists(stagedLocal))
                        File.Delete(stagedLocal);
                    File.WriteAllText(Path.Combine(extractDir, LocalVersionFileName), remoteCode.ToString(), new UTF8Encoding(false));
                }, cts.Token);

                LaunchApplyScriptAndExit(appDir, extractDir, stageRoot, exePath);
                applied = true;
                form.Close();
            }
            catch (OperationCanceledException)
            {
                SafeCleanup(stageRoot);
                form.Close();
            }
            catch (Exception ex)
            {
                SafeCleanup(stageRoot);
                statusLabel.Text = $"更新失败：{ex.Message}";
                await Task.Delay(1800);
                if (!form.IsDisposed)
                    form.Close();
            }
        };

        Application.Run(form);
        return applied;
    }

    private static void LaunchApplyScriptAndExit(string appDir, string extractDir, string stageRoot, string exePath)
    {
        int pid = Environment.ProcessId;
        string scriptPath = Path.Combine(Path.GetTempPath(), $"mumono_update_{pid}.cmd");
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
    }

    private static void SafeCleanup(string dir)
    {
        try
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
        catch { }
    }
}
