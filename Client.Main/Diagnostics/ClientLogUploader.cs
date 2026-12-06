using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Client.Main.Controls.UI;
using Microsoft.Extensions.Logging;

namespace Client.Main.Diagnostics
{
    public readonly record struct LogUploadResult(bool Ok, string ReportId, string Message);

    /// <summary>
    /// Lightweight runtime log ring-buffer + automatic pending-crash uploader + manual one-tap uploader.
    /// Uses JsonObject/JsonDocument (no reflection) so it is 100% AOT and trimming safe on Android/iOS.
    /// </summary>
    public static class ClientLogUploader
    {
        public const string DefaultUploadUrl = "http://47.107.70.67:5018/api/client-logs";
        private const int MaxRingEntries = 350;
        private const int MaxFileReadBytes = 160 * 1024;

        private static readonly object RingLock = new();
        private static readonly Queue<string> RingEntries = new(MaxRingEntries);
        private static readonly HttpClient UploadHttp = new() { Timeout = TimeSpan.FromSeconds(12) };

        private static int _pendingCrashChecked;
        private static int _manualUploadInFlight;

        public static ILoggerProvider LoggerProvider { get; } = new RingBufferLoggerProvider();

        /// <summary>Directory containing local crash/runtime logs (configured by Android/Desktop host).</summary>
        public static string LogDirectory { get; set; }

        /// <summary>Platform-specific device & memory summary callback.</summary>
        public static Func<string> DeviceInfoProvider { get; set; }

        /// <summary>Platform-specific app version callback (e.g. APK versionName/versionCode).</summary>
        public static Func<string> AppVersionProvider { get; set; }

        public static void AddBreadcrumb(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            AppendRingLine($"[{DateTime.Now:HH:mm:ss.fff}] [INFO] [Breadcrumb] {message}");
        }

        private static void AppendRingLine(string line)
        {
            if (string.IsNullOrEmpty(line))
                return;

            if (line.Length > 2000)
                line = line[..2000] + "...";

            lock (RingLock)
            {
                if (RingEntries.Count >= MaxRingEntries)
                    RingEntries.Dequeue();
                RingEntries.Enqueue(line);
            }
        }

        public static string ResolveLogDirectory()
        {
            if (!string.IsNullOrWhiteSpace(LogDirectory))
                return LogDirectory;

            return Path.Combine(AppContext.BaseDirectory, "logs");
        }

        public static string ResolveUploadUrl()
        {
            string configured = MuGame.AppSettings?.ClientLogUploadUrl;
            return string.IsNullOrWhiteSpace(configured) ? DefaultUploadUrl : configured.Trim();
        }

        public static string GetRuntimeLogSnapshot()
        {
            var sb = new StringBuilder(8192);
            lock (RingLock)
            {
                foreach (var line in RingEntries)
                    sb.AppendLine(line);
            }

            // On desktop builds, also append the tail of logs/client.log if present.
            try
            {
                string logDir = ResolveLogDirectory();
                string clientLog = Path.Combine(logDir, "client.log");
                if (File.Exists(clientLog))
                {
                    string tail = ReadTailText(clientLog, 80 * 1024);
                    if (!string.IsNullOrWhiteSpace(tail))
                    {
                        sb.AppendLine();
                        sb.AppendLine("--- client.log (tail) ---");
                        sb.AppendLine(tail);
                    }
                }
            }
            catch
            {
                // Best-effort only.
            }

            return sb.ToString();
        }

