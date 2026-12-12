using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Provider;
using Android.Runtime;
using Android.Util;
using Android.Views;
using Client.Data.Texture;
using Client.Main;
using Client.Main.Content;
using Client.Main.Controls.UI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AndroidGameActivity = Microsoft.Xna.Framework.AndroidGameActivity;

namespace MuAndroid
{
    [Activity(
        Label = "@string/app_name",
        MainLauncher = true,
        Icon = "@mipmap/ic_launcher",
        AlwaysRetainTaskState = true,
        LaunchMode = LaunchMode.SingleInstance,
        ScreenOrientation = ScreenOrientation.Landscape,
        ConfigurationChanges =
            ConfigChanges.Orientation |
            ConfigChanges.Keyboard |
            ConfigChanges.KeyboardHidden |
            ConfigChanges.ScreenSize |
            ConfigChanges.SmallestScreenSize |
            ConfigChanges.ScreenLayout |
            ConfigChanges.Density |
            ConfigChanges.UiMode |
            ConfigChanges.FontScale |
            ConfigChanges.Navigation |
            ConfigChanges.LayoutDirection |
            ConfigChanges.Touchscreen)]
    public class MainActivity : AndroidGameActivity
    {
        private static int _globalHandlersRegistered;
        private Client.Main.MuGame _game;
        private View _view;
        private MobileSurfaceSizeCallback _surfaceSizeCallback;

        private sealed class MobileSurfaceSizeCallback : Java.Lang.Object, ISurfaceHolderCallback
        {
            private readonly MainActivity _activity;

            public MobileSurfaceSizeCallback(MainActivity activity)
            {
                _activity = activity;
            }

            public void SurfaceCreated(ISurfaceHolder holder) { }

            public void SurfaceDestroyed(ISurfaceHolder holder) { }

            public void SurfaceChanged(ISurfaceHolder holder, Android.Graphics.Format format, int width, int height)
            {
                _activity.OnMobileSurfaceChanged(width, height);
            }
        }

        /// <summary>
        /// Gets the current MainActivity instance.
        /// </summary>
        public static MainActivity Instance { get; private set; }

        /// <summary>
        /// Actual screen width in pixels (set before game creation).
        /// </summary>
        public static int ScreenWidth { get; private set; }

        /// <summary>
        /// Actual screen height in pixels (set before game creation).
        /// </summary>
        public static int ScreenHeight { get; private set; }

        const int RequestWrite = 101;

        private void RequestLegacyWritePermission()
        {
            if (Build.VERSION.SdkInt >= BuildVersionCodes.M &&
                Build.VERSION.SdkInt <= BuildVersionCodes.P &&
                CheckSelfPermission(Manifest.Permission.WriteExternalStorage)
                    != Permission.Granted)
            {
                RequestPermissions(
                    new[] { Manifest.Permission.WriteExternalStorage },
                    RequestWrite);
            }
        }

        /// <summary>
        /// Gets the real screen size, accounting for navigation bars, notches, etc.
        /// </summary>
        private void DetermineScreenSize()
        {
            try
            {
                if (Build.VERSION.SdkInt >= BuildVersionCodes.R) // Android 11+
                {
                    var windowMetrics = WindowManager.CurrentWindowMetrics;
                    var bounds = windowMetrics.Bounds;
                    ScreenWidth = bounds.Width();
                    ScreenHeight = bounds.Height();
                }
                else
                {
                    var displayMetrics = new DisplayMetrics();

                    // Try to get real metrics (includes nav bar, status bar areas)
                    if (Build.VERSION.SdkInt >= BuildVersionCodes.JellyBeanMr1)
                    {
                        WindowManager.DefaultDisplay.GetRealMetrics(displayMetrics);
                    }
                    else
                    {
                        WindowManager.DefaultDisplay.GetMetrics(displayMetrics);
                    }

                    ScreenWidth = displayMetrics.WidthPixels;
                    ScreenHeight = displayMetrics.HeightPixels;
                }

                // Ensure landscape orientation (width > height)
                if (ScreenHeight > ScreenWidth)
                {
                    (ScreenWidth, ScreenHeight) = (ScreenHeight, ScreenWidth);
                }

                Android.Util.Log.Info("MuAndroid", $"Screen size determined: {ScreenWidth}x{ScreenHeight}");
            }
            catch (Exception ex)
            {
                Android.Util.Log.Error("MuAndroid", $"Failed to determine screen size: {ex.Message}");
                // Fallback
                ScreenWidth = 1920;
                ScreenHeight = 1080;
            }
        }

        private static long ReadTotalRamMb()
        {
            try
            {
                if (!File.Exists("/proc/meminfo"))
                    return 0;
                using var sr = new StreamReader("/proc/meminfo", Encoding.ASCII);
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    if (line.StartsWith("MemTotal:", StringComparison.Ordinal))
                        return ParseProcKb(line) / 1024;
                }
            }
            catch { }
            return 0;
        }

        private void PopulateMobileHardwareProfile()
        {
            try
            {
                long totalRamMb = ReadTotalRamMb();
                int cores = System.Environment.ProcessorCount;
                string socModel = string.Empty;
                if (OperatingSystem.IsAndroidVersionAtLeast(31))
                {
                    try { socModel = Build.SocModel ?? string.Empty; } catch { }
                }
                var hw = new Client.Main.Graphics.MobileDeviceHardwareInfo(
                    totalRamMb,
                    cores,
                    $"{Build.Manufacturer} {Build.Model}".Trim(),
                    Build.Hardware ?? string.Empty,
                    socModel,
                    ScreenWidth,
                    ScreenHeight);
                Client.Main.Graphics.GraphicsQualityManager.SetMobileDeviceHardwareInfo(hw);
                Android.Util.Log.Info("MuAndroid", $"HardwareProfile: {hw} -> AutoTier={Client.Main.Graphics.GraphicsQualityManager.AutoResolvedMobilePreset}");
            }
            catch (Exception ex)
            {
                Android.Util.Log.Warn("MuAndroid", $"PopulateMobileHardwareProfile failed: {ex.Message}");
            }
        }

        private static string ReadProcMemSummary()
        {
            try
            {
                if (!File.Exists("/proc/meminfo"))
                    return string.Empty;

                long totalKb = 0;
                long availKb = 0;
                long freeKb = 0;
                long rssKb = 0;
                using (var sr = new StreamReader("/proc/meminfo", Encoding.ASCII))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (line.StartsWith("MemTotal:", StringComparison.Ordinal))
                            totalKb = ParseProcKb(line);
                        else if (line.StartsWith("MemAvailable:", StringComparison.Ordinal))
                            availKb = ParseProcKb(line);
                        else if (line.StartsWith("MemFree:", StringComparison.Ordinal))
                            freeKb = ParseProcKb(line);

                        if (totalKb > 0 && availKb > 0)
                            break;
                    }
                }