        /// <summary>
        /// Checks for un-uploaded crash files from previous runs and silently uploads them in the background.
        /// Never blocks startup or throws unhandled exceptions.
        /// </summary>
        public static void TriggerPendingCrashUploadInBackground()
        {
            if (Interlocked.Exchange(ref _pendingCrashChecked, 1) != 0)
                return;

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(3500).ConfigureAwait(false);
                    await UploadPendingCrashFilesAsync().ConfigureAwait(false);
                }
                catch
                {
                    // Silent background operation.
                }
            });
        }

        private static async Task UploadPendingCrashFilesAsync()
        {
            string logDir = ResolveLogDirectory();
            if (string.IsNullOrWhiteSpace(logDir) || !Directory.Exists(logDir))
                return;

            // 1. Android per-crash files: MuAndroid_crash_*.txt (rename to *.txt.uploaded once sent)
            string[] androidCrashes = Array.Empty<string>();
            try
            {
                androidCrashes = Directory.GetFiles(logDir, "MuAndroid_crash_*.txt")
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .Take(2)
                    .ToArray();
            }
            catch { }

            foreach (string crashFile in androidCrashes)
            {
                try
                {
                    string content = ReadTailText(crashFile, MaxFileReadBytes);
                    if (string.IsNullOrWhiteSpace(content))
                        continue;

                    var res = await PostLogAsync(
                        trigger: "auto-crash",
                        note: $"Auto-uploaded previous crash file: {Path.GetFileName(crashFile)}",
                        crashLog: content,
                        runtimeLog: GetRuntimeLogSnapshot()).ConfigureAwait(false);

                    if (res.Ok)
                    {
                        try
                        {
                            string donePath = crashFile + ".uploaded";
                            if (File.Exists(donePath)) File.Delete(donePath);
                            File.Move(crashFile, donePath);
                        }
                        catch { }
                    }
                }
                catch
                {
                    // Ignore and retry next launch.
                }
            }

            // 2. Desktop crash.log (track last uploaded UTC timestamp via marker file)
            try
            {
                string desktopCrash = Path.Combine(logDir, "crash.log");
                if (File.Exists(desktopCrash))
                {
                    string marker = Path.Combine(logDir, ".crash_uploaded_utc");
                    DateTime lastWrite = File.GetLastWriteTimeUtc(desktopCrash);
                    DateTime lastSent = DateTime.MinValue;
                    if (File.Exists(marker) &&
                        long.TryParse(File.ReadAllText(marker).Trim(), out long ticks))
                    {
                        lastSent = new DateTime(ticks, DateTimeKind.Utc);
                    }

                    if (lastWrite > lastSent)
                    {
                        string content = ReadTailText(desktopCrash, MaxFileReadBytes);
                        if (!string.IsNullOrWhiteSpace(content))
                        {
                            string prevClientLog = string.Empty;
                            string prevPath = Path.Combine(logDir, "client.prev.log");
                            if (File.Exists(prevPath))
                                prevClientLog = ReadTailText(prevPath, 80 * 1024);

                            var res = await PostLogAsync(
                                trigger: "auto-crash",
                                note: "Auto-uploaded desktop crash.log",
                                crashLog: content,
                                runtimeLog: prevClientLog).ConfigureAwait(false);

                            if (res.Ok)
                            {
                                try { File.WriteAllText(marker, lastWrite.Ticks.ToString()); } catch { }
                            }
                        }
                    }
                }
            }
            catch
            {
                // Best-effort only.
            }
        }

        /// <summary>
        /// Triggered by in-game UI buttons ("上传诊断日志"). Shows a modal dialog with the result & report ID.
        /// </summary>
        public static void UploadManualFromUi(string sourceTag = "manual")
        {
            if (Interlocked.Exchange(ref _manualUploadInFlight, 1) != 0)
            {
                MessageWindow.Show("正在上传诊断日志，请稍候...");
                return;
            }

            AddBreadcrumb($"Manual log upload triggered from {sourceTag}");
            _ = Task.Run(async () =>
            {
                try
                {
                    string latestCrash = ReadLatestCrashForContext();
                    string runtimeLog = GetRuntimeLogSnapshot();
                    var res = await PostLogAsync(
                        trigger: "manual",
                        note: $"Manual upload from {sourceTag}",
                        crashLog: latestCrash,
                        runtimeLog: runtimeLog).ConfigureAwait(false);

                    MuGame.ScheduleOnMainThread(() =>
                    {
                        if (res.Ok)
                        {
                            MessageWindow.Show(
                                $"诊断日志上传成功！\n\n日志编号：{res.ReportId}\n\n请将该编号发给管理员，方便快速定位问题。");
                        }
                        else
                        {
                            MessageWindow.Show($"诊断日志上传失败：\n{res.Message}\n\n请检查网络后重试。");
                        }
                    });
                }
                catch (Exception ex)
                {
                    MuGame.ScheduleOnMainThread(() =>
                    {
                        MessageWindow.Show($"诊断日志上传失败：\n{ex.Message}");
                    });
                }
                finally
                {
                    Interlocked.Exchange(ref _manualUploadInFlight, 0);
                }
            });
        }

        public static async Task<LogUploadResult> PostLogAsync(
            string trigger,
            string note,
            string crashLog,
            string runtimeLog)
        {
            string url = ResolveUploadUrl();
            var payload = new JsonObject
            {
                ["platform"] = GetPlatformName(),
                ["appVersion"] = GetAppVersion(),
                ["trigger"] = trigger ?? "manual",
                ["account"] = GetCurrentAccountName(),
                ["character"] = GetCurrentCharacterName(),
                ["device"] = GetDeviceSummary(),
                ["gameState"] = MuGame.Instance?.GetDiagnosticSummary() ?? "unavailable",
                ["note"] = note ?? string.Empty,
                ["crashLog"] = crashLog ?? string.Empty,
                ["runtimeLog"] = runtimeLog ?? string.Empty
            };

            string json = payload.ToJsonString();
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var response = await UploadHttp.PostAsync(url, content).ConfigureAwait(false);
            string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                string errMsg = TryReadJsonString(body, "message") ?? $"HTTP {(int)response.StatusCode}";
                return new LogUploadResult(false, string.Empty, errMsg);
            }

            string reportId = TryReadJsonString(body, "reportId") ?? "OK";
            string msg = TryReadJsonString(body, "message") ?? "上传成功";
            return new LogUploadResult(true, reportId, msg);
        }

        private static string ReadLatestCrashForContext()
        {
            try
            {
                string logDir = ResolveLogDirectory();
                if (string.IsNullOrWhiteSpace(logDir) || !Directory.Exists(logDir))
                    return string.Empty;

                var candidate = Directory.EnumerateFiles(logDir, "*crash*")
                    .Where(f => !f.EndsWith(".crash_uploaded_utc", StringComparison.OrdinalIgnoreCase))
                    .Select(f => new FileInfo(f))
                    .OrderByDescending(fi => fi.LastWriteTimeUtc)
                    .FirstOrDefault();

                if (candidate == null || !candidate.Exists)
                    return string.Empty;

                return $"[File: {candidate.Name}, UTC: {candidate.LastWriteTimeUtc:yyyy-MM-dd HH:mm:ss}]\n" +
                       ReadTailText(candidate.FullName, 100 * 1024);
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string ReadTailText(string filePath, int maxBytes)
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (fs.Length <= 0)
                return string.Empty;

            if (fs.Length > maxBytes)
                fs.Seek(-maxBytes, SeekOrigin.End);

            using var reader = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }

        private static string TryReadJsonString(string json, string propertyName)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty(propertyName, out var prop) &&
                    prop.ValueKind == JsonValueKind.String)
                {
                    return prop.GetString();
                }
            }
            catch { }
            return null;
        }

        private static string GetPlatformName()
        {
            if (OperatingSystem.IsAndroid()) return "Android";
            if (OperatingSystem.IsIOS()) return "iOS";
            if (OperatingSystem.IsWindows()) return "Windows";
            if (OperatingSystem.IsMacOS()) return "macOS";
            if (OperatingSystem.IsLinux()) return "Linux";
            return "Unknown";
        }

        private static string GetAppVersion()
        {
            try
            {
                string custom = AppVersionProvider?.Invoke();
                if (!string.IsNullOrWhiteSpace(custom))
                    return custom;

                var asm = typeof(MuGame).Assembly;
                string infoVer = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
                if (!string.IsNullOrWhiteSpace(infoVer))
                    return infoVer;
                return asm.GetName().Version?.ToString() ?? "unknown";
            }
            catch
            {
                return "unknown";
            }
        }

        private static string GetDeviceSummary()
        {
            try
            {
                string custom = DeviceInfoProvider?.Invoke();
                if (!string.IsNullOrWhiteSpace(custom))
                    return custom;

                long managedMb = GC.GetTotalMemory(false) / (1024 * 1024);
                return $"{RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture}), CPU={Environment.ProcessorCount}, ManagedMem={managedMb}MB";
            }
            catch
            {
                return "unknown";
            }
        }

        private static string GetCurrentAccountName()
        {
            try
            {
                string saved = MuGame.AppSettings?.QuickLogin?.Username;
                return string.IsNullOrWhiteSpace(saved) ? string.Empty : saved.Trim();
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string GetCurrentCharacterName()
        {
            try
            {
                string name = MuGame.Network?.GetCharacterState()?.Name;
                return string.IsNullOrWhiteSpace(name) ? string.Empty : name.Trim();
            }
            catch
            {
                return string.Empty;
            }
        }

        private sealed class RingBufferLoggerProvider : ILoggerProvider
        {
            public ILogger CreateLogger(string categoryName) => new RingBufferLogger(categoryName);
            public void Dispose() { }
        }

        private sealed class RingBufferLogger : ILogger
        {
            private readonly string _category;
            private readonly bool _captureInfo;

            public RingBufferLogger(string category)
            {
                _category = category ?? string.Empty;
                _captureInfo =
                    _category.StartsWith("Client.Main.MuGame", StringComparison.Ordinal) ||
                    _category.StartsWith("Client.Main.Scenes", StringComparison.Ordinal) ||
                    _category.StartsWith("Client.Main.Networking", StringComparison.Ordinal) ||
                    _category.StartsWith("Client.Main.Controls.WorldControl", StringComparison.Ordinal);
            }

            public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

            public bool IsEnabled(LogLevel logLevel)
            {
                if (logLevel >= LogLevel.Warning)
                    return true;
                return _captureInfo && logLevel == LogLevel.Information;
            }

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception exception,
                Func<TState, Exception, string> formatter)
            {
                if (!IsEnabled(logLevel) || formatter == null)
                    return;

                string msg = formatter(state, exception);
                string shortCat = _category;
                int dot = shortCat.LastIndexOf('.');
                if (dot >= 0 && dot + 1 < shortCat.Length)
                    shortCat = shortCat[(dot + 1)..];

                string line = exception == null
                    ? $"[{DateTime.Now:HH:mm:ss.fff}] [{logLevel}] [{shortCat}] {msg}"
                    : $"[{DateTime.Now:HH:mm:ss.fff}] [{logLevel}] [{shortCat}] {msg} | {exception.GetType().Name}: {exception.Message}";
                AppendRingLine(line);
            }

            private sealed class NullScope : IDisposable
            {
                public static readonly NullScope Instance = new();
                public void Dispose() { }
            }
        }
    }
}