                if (File.Exists("/proc/self/status"))
                {
                    using var sr = new StreamReader("/proc/self/status", Encoding.ASCII);
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (line.StartsWith("VmRSS:", StringComparison.Ordinal))
                        {
                            rssKb = ParseProcKb(line);
                            break;
                        }
                    }
                }

                long effectiveAvail = availKb > 0 ? availKb : freeKb;
                var sb = new StringBuilder(64);
                if (rssKb > 0)
                    sb.Append($", ProcRSS={rssKb / 1024}MB");
                if (totalKb > 0)
                    sb.Append($", SysAvail={effectiveAvail / 1024}/{totalKb / 1024}MB");
                return sb.ToString();
            }
            catch
            {
                return string.Empty;
            }
        }

        private static long ParseProcKb(string line)
        {
            int idx = line.IndexOf(':');
            if (idx < 0)
                return 0;
            int i = idx + 1;
            while (i < line.Length && (line[i] == ' ' || line[i] == '\t'))
                i++;
            long val = 0;
            while (i < line.Length && line[i] >= '0' && line[i] <= '9')
            {
                val = (val * 10) + (line[i] - '0');
                i++;
            }
            return val;
        }

        private void ConfigureCrashLogUploader(string dataRoot)
        {
            try
            {
                string cachedDevicePrefix = $"{Build.Manufacturer} {Build.Brand} {Build.Model} (HW={Build.Hardware}, SDK={(int)Build.VERSION.SdkInt}/{Build.VERSION.Release}";
                string cachedAppVersion = "Android";
                try
                {
                    var pm = PackageManager;
                    if (pm != null && !string.IsNullOrEmpty(PackageName))
                    {
#pragma warning disable CA1422
                        using PackageInfo info = Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu
                            ? pm.GetPackageInfo(PackageName, PackageManager.PackageInfoFlags.Of(0L))
                            : pm.GetPackageInfo(PackageName, 0);
#pragma warning restore CA1422
                        if (info != null)
                        {
                            long code = Build.VERSION.SdkInt >= BuildVersionCodes.P
                                ? info.LongVersionCode
#pragma warning disable CS0618
                                : info.VersionCode;
#pragma warning restore CS0618
                            cachedAppVersion = $"v{info.VersionName} ({code})";
                        }
                    }
                }
                catch { }

                Client.Main.Diagnostics.ClientLogUploader.LogDirectory = Path.Combine(dataRoot, "logs");
                // Pure C# /proc/meminfo & GC stats: zero JNI/Java peer allocations on background heartbeat threads.
                Client.Main.Diagnostics.ClientLogUploader.DeviceInfoProvider = () =>
                {
                    var sb = new StringBuilder(192);
                    sb.Append(cachedDevicePrefix);
                    sb.Append($", Screen={ScreenWidth}x{ScreenHeight})");
                    try
                    {
                        long managedMb = GC.GetTotalMemory(false) / (1024 * 1024);
                        sb.Append($", Managed={managedMb}MB");
                        sb.Append(ReadProcMemSummary());
                    }
                    catch { }
                    return sb.ToString();
                };
                Client.Main.Diagnostics.ClientLogUploader.AppVersionProvider = () => cachedAppVersion;
                Client.Main.Diagnostics.ClientLogUploader.PreviousExitInfoProvider = CollectPreviousExitInfo;

                // Archive any leftover session_active.log from an unclean previous exit BEFORE OnResume can write to it.
                Client.Main.Diagnostics.ClientLogUploader.InitializeSessionBlackbox();
            }
            catch
            {
                // Never block startup.
            }
        }

        private Client.Main.Diagnostics.PreviousExitDiagnostic CollectPreviousExitInfo(long lastReportedTs)
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(30))
                return default;

            try
            {
                if (GetSystemService(Context.ActivityService) is not ActivityManager am)
                    return default;

                var reasons = am.GetHistoricalProcessExitReasons(PackageName, 0, 5);
                if (reasons == null || reasons.Count == 0)
                    return default;

                long newestTs = 0;
                bool shouldAutoUpload = false;
                var sb = new StringBuilder(2048);

                int count = Math.Min(reasons.Count, 3);
                for (int i = 0; i < count; i++)
                {
                    var exit = reasons[i];
                    if (exit == null)
                        continue;

                    long ts = exit.Timestamp;
                    if (i == 0)
                        newestTs = ts;

                    int reasonCode = (int)exit.Reason;
                    int importanceCode = (int)exit.Importance;
                    int status = exit.Status;
                    double pssMb = exit.Pss / 1024.0;
                    double rssMb = exit.Rss / 1024.0;
                    string timeStr = ts > 0
                        ? DateTimeOffset.FromUnixTimeMilliseconds(ts).ToOffset(TimeSpan.FromHours(8)).ToString("yyyy-MM-dd HH:mm:ss zzz")
                        : "unknown";

                    sb.AppendLine($"[{i + 1}] Time={timeStr}, Reason={FormatExitReason(reasonCode)}({reasonCode}), " +
                                  $"Status={FormatSignalStatus(reasonCode, status)}, Importance={FormatImportance(importanceCode)}({importanceCode}), " +
                                  $"PSS={pssMb:F1}MB, RSS={rssMb:F1}MB, Desc={exit.Description ?? ""}");

                    if (i == 0 && ts > lastReportedTs)
                    {
                        // Auto-upload abnormal terminations:
                        // 2=SIGNALED, 3=LOW_MEMORY, 4=CRASH, 5=CRASH_NATIVE, 6=ANR,
                        // 7=INIT_FAILURE, 9=EXCESSIVE_RESOURCE_USAGE, 12=DEPENDENCY_DIED, 14=FREEZER,
                        // or UNKNOWN(0)/OTHER(13) while app was Foreground/Visible (Importance <= 200).
                        shouldAutoUpload = reasonCode is 2 or 3 or 4 or 5 or 6 or 7 or 9 or 12 or 14
                            || ((reasonCode is 0 or 13) && importanceCode > 0 && importanceCode <= 200);

                        string traceExcerpt = ReadExitTraceExcerpt(exit);
                        if (!string.IsNullOrWhiteSpace(traceExcerpt))
                        {
                            sb.AppendLine("--- System Exit Trace Excerpt ---");
                            sb.AppendLine(traceExcerpt);
                        }
                    }
                }

                return new Client.Main.Diagnostics.PreviousExitDiagnostic(
                    HasRecords: true,
                    ShouldAutoUpload: shouldAutoUpload,
                    LatestTimestampMs: newestTs,
                    Summary: sb.ToString());
            }
            catch (Exception ex)
            {
                Android.Util.Log.Warn("MuAndroid", $"CollectPreviousExitInfo failed: {ex.Message}");
                return default;
            }
        }

        private static string ReadExitTraceExcerpt(ApplicationExitInfo exit)
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(30))
                return string.Empty;

            try
            {
                using var stream = exit.TraceInputStream;
                if (stream == null)
                    return string.Empty;

                // Read up to 4 MB so we never truncate Android's protobuf tombstone before log_buffers (field 18) at the end.
                const int MaxBytes = 4 * 1024 * 1024;
                using var ms = new MemoryStream(64 * 1024);
                byte[] chunk = new byte[16 * 1024];
                int read;
                while (ms.Length < MaxBytes && (read = stream.Read(chunk, 0, Math.Min(chunk.Length, MaxBytes - (int)ms.Length))) > 0)
                {
                    ms.Write(chunk, 0, read);
                }

                byte[] buf = ms.ToArray();
                int total = buf.Length;
                if (total <= 0)
                    return string.Empty;

                // Detect plain text (e.g. ANR thread dump) vs binary protobuf tombstone (CRASH_NATIVE on API 31+).
                int sampleLen = Math.Min(total, 512);
                int nonPrintable = 0;
                for (int i = 0; i < sampleLen; i++)
                {
                    byte b = buf[i];
                    if (b == 0 || (b < 32 && b != 9 && b != 10 && b != 13))
                        nonPrintable++;
                }

                if (nonPrintable <= sampleLen / 10)
                {
                    int textCap = Math.Min(total, 64 * 1024);
                    return Encoding.UTF8.GetString(buf, 0, textCap);
                }

                string parsed = ParseAndroidTombstoneProtobuf(buf);
                if (!string.IsNullOrWhiteSpace(parsed))
                    return parsed;

                return $"[Binary tombstone {total} bytes (no protobuf fields parsed)]";
            }
            catch (Exception ex)
            {
                return $"[Failed to read exit trace: {ex.Message}]";
            }
        }

        private static string ParseAndroidTombstoneProtobuf(byte[] buf)
        {
            // Minimal zero-dependency wire reader for AOSP system/core/debuggerd/proto/tombstone.proto:
            //   Tombstone: pid=5, tid=6, abort_message=14, causes=15, threads=16(map<uint32,Thread>), log_buffers=18
            //   Cause: human_readable=1
            //   Thread: id=1, name=2, current_backtrace=4(BacktraceFrame)
            //   BacktraceFrame: rel_pc=1, function_name=4, function_offset=5, file_name=6
            //   LogBuffer: name=1, logs=2(LogMessage)
            //   LogMessage: timestamp=1, pid=2, tid=3, priority=4, tag=5, message=6
            uint crashPid = 0;
            uint crashTid = 0;
            string abortMessage = string.Empty;
            var causes = new List<string>(4);
            var crashThreadFrames = new List<string>(48);
            string crashThreadName = string.Empty;
            var fallbackAbortFrames = new List<string>(48);
            string fallbackAbortThreadName = string.Empty;
            var logLines = new List<string>(128);

            int pos = 0;
            int end = buf.Length;
            while (pos < end)
            {
                if (!TryReadProtoVarint(buf, ref pos, end, out ulong tag))
                    break;
                int field = (int)(tag >> 3);
                int wire = (int)(tag & 7);

                if (wire == 0)
                {
                    if (!TryReadProtoVarint(buf, ref pos, end, out ulong val))
                        break;
                    if (field == 5) crashPid = (uint)val;
                    else if (field == 6) crashTid = (uint)val;
                }
                else if (wire == 2)
                {
                    if (!TryReadProtoVarint(buf, ref pos, end, out ulong lenU) || lenU > (ulong)(end - pos))
                        break;
                    int segStart = pos;
                    int segEnd = pos + (int)lenU;
                    pos = segEnd;

                    if (field == 14)
                    {
                        abortMessage = Encoding.UTF8.GetString(buf, segStart, segEnd - segStart);
                    }
                    else if (field == 15)
                    {
                        string cause = ParseTombstoneCause(buf, segStart, segEnd);
                        if (!string.IsNullOrWhiteSpace(cause) && causes.Count < 8)
                            causes.Add(cause);
                    }
                    else if (field == 16)
                    {
                        ParseTombstoneThreadMapEntry(
                            buf, segStart, segEnd, crashTid,
                            ref crashThreadName, crashThreadFrames,
                            ref fallbackAbortThreadName, fallbackAbortFrames);
                    }
                    else if (field == 18)
                    {
                        ParseTombstoneLogBuffer(buf, segStart, segEnd, logLines);
                    }
                }
                else if (!SkipProtoField(buf, ref pos, end, wire))
                {
                    break;
                }
            }

            var sb = new StringBuilder(8192);
            sb.AppendLine($"[Tombstone protobuf {buf.Length} bytes, pid={crashPid}, crashTid={crashTid}]");
            if (!string.IsNullOrWhiteSpace(abortMessage))
            {
                sb.AppendLine($"AbortMessage: {abortMessage}");
            }
            if (causes.Count > 0)
            {
                sb.AppendLine("Causes:");
                foreach (var c in causes)
                    sb.AppendLine($"  - {c}");
            }

            var frames = crashThreadFrames.Count > 0 ? crashThreadFrames : fallbackAbortFrames;
            string tName = crashThreadFrames.Count > 0 ? crashThreadName : fallbackAbortThreadName;
            if (frames.Count > 0)
            {
                sb.AppendLine($"--- Crashing Thread ({tName}) Backtrace ---");
                foreach (var f in frames)
                    sb.AppendLine(f);
            }

            if (logLines.Count > 0)
            {
                sb.AppendLine($"--- Tombstone Logcat Tail (total {logLines.Count}, showing last 60) ---");
                int startIdx = Math.Max(0, logLines.Count - 60);
                for (int i = startIdx; i < logLines.Count; i++)
                    sb.AppendLine(logLines[i]);
            }

            return sb.ToString();
        }

        private static string ParseTombstoneCause(byte[] buf, int pos, int end)
        {
            while (pos < end)
            {
                if (!TryReadProtoVarint(buf, ref pos, end, out ulong tag))
                    break;
                int field = (int)(tag >> 3);
                int wire = (int)(tag & 7);
                if (wire == 2)
                {
                    if (!TryReadProtoVarint(buf, ref pos, end, out ulong lenU) || lenU > (ulong)(end - pos))
                        break;
                    int segStart = pos;
                    int segEnd = pos + (int)lenU;
                    pos = segEnd;
                    if (field == 1)
                        return Encoding.UTF8.GetString(buf, segStart, segEnd - segStart);
                }
                else if (!SkipProtoField(buf, ref pos, end, wire))
                {
                    break;
                }
            }
            return string.Empty;
        }

        private static void ParseTombstoneThreadMapEntry(
            byte[] buf, int pos, int end, uint crashTid,
            ref string crashThreadName, List<string> crashFrames,
            ref string fallbackThreadName, List<string> fallbackFrames)
        {
            uint entryKey = 0;
            int threadStart = -1;
            int threadEnd = -1;
            while (pos < end)
            {
                if (!TryReadProtoVarint(buf, ref pos, end, out ulong tag))
                    break;
                int field = (int)(tag >> 3);
                int wire = (int)(tag & 7);
                if (wire == 0 && field == 1)
                {
                    if (!TryReadProtoVarint(buf, ref pos, end, out ulong val))
                        break;
                    entryKey = (uint)val;
                }
                else if (wire == 2 && field == 2)
                {
                    if (!TryReadProtoVarint(buf, ref pos, end, out ulong lenU) || lenU > (ulong)(end - pos))
                        break;
                    threadStart = pos;
                    threadEnd = pos + (int)lenU;
                    pos = threadEnd;
                }
                else if (!SkipProtoField(buf, ref pos, end, wire))
                {
                    break;
                }
            }

            if (threadStart < 0)
                return;

            bool isCrashTid = crashTid != 0 && entryKey == crashTid;
            if (!isCrashTid && fallbackFrames.Count > 0)
                return;

            string tName = $"tid={entryKey}";
            var frames = new List<string>(32);
            bool looksLikeAbortThread = false;

            int p = threadStart;
            while (p < threadEnd)
            {
                if (!TryReadProtoVarint(buf, ref p, threadEnd, out ulong tag))
                    break;
                int field = (int)(tag >> 3);
                int wire = (int)(tag & 7);
                if (wire == 2)
                {
                    if (!TryReadProtoVarint(buf, ref p, threadEnd, out ulong lenU) || lenU > (ulong)(threadEnd - p))
                        break;
                    int segStart = p;
                    int segEnd = p + (int)lenU;
                    p = segEnd;

                    if (field == 2)
                    {
                        tName = $"{Encoding.UTF8.GetString(buf, segStart, segEnd - segStart)} (tid={entryKey})";
                    }
                    else if (field == 4 && frames.Count < 48)
                    {
                        string frame = ParseTombstoneFrame(buf, segStart, segEnd);
                        if (!string.IsNullOrEmpty(frame))
                        {
                            if (frame.Contains("abort", StringComparison.OrdinalIgnoreCase) ||
                                frame.Contains("mono_log_handler", StringComparison.OrdinalIgnoreCase))
                            {
                                looksLikeAbortThread = true;
                            }
                            frames.Add($"  #{frames.Count:D2} {frame}");
                        }
                    }
                }
                else if (!SkipProtoField(buf, ref p, threadEnd, wire))
                {
                    break;
                }
            }

            if (isCrashTid)
            {
                crashThreadName = tName;
                crashFrames.Clear();
                crashFrames.AddRange(frames);
            }
            else if (looksLikeAbortThread && fallbackFrames.Count == 0)
            {
                fallbackThreadName = tName;
                fallbackFrames.AddRange(frames);
            }
        }

        private static string ParseTombstoneFrame(byte[] buf, int pos, int end)
        {
            ulong relPc = 0;
            ulong fnOffset = 0;
            string fnName = string.Empty;
            string fileName = string.Empty;
            while (pos < end)
            {
                if (!TryReadProtoVarint(buf, ref pos, end, out ulong tag))
                    break;
                int field = (int)(tag >> 3);
                int wire = (int)(tag & 7);
                if (wire == 0)
                {
                    if (!TryReadProtoVarint(buf, ref pos, end, out ulong val))
                        break;
                    if (field == 1) relPc = val;
                    else if (field == 5) fnOffset = val;
                }
                else if (wire == 2)
                {
                    if (!TryReadProtoVarint(buf, ref pos, end, out ulong lenU) || lenU > (ulong)(end - pos))
                        break;
                    int segStart = pos;
                    int segEnd = pos + (int)lenU;
                    pos = segEnd;
                    if (field == 4) fnName = Encoding.UTF8.GetString(buf, segStart, segEnd - segStart);
                    else if (field == 6) fileName = Encoding.UTF8.GetString(buf, segStart, segEnd - segStart);
                }
                else if (!SkipProtoField(buf, ref pos, end, wire))
                {
                    break;
                }
            }

            if (string.IsNullOrEmpty(fileName) && string.IsNullOrEmpty(fnName))
                return string.Empty;

            string fnPart = string.IsNullOrEmpty(fnName) ? string.Empty : $" ({fnName}+{fnOffset})";
            return $"pc 0x{relPc:x} {fileName}{fnPart}";
        }

        private static void ParseTombstoneLogBuffer(byte[] buf, int pos, int end, List<string> output)
        {
            string bufferName = "log";
            while (pos < end)
            {
                if (!TryReadProtoVarint(buf, ref pos, end, out ulong tag))
                    break;
                int field = (int)(tag >> 3);
                int wire = (int)(tag & 7);
                if (wire == 2)
                {
                    if (!TryReadProtoVarint(buf, ref pos, end, out ulong lenU) || lenU > (ulong)(end - pos))
                        break;
                    int segStart = pos;
                    int segEnd = pos + (int)lenU;
                    pos = segEnd;

                    if (field == 1)
                    {
                        bufferName = Encoding.UTF8.GetString(buf, segStart, segEnd - segStart);
                    }
                    else if (field == 2 && output.Count < 400)
                    {
                        string entry = ParseTombstoneLogMessage(buf, segStart, segEnd, bufferName);
                        if (!string.IsNullOrEmpty(entry))
                            output.Add(entry);
                    }
                }
                else if (!SkipProtoField(buf, ref pos, end, wire))
                {
                    break;
                }
            }
        }

        private static string ParseTombstoneLogMessage(byte[] buf, int pos, int end, string bufferName)
        {
            string ts = string.Empty;
            uint prio = 0;
            string logTag = string.Empty;
            string msg = string.Empty;
            while (pos < end)
            {
                if (!TryReadProtoVarint(buf, ref pos, end, out ulong tag))
                    break;
                int field = (int)(tag >> 3);
                int wire = (int)(tag & 7);
                if (wire == 0)
                {
                    if (!TryReadProtoVarint(buf, ref pos, end, out ulong val))
                        break;
                    if (field == 4) prio = (uint)val;
                }
                else if (wire == 2)
                {
                    if (!TryReadProtoVarint(buf, ref pos, end, out ulong lenU) || lenU > (ulong)(end - pos))
                        break;
                    int segStart = pos;
                    int segEnd = pos + (int)lenU;
                    pos = segEnd;
                    if (field == 1) ts = Encoding.UTF8.GetString(buf, segStart, segEnd - segStart);
                    else if (field == 5) logTag = Encoding.UTF8.GetString(buf, segStart, segEnd - segStart);
                    else if (field == 6) msg = Encoding.UTF8.GetString(buf, segStart, segEnd - segStart);
                }
                else if (!SkipProtoField(buf, ref pos, end, wire))
                {
                    break;
                }
            }

            if (string.IsNullOrEmpty(msg))
                return string.Empty;
            if (msg.Length > 400)
                msg = msg[..400] + "...";
            char lvl = prio switch { 2 => 'V', 3 => 'D', 4 => 'I', 5 => 'W', 6 => 'E', 7 => 'F', _ => '?' };
            return $"[{bufferName}] {ts} {lvl}/{logTag}: {msg}";
        }

        private static bool TryReadProtoVarint(byte[] buf, ref int pos, int end, out ulong value)
        {
            value = 0;
            int shift = 0;
            while (pos < end && shift < 64)
            {
                byte b = buf[pos++];
                value |= (ulong)(b & 0x7F) << shift;
                if ((b & 0x80) == 0)
                    return true;
                shift += 7;
            }
            return false;
        }

        private static bool SkipProtoField(byte[] buf, ref int pos, int end, int wire)
        {
            switch (wire)
            {
                case 0:
                    return TryReadProtoVarint(buf, ref pos, end, out _);
                case 1:
                    if (end - pos < 8) return false;
                    pos += 8;
                    return true;
                case 2:
                    if (!TryReadProtoVarint(buf, ref pos, end, out ulong len) || len > (ulong)(end - pos))
                        return false;
                    pos += (int)len;
                    return true;
                case 5:
                    if (end - pos < 4) return false;
                    pos += 4;
                    return true;
                default:
                    return false;
            }
        }

        private static string FormatExitReason(int code) => code switch
        {
            0 => "UNKNOWN",
            1 => "EXIT_SELF",
            2 => "SIGNALED",
            3 => "LOW_MEMORY(OOM)",
            4 => "CRASH(Java/Managed)",
            5 => "CRASH_NATIVE(C++/GPU)",
            6 => "ANR",
            7 => "INITIALIZATION_FAILURE",
            8 => "PERMISSION_CHANGE",
            9 => "EXCESSIVE_RESOURCE_USAGE",
            10 => "USER_REQUESTED",
            11 => "USER_STOPPED",
            12 => "DEPENDENCY_DIED",
            13 => "OTHER",
            14 => "FREEZER",
            15 => "PACKAGE_STATE_CHANGE",
            16 => "PACKAGE_UPDATED",
            _ => $"CODE_{code}"
        };

        private static string FormatSignalStatus(int reasonCode, int status)
        {
            if (reasonCode is 2 or 5)
            {
                return status switch
                {
                    4 => "SIGILL(4)",
                    6 => "SIGABRT(6)",
                    7 => "SIGBUS(7)",
                    8 => "SIGFPE(8)",
                    9 => "SIGKILL(9)",
                    11 => "SIGSEGV(11)",
                    15 => "SIGTERM(15)",
                    _ => status.ToString()
                };
            }
            return status.ToString();
        }

        private static string FormatImportance(int code) => code switch
        {
            100 => "FOREGROUND",
            125 => "FOREGROUND_SERVICE",
            130 => "PERCEPTIBLE_PRE_26",
            150 => "TOP_SLEEPING_PRE_28",
            200 => "VISIBLE",
            230 => "PERCEPTIBLE",
            300 => "SERVICE",
            325 => "TOP_SLEEPING",
            350 => "CANT_SAVE_STATE",
            400 => "CACHED",
            1000 => "GONE",
            _ => code.ToString()
        };

        private static string EnsureAndroidConfig()
        {
            var ctx = Application.Context!;
            var dst = Path.Combine(ctx.FilesDir!.AbsolutePath, "appsettings.json");

            if (!File.Exists(dst))
            {
                try
                {
                    using var src = ctx.Assets!.Open("appsettings.json");
                    using var trg = File.Create(dst);
                    src.CopyTo(trg);
                }
                catch (Exception copyEx)
                {
                    Android.Util.Log.Error("MuGame", "Cannot copy appsettings.json: " + copyEx);
                }
            }
            return dst;
        }

        private static string BuildCrashReport(string source, Exception exception)
        {
            var sb = new StringBuilder(1024);
            sb.AppendLine($"=== {source} ===");
            sb.AppendLine($"Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"Device: {Build.Manufacturer} {Build.Brand} {Build.Model} (Hardware={Build.Hardware}, Device={Build.Device})");
            sb.AppendLine($"Android SDK: {(int)Build.VERSION.SdkInt} ({Build.VERSION.Release}), Fingerprint: {Build.Fingerprint}");
            sb.AppendLine($"Screen: {ScreenWidth}x{ScreenHeight}");

            try
            {
                long managedMb = GC.GetTotalMemory(false) / (1024 * 1024);
                var rt = Java.Lang.Runtime.GetRuntime();
                long javaUsedMb = (rt.TotalMemory() - rt.FreeMemory()) / (1024 * 1024);
                long javaMaxMb = rt.MaxMemory() / (1024 * 1024);
                sb.AppendLine($"Memory: Managed={managedMb}MB, JavaHeap={javaUsedMb}/{javaMaxMb}MB");

                if (Application.Context?.GetSystemService(Context.ActivityService) is ActivityManager am)
                {
                    var memInfo = new ActivityManager.MemoryInfo();
                    am.GetMemoryInfo(memInfo);
                    sb.AppendLine($"SystemMem: Avail={memInfo.AvailMem / (1024 * 1024)}MB / Total={memInfo.TotalMem / (1024 * 1024)}MB, LowMemory={memInfo.LowMemory}");
                }
            }
            catch
            {
                // Best-effort diagnostics only.
            }

            try
            {
                string gameDiag = Client.Main.MuGame.Instance?.GetDiagnosticSummary();
                if (!string.IsNullOrEmpty(gameDiag))
                    sb.AppendLine($"GameState: {gameDiag}");
            }
            catch
            {
                // Best-effort diagnostics only.
            }

            if (exception != null)
            {
                sb.AppendLine($"Type: {exception.GetType().FullName}");
                sb.AppendLine($"Message: {exception.Message}");
                sb.AppendLine("Stack Trace:");
                sb.AppendLine(exception.ToString());
            }

            return sb.ToString();
        }

        private static string SaveCrashLog(string text)
        {
            var ctx = Application.Context;
            if (ctx == null)
                return "FAILED";

            var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var name = $"MuAndroid_crash_{stamp}.txt";
            string savedPath = null;

            // 1. Always save into app-scoped external/internal logs dir first (works reliably inside containers like DroiTong).
            try
            {
                string appRoot = ctx.GetExternalFilesDir(null)?.AbsolutePath ?? ctx.FilesDir?.AbsolutePath;
                if (!string.IsNullOrEmpty(appRoot))
                {
                    string appLogDir = Path.Combine(appRoot, "logs");
                    Directory.CreateDirectory(appLogDir);
                    string appLogPath = Path.Combine(appLogDir, name);
                    File.WriteAllText(appLogPath, text + System.Environment.NewLine);
                    savedPath = appLogPath;
                }
            }
            catch
            {
                // Continue to Downloads fallback.
            }

            // 2. Also export a copy to public Downloads so players can easily locate and share it.
            try
            {
                var dirPath = Android.OS.Environment
                                .GetExternalStoragePublicDirectory(
                                    Android.OS.Environment.DirectoryDownloads)
                                ?.AbsolutePath;
                if (!string.IsNullOrEmpty(dirPath))
                {
                    var filePath = Path.Combine(dirPath, name);
                    Directory.CreateDirectory(dirPath);
                    File.AppendAllText(filePath, text + System.Environment.NewLine);
                    return filePath;
                }
            }
            catch
            {
                if (OperatingSystem.IsAndroidVersionAtLeast(29))
                {
                    try
                    {
                        var values = new ContentValues();
                        values.Put(MediaStore.IMediaColumns.DisplayName, name);
                        values.Put(MediaStore.IMediaColumns.MimeType, "text/plain");
                        values.Put(MediaStore.IMediaColumns.RelativePath,
                                   Android.OS.Environment.DirectoryDownloads);

                        var uri = ctx.ContentResolver?
                                       .Insert(MediaStore.Downloads.ExternalContentUri, values);
                        if (uri != null)
                        {
                            using var stream = ctx.ContentResolver.OpenOutputStream(uri);
                            if (stream != null)
                            {
                                using var sw = new StreamWriter(stream);
                                sw.Write(text);
                                return $"/storage/emulated/0/Download/{name}";
                            }
                        }
                    }
                    catch
                    {
                        // Never let crash logger throw a secondary exception.
                    }
                }
            }

            return savedPath ?? "FAILED";
        }

        private static void RegisterGlobalExceptionHandlers()
        {
            if (Interlocked.Exchange(ref _globalHandlersRegistered, 1) != 0)
                return;

            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            {
                var exception = e.ExceptionObject as Exception
                    ?? new Exception(e.ExceptionObject?.ToString() ?? "Unknown AppDomain exception");
                var msg = BuildCrashReport("UNHANDLED APPDOMAIN EXCEPTION", exception);
                var path = SaveCrashLog(msg);
                Android.Util.Log.Error("MuAndroidCrash", $"CRASH! Saved to: {path}\n{msg}");
            };

            AndroidEnvironment.UnhandledExceptionRaiser += (_, e) =>
            {
                var msg = BuildCrashReport("UNHANDLED ANDROID/JNI EXCEPTION", e.Exception);
                var path = SaveCrashLog(msg);
                Android.Util.Log.Error("MuAndroidCrash", $"ANDROID CRASH! Saved to: {path}\n{msg}");
            };

            TaskScheduler.UnobservedTaskException += (_, e) =>
            {
                var msg = BuildCrashReport("UNOBSERVED TASK EXCEPTION", e.Exception);
                var path = SaveCrashLog(msg);
                Android.Util.Log.Warn("MuAndroidCrash", $"UnobservedTaskException (observed to prevent crash). Saved to: {path}\n{msg}");
                e.SetObserved();
            };
        }
        private void ApplyAndroidDefaults()
        {
            // Smooth 50-60 FPS mobile defaults (players on flagship phones can switch to High in Settings).
            Constants.DRAW_GRASS = false;
            Constants.ENABLE_DYNAMIC_LIGHTS = true;
            Constants.ENABLE_DYNAMIC_LIGHTING_SHADER = true;
            Constants.ENABLE_GPU_SKINNING = false;
            Constants.ENABLE_WALKER_CROWD_INSTANCING = false;
            Constants.ENABLE_ANIMATED_MAP_CROWD_INSTANCING = false;
            Constants.ENABLE_TERRAIN_GPU_LIGHTING = false;
            Constants.OPTIMIZE_FOR_INTEGRATED_GPU = true;
            Constants.ENABLE_LOW_QUALITY_IN_LOGIN_SCENE = false;
            Constants.ENABLE_ITEM_MATERIAL_SHADER = true;
            Constants.ENABLE_MONSTER_MATERIAL_SHADER = true;
            Constants.ENABLE_WEAPON_TRAIL = true;
            Constants.HIGH_QUALITY_TEXTURES = false;
            Constants.RENDER_SCALE = 0.75f;
            Constants.DYNAMIC_LIGHT_UPDATE_FPS = 15;
            Constants.FOV_SCALE = 1.0f;
        }

        protected override void OnCreate(Bundle bundle)
        {
            base.OnCreate(bundle);
            try
            {
                string androidId = Settings.Secure.GetString(ContentResolver, Settings.Secure.AndroidId);
                if (!string.IsNullOrWhiteSpace(androidId))
                    Client.Main.Core.Utilities.DeviceIdentity.SetPlatformHardwareId(androidId);
            }
            catch
            {
                // Fallback to persisted GUID file if AndroidId is unavailable.
            }
            // Keep screen awake during gameplay and first-launch 1.77 GB Data.zip download/extract.
            Window?.AddFlags(WindowManagerFlags.KeepScreenOn);
            MuGame.PlatformLoggerProvider = new AndroidLogcatLoggerProvider();
            MuGame.PlatformExitHandler = () =>
            {
                RunOnUiThread(() =>
                {
                    try { FinishAndRemoveTask(); }
                    catch
                    {
                        try { FinishAffinity(); } catch { }
                    }
                    try { Android.OS.Process.KillProcess(Android.OS.Process.MyPid()); } catch { }
                    System.Environment.Exit(0);
                });
            };
            Constants.SETTINGS_PATH = EnsureAndroidConfig();
            string dataRoot = GetExternalFilesDir(null)?.AbsolutePath ?? FilesDir!.AbsolutePath;
            Constants.DataPath = Path.Combine(dataRoot, "Data");
            ConfigureCrashLogUploader(dataRoot);
            TextFieldControl.ControlType = typeof(AndroidTextFieldControl);

            ApplyAndroidDefaults();
            Instance = this;
            AndroidKeyboard.Activity = this;

            TextureLoader.Instance.CustomDecompressFunction = (textureInfo) =>
            {
                byte[] decompressedData = null;

                if (textureInfo.Format == TextureSurfaceFormat.Dxt1)
                    decompressedData = DxtDecoder.DecompressDXT1(textureInfo.Data, textureInfo.Width, textureInfo.Height);
                else if (textureInfo.Format == TextureSurfaceFormat.Dxt3)
                    decompressedData = DxtDecoder.DecompressDXT3(textureInfo.Data, textureInfo.Width, textureInfo.Height);
                else if (textureInfo.Format == TextureSurfaceFormat.Dxt5)
                    decompressedData = DxtDecoder.DecompressDXT5(textureInfo.Data, textureInfo.Width, textureInfo.Height);
                else
                    throw new NotSupportedException("Unsupported DXT format for decompression.");

                return decompressedData;
            };

            // Set window flags that don't require InsetsController
            Window.AddFlags(WindowManagerFlags.KeepScreenOn);
            Window.AddFlags(WindowManagerFlags.Fullscreen);
            EnableEdgeToEdgeCutout();
            RequestLegacyWritePermission();

            // IMPORTANT: Determine screen size BEFORE creating the game
            DetermineScreenSize();

            // Global crash handlers (AppDomain + Android UI/JNI + Unobserved Tasks)
            RegisterGlobalExceptionHandlers();

            try
            {
                var startMsg = $"=== MuAndroid Starting ===\n" +
                              $"Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss}\n" +
                              $"Android Version: {Build.VERSION.SdkInt}\n" +
                              $"Device: {Build.Manufacturer} {Build.Model}\n" +
                              $"Screen: {ScreenWidth}x{ScreenHeight}\n" +
                              $"DataPath: {Client.Main.Constants.DataPath}\n";
                Android.Util.Log.Info("MuAndroid", startMsg);
                PopulateMobileHardwareProfile();

                _game = new Client.Main.MuGame();

                if (!Directory.Exists(Client.Main.Constants.DataPath))
                    Directory.CreateDirectory(Client.Main.Constants.DataPath);

                _view = (View)_game.Services.GetService(typeof(View));
                if (_view is SurfaceView surfaceView)
                {
                    _surfaceSizeCallback = new MobileSurfaceSizeCallback(this);
                    surfaceView.Holder?.AddCallback(_surfaceSizeCallback);
                }
                var rootContainer = new Android.Widget.FrameLayout(this);
                rootContainer.SetBackgroundColor(Android.Graphics.Color.Black);
                var lp = new Android.Widget.FrameLayout.LayoutParams(
                    ViewGroup.LayoutParams.MatchParent,
                    ViewGroup.LayoutParams.MatchParent);
                rootContainer.AddView(_view, lp);
                _view.LayoutChange += (_, e) =>
                {
                    int viewW = e.Right - e.Left;
                    int viewH = e.Bottom - e.Top;
                    if (viewW > 0 && viewH > 0 && _game != null)
                    {
                        _game.UpdateMobileViewSize(viewW, viewH);
                        ApplyFullscreenDisplaySize(viewW, viewH);
                    }
                };
                rootContainer.LayoutChange += (_, e) =>
                {
                    int availW = e.Right - e.Left;
                    int availH = e.Bottom - e.Top;
                    if (availW <= 0 || availH <= 0 || _view == null)
                        return;
                    UpdateDisplayCutoutInsets(rootContainer);
                    int targetW = _view.Width > 0 ? _view.Width : availW;
                    int targetH = _view.Height > 0 ? _view.Height : availH;
                    ApplyFullscreenDisplaySize(targetW, targetH);
                };
                SetContentView(rootContainer);

                // IMPORTANT: Configure immersive mode AFTER SetContentView
                // This ensures the DecorView is fully initialized
                HideSystemUI();
                UpdateDisplayCutoutInsets(rootContainer);
                ApplyFullscreenDisplaySize(ScreenWidth, ScreenHeight);

                // Check for newer APK release in background (non-blocking)
                AndroidAutoUpdater.CheckInBackground(this);

                _game.Run();
            }
            catch (Exception ex)
            {
                var msg = $"=== STARTUP EXCEPTION ===\n" +
                         $"Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss}\n" +
                         $"Exception during startup:\n{ex}\n";
                var path = SaveCrashLog(msg);
                Android.Util.Log.Error("MuAndroidCrash", $"Startup failed! Saved to: {path}\n{msg}");
                throw;
            }
        }

        private void EnableEdgeToEdgeCutout()
        {
            try
            {
                if (Build.VERSION.SdkInt >= BuildVersionCodes.P && Window?.Attributes != null)
                {
                    var attrs = Window.Attributes;
                    attrs.LayoutInDisplayCutoutMode = LayoutInDisplayCutoutMode.ShortEdges;
                    Window.Attributes = attrs;
                }
            }
            catch
            {
                // Ignore cutout attribute errors on virtualized/custom containers.
            }
        }

        private void UpdateDisplayCutoutInsets(View anchorView)
        {
            try
            {
                int leftInset = 0;
                int rightInset = 0;
                if (Build.VERSION.SdkInt >= BuildVersionCodes.P)
                {
                    var cutout = anchorView?.RootWindowInsets?.DisplayCutout
                        ?? Window?.DecorView?.RootWindowInsets?.DisplayCutout;
                    if (cutout != null)
                    {
                        leftInset = cutout.SafeInsetLeft;
                        rightInset = cutout.SafeInsetRight;
                    }
                }
                bool changed = Client.Main.Controllers.UiScaler.SetSafeInsets(leftInset, rightInset);
                if (changed && _game != null)
                {
                    Client.Main.MuGame.ScheduleOnMainThread(() => _game.NotifyScreenSizeChanged());
                }
            }
            catch
            {
                // Ignore cutout query errors on custom ROMs.
            }
        }

        private void OnMobileSurfaceChanged(int surfaceWidth, int surfaceHeight)
        {
            if (surfaceWidth <= 0 || surfaceHeight <= 0 || _game == null)
                return;

            int viewW = _view != null && _view.Width > 0 ? _view.Width : surfaceWidth;
            int viewH = _view != null && _view.Height > 0 ? _view.Height : surfaceHeight;

            _game.OnMobileSurfaceChanged(surfaceWidth, surfaceHeight);
            _game.UpdateMobileViewSize(viewW, viewH);
            ApplyFullscreenDisplaySize(viewW, viewH);
        }

        private void ApplyFullscreenDisplaySize(int width, int height)
        {
            if (width <= 0 || height <= 0)
                return;

            ScreenWidth = width;
            ScreenHeight = height;

            if (_game != null)
            {
                int w = width;
                int h = height;
                Client.Main.MuGame.ScheduleOnMainThread(() => _game.ApplyMobileDisplaySize(w, h));
            }
        }

        /// <summary>
        /// Configures immersive fullscreen mode. Must be called after SetContentView.
        /// </summary>
        private void HideSystemUI()
        {
            try
            {
                if (Build.VERSION.SdkInt >= BuildVersionCodes.N && IsInMultiWindowMode)
                {
                    if (Build.VERSION.SdkInt >= BuildVersionCodes.R)
                    {
                        Window?.SetDecorFitsSystemWindows(true);
                    }
                    return;
                }

                EnableEdgeToEdgeCutout();

                if (Build.VERSION.SdkInt >= BuildVersionCodes.R)
                {
                    Window?.SetDecorFitsSystemWindows(false);

                    // Try to get controller from view first, then window
                    var controller = _view?.WindowInsetsController ?? Window?.InsetsController;

                    if (controller != null)
                    {
                        controller.Hide(WindowInsets.Type.SystemBars());
                        controller.SystemBarsBehavior =
                            (int)WindowInsetsControllerBehavior.ShowTransientBarsBySwipe;
                    }
                }
                else if (Window?.DecorView != null)
                {
#pragma warning disable CS0618 // Obsolete for newer Android versions
                    Window.DecorView.SystemUiVisibility = (StatusBarVisibility)(
                        SystemUiFlags.ImmersiveSticky |
                        SystemUiFlags.Fullscreen |
                        SystemUiFlags.HideNavigation |
                        SystemUiFlags.LayoutStable |
                        SystemUiFlags.LayoutHideNavigation |
                        SystemUiFlags.LayoutFullscreen);
#pragma warning restore CS0618
                }
            }
            catch (Exception ex)
            {
                Android.Util.Log.Warn("MuAndroid", $"HideSystemUI failed: {ex.Message}");
            }
        }

#pragma warning disable CS0618, CA1422
        public override void OnTrimMemory(TrimMemory level)
        {
            base.OnTrimMemory(level);
            try
            {
                Android.Util.Log.Warn("MuAndroid", $"OnTrimMemory received: {level}");
                Client.Main.Diagnostics.ClientLogUploader.AddBreadcrumb($"Android OnTrimMemory({level})");
                bool aggressive = level is TrimMemory.RunningCritical
                    or TrimMemory.Complete
                    or TrimMemory.Moderate
                    or TrimMemory.Background;
                _game?.HandleMobileMemoryPressure(aggressive);
            }
            catch (Exception ex)
            {
                Android.Util.Log.Warn("MuAndroid", $"OnTrimMemory cleanup failed: {ex.Message}");
            }
        }

        public override void OnLowMemory()
        {
            base.OnLowMemory();
            try
            {
                Android.Util.Log.Warn("MuAndroid", "OnLowMemory received.");
                Client.Main.Diagnostics.ClientLogUploader.AddBreadcrumb("Android OnLowMemory");
                Client.Main.Diagnostics.ClientLogUploader.FlushSessionBlackbox(urgent: true);
                _game?.HandleMobileMemoryPressure(aggressive: true);
            }
            catch (Exception ex)
            {
                Android.Util.Log.Warn("MuAndroid", $"OnLowMemory cleanup failed: {ex.Message}");
            }
        }
#pragma warning restore CS0618, CA1422

        protected override void OnPause()
        {
            try
            {
                Client.Main.Diagnostics.ClientLogUploader.SetForegroundState(false, "Android OnPause");
            }
            catch { }
            base.OnPause();
        }

        protected override void OnResume()
        {
            base.OnResume();
            try
            {
                Client.Main.Diagnostics.ClientLogUploader.SetForegroundState(true, "Android OnResume");
            }
            catch { }
        }

        protected override void OnDestroy()
        {
            try
            {
                if (IsFinishing)
                    Client.Main.Diagnostics.ClientLogUploader.MarkCleanExit();
            }
            catch { }
            base.OnDestroy();
        }

        public override void OnWindowFocusChanged(bool hasFocus)
        {
            base.OnWindowFocusChanged(hasFocus);
            if (hasFocus)
            {
                HideSystemUI();
                UpdateDisplayCutoutInsets(_view);
                int targetW = _view != null && _view.Width > 0 ? _view.Width : ScreenWidth;
                int targetH = _view != null && _view.Height > 0 ? _view.Height : ScreenHeight;
                if (targetW > 0 && targetH > 0)
                {
                    ApplyFullscreenDisplaySize(targetW, targetH);
                }
            }
        }

        public override void OnConfigurationChanged(Android.Content.Res.Configuration newConfig)
        {
            base.OnConfigurationChanged(newConfig);
            DetermineScreenSize();
            HideSystemUI();
            UpdateDisplayCutoutInsets(_view);
            int targetW = _view != null && _view.Width > 0 ? _view.Width : ScreenWidth;
            int targetH = _view != null && _view.Height > 0 ? _view.Height : ScreenHeight;
            if (_view != null && targetW > 0 && targetH > 0)
            {
                ApplyFullscreenDisplaySize(targetW, targetH);
            }
        }

        public override void OnRequestPermissionsResult(int req, string[] p, Permission[] res)
            => base.OnRequestPermissionsResult(req, p, res);

        /// <summary>
        /// Intercept key events from soft keyboard and forward to AndroidKeyboard.
        /// </summary>
        public override bool OnKeyDown(Keycode keyCode, KeyEvent e)
        {
            // Convert Android Keycode to character
            char character = GetCharacterFromKeyEvent(keyCode, e);

            // Convert Android Keycode to MonoGame Keys
            var mgKey = ConvertToMonoGameKeys(keyCode);

            // Debug logging
            Android.Util.Log.Debug("MainActivity", $"OnKeyDown: keyCode={keyCode}, char='{character}' (0x{(int)character:X2}), mgKey={mgKey}");

            // Raise event for TextFieldControl
            AndroidKeyboard.RaiseTextInput(character, mgKey);

            // Let the base handle system keys (back, home, etc.)
            return base.OnKeyDown(keyCode, e);
        }

        private static char GetCharacterFromKeyEvent(Keycode keyCode, KeyEvent e)
        {
            // Handle special keys first (they don't return valid unicode chars)
            switch (keyCode)
            {
                case Keycode.Del:
                    return '\b';        // Backspace (ASCII 8)
                case Keycode.Enter:
                    return '\r';        // Enter (ASCII 13)
                case Keycode.Space:
                    return ' ';         // Space (ASCII 32)
            }

            // Use KeyCharacterMap to get the actual character for regular keys
            var unicodeChar = e.GetUnicodeChar(e.MetaState);
            if (unicodeChar > 0 && unicodeChar < 127) // Valid ASCII
            {
                return (char)unicodeChar;
            }

            return '\0'; // Unknown/unsupported key
        }

        private Microsoft.Xna.Framework.Input.Keys ConvertToMonoGameKeys(Keycode keyCode)
        {
            return keyCode switch
            {
                Keycode.A => Microsoft.Xna.Framework.Input.Keys.A,
                Keycode.B => Microsoft.Xna.Framework.Input.Keys.B,
                Keycode.C => Microsoft.Xna.Framework.Input.Keys.C,
                Keycode.D => Microsoft.Xna.Framework.Input.Keys.D,
                Keycode.E => Microsoft.Xna.Framework.Input.Keys.E,
                Keycode.F => Microsoft.Xna.Framework.Input.Keys.F,
                Keycode.G => Microsoft.Xna.Framework.Input.Keys.G,
                Keycode.H => Microsoft.Xna.Framework.Input.Keys.H,
                Keycode.I => Microsoft.Xna.Framework.Input.Keys.I,
                Keycode.J => Microsoft.Xna.Framework.Input.Keys.J,
                Keycode.K => Microsoft.Xna.Framework.Input.Keys.K,
                Keycode.L => Microsoft.Xna.Framework.Input.Keys.L,
                Keycode.M => Microsoft.Xna.Framework.Input.Keys.M,
                Keycode.N => Microsoft.Xna.Framework.Input.Keys.N,
                Keycode.O => Microsoft.Xna.Framework.Input.Keys.O,
                Keycode.P => Microsoft.Xna.Framework.Input.Keys.P,
                Keycode.Q => Microsoft.Xna.Framework.Input.Keys.Q,
                Keycode.R => Microsoft.Xna.Framework.Input.Keys.R,
                Keycode.S => Microsoft.Xna.Framework.Input.Keys.S,
                Keycode.T => Microsoft.Xna.Framework.Input.Keys.T,
                Keycode.U => Microsoft.Xna.Framework.Input.Keys.U,
                Keycode.V => Microsoft.Xna.Framework.Input.Keys.V,
                Keycode.W => Microsoft.Xna.Framework.Input.Keys.W,
                Keycode.X => Microsoft.Xna.Framework.Input.Keys.X,
                Keycode.Y => Microsoft.Xna.Framework.Input.Keys.Y,
                Keycode.Z => Microsoft.Xna.Framework.Input.Keys.Z,
                Keycode.Num0 => Microsoft.Xna.Framework.Input.Keys.D0,
                Keycode.Num1 => Microsoft.Xna.Framework.Input.Keys.D1,
                Keycode.Num2 => Microsoft.Xna.Framework.Input.Keys.D2,
                Keycode.Num3 => Microsoft.Xna.Framework.Input.Keys.D3,
                Keycode.Num4 => Microsoft.Xna.Framework.Input.Keys.D4,
                Keycode.Num5 => Microsoft.Xna.Framework.Input.Keys.D5,
                Keycode.Num6 => Microsoft.Xna.Framework.Input.Keys.D6,
                Keycode.Num7 => Microsoft.Xna.Framework.Input.Keys.D7,
                Keycode.Num8 => Microsoft.Xna.Framework.Input.Keys.D8,
                Keycode.Num9 => Microsoft.Xna.Framework.Input.Keys.D9,
                Keycode.Space => Microsoft.Xna.Framework.Input.Keys.Space,
                Keycode.Del => Microsoft.Xna.Framework.Input.Keys.Back,
                Keycode.Enter => Microsoft.Xna.Framework.Input.Keys.Enter,
                _ => Microsoft.Xna.Framework.Input.Keys.None
            };
        }
    }
}
