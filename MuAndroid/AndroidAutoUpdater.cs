#nullable enable
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Provider;
using Android.Util;
using Android.Views;
using Android.Widget;
using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace MuAndroid
{
    /// <summary>
    /// Checks GitHub Release android-latest/version.json on startup and offers
    /// one-tap in-app download + Android package installer launch.
    /// </summary>
    public static class AndroidAutoUpdater
    {
        private const string Tag = "MuAndroidUpdater";
        // Direct domestic Aliyun OSS manifest (never depends on AppSettings initialization order
        // and avoids GitHub timeout in China).
        private const string VersionManifestUrl =
            "https://luopeng.oss-cn-beijing.aliyuncs.com/mobile/version.json";

        private static int _checkedOnce;

        private sealed class RemoteVersionInfo
        {
            [JsonPropertyName("versionCode")]
            public long VersionCode { get; set; }

            [JsonPropertyName("versionName")]
            public string? VersionName { get; set; }

            [JsonPropertyName("apkUrl")]
            public string? ApkUrl { get; set; }

            [JsonPropertyName("apkSha256")]
            public string? ApkSha256 { get; set; }

            [JsonPropertyName("deltaFromVersionCode")]
            public long DeltaFromVersionCode { get; set; }

            [JsonPropertyName("deltaUrl")]
            public string? DeltaUrl { get; set; }

            [JsonPropertyName("deltaSize")]
            public long DeltaSize { get; set; }

            [JsonPropertyName("deltaSha256")]
            public string? DeltaSha256 { get; set; }

            [JsonPropertyName("notes")]
            public string? Notes { get; set; }

            [JsonPropertyName("changelog")]
            public string? Changelog { get; set; }

            [JsonPropertyName("serverHost")]
            public string? ServerHost { get; set; }

            [JsonPropertyName("serverPort")]
            public int ServerPort { get; set; }

            [JsonPropertyName("marketHost")]
            public string? MarketHost { get; set; }

            [JsonPropertyName("marketPort")]
            public int MarketPort { get; set; }

            [JsonPropertyName("fallbackServers")]
            public System.Collections.Generic.List<Client.Main.Networking.ServerRouteResolver.ServerEndpointEntry>? FallbackServers { get; set; }

            public string? DisplayNotes => !string.IsNullOrWhiteSpace(Changelog) ? Changelog : Notes;
        }

        private const string ExpectedReleaseCertSha256 =
            "F230BBFB0C0BA21C19B4F38BEB1DEE2B4FDC213CCECA1C2896BC1088903CBCD2";

        public static void CheckInBackground(Activity activity)
        {
            if (Interlocked.Exchange(ref _checkedOnce, 1) != 0)
                return;

            _ = Task.Run(async () =>
            {
#if !DEBUG
                if (!VerifyApkSignature(activity))
                {
                    activity.RunOnUiThread(() =>
                    {
                        if (activity.IsFinishing || activity.IsDestroyed)
                            return;
                        new AlertDialog.Builder(activity)
                            .SetTitle("客户端安全校验失败")
                            .SetMessage("检测到安装包签名已被篡改，请从官方渠道下载正版客户端。")
                            .SetCancelable(false)
                            .SetPositiveButton("退出", (_, _) => activity.FinishAffinity())
                            .Show();
                    });
                    return;
                }
#endif
                await CheckAndPromptAsync(activity).ConfigureAwait(false);
            });
        }

        private static bool VerifyApkSignature(Context context)
        {
            try
            {
                var pm = context.PackageManager;
                if (pm == null || string.IsNullOrEmpty(context.PackageName))
                    return true;

                byte[]? certBytes = null;
#pragma warning disable CA1422
                if (Build.VERSION.SdkInt >= BuildVersionCodes.P)
                {
                    var pkg = Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu
                        ? pm.GetPackageInfo(context.PackageName, PackageManager.PackageInfoFlags.Of((long)PackageInfoFlags.SigningCertificates))
                        : pm.GetPackageInfo(context.PackageName, PackageInfoFlags.SigningCertificates);
                    var signingInfo = pkg?.SigningInfo;
                    var sigs = signingInfo?.HasMultipleSigners == true
                        ? signingInfo.GetApkContentsSigners()
                        : signingInfo?.GetSigningCertificateHistory();
                    certBytes = sigs != null && sigs.Length > 0 ? sigs[0].ToByteArray() : null;
                }
                else
                {
                    var pkg = pm.GetPackageInfo(context.PackageName, PackageInfoFlags.Signatures);
                    var sigs = pkg?.Signatures;
                    certBytes = sigs != null && sigs.Count > 0 ? sigs[0]?.ToByteArray() : null;
                }
#pragma warning restore CA1422

                if (certBytes == null || certBytes.Length == 0)
                    return true;

                string actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(certBytes));
                if (string.Equals(actual, ExpectedReleaseCertSha256, StringComparison.OrdinalIgnoreCase))
                    return true;

                Log.Error(Tag, $"APK signature mismatch: {actual}");
                return false;
            }
            catch
            {
                // Never block legitimate users on unexpected OEM PackageManager quirks.
                return true;
            }
        }

        private static async Task CheckAndPromptAsync(Activity activity)
        {
            try
            {
                var (currentCode, currentName) = GetInstalledVersion(activity);
                if (currentCode <= 0)
                    return;

                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("MuMono-Android-Updater/1.0");

                string manifestBase = !string.IsNullOrWhiteSpace(Client.Main.MuGame.AppSettings?.MobileUpdateManifestUrl)
                    ? Client.Main.MuGame.AppSettings.MobileUpdateManifestUrl
                    : VersionManifestUrl;
                string sep = manifestBase.Contains('?') ? "&" : "?";
                string url = $"{manifestBase}{sep}t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                string json = await http.GetStringAsync(url).ConfigureAwait(false);
                var remote = JsonSerializer.Deserialize<RemoteVersionInfo>(json);

                if (remote == null || string.IsNullOrWhiteSpace(remote.ApkUrl))
                    return;

                // Seed dynamic server routing immediately from the already-fetched version.json.
                Client.Main.Networking.ServerRouteResolver.SeedFromManifest(
                    remote.ServerHost,
                    remote.ServerPort,
                    remote.MarketHost,
                    remote.MarketPort,
                    remote.FallbackServers);
                Client.Main.Networking.ServerRouteResolver.ApplyCachedToSettings(Client.Main.MuGame.AppSettings);

                Log.Info(Tag, $"Current: v{currentName} ({currentCode}), Remote: v{remote.VersionName} ({remote.VersionCode})");

                if (remote.VersionCode <= currentCode)
                    return;

                activity.RunOnUiThread(() =>
                {
                    if (activity.IsFinishing || activity.IsDestroyed)
                        return;

                    // Auto-start downloading the new version immediately on launch so players
                    // never have to manually open a browser or click through extra prompts.
                    StartDownloadAndInstall(activity, currentCode, remote);
                });
            }
            catch (Exception ex)
            {
                // Silent fail on offline / timeout — never block gameplay.
                Log.Warn(Tag, $"Update check skipped: {ex.Message}");
            }
        }

        private static (long VersionCode, string VersionName) GetInstalledVersion(Context context)
        {
            try
            {
                var pm = context.PackageManager;
                if (pm == null || string.IsNullOrEmpty(context.PackageName))
                    return (0, "1.0");

#pragma warning disable CA1422
                PackageInfo? info = Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu
                    ? pm.GetPackageInfo(context.PackageName, PackageManager.PackageInfoFlags.Of(0L))
                    : pm.GetPackageInfo(context.PackageName, 0);
#pragma warning restore CA1422

                if (info == null)
                    return (0, "1.0");

                long code = Build.VERSION.SdkInt >= BuildVersionCodes.P
                    ? info.LongVersionCode
#pragma warning disable CS0618
                    : info.VersionCode;
#pragma warning restore CS0618

                return (code, info.VersionName ?? "1.0");
            }
            catch
            {
                return (0, "1.0");
            }
        }

        private static void ShowUpdatePrompt(
            Activity activity,
            string currentName,
            long currentCode,
            RemoteVersionInfo remote)
        {
            string title = $"发现新版本 v{remote.VersionName ?? remote.VersionCode.ToString()}";
            string notes = string.IsNullOrWhiteSpace(remote.Notes) ? "优化游戏体验并修复已知问题。" : remote.Notes.Trim();
            string message = $"当前版本：v{currentName} (Build {currentCode})\n" +
                             $"最新版本：v{remote.VersionName} (Build {remote.VersionCode})\n\n" +
                             $"更新内容：\n{notes}\n\n" +
                             $"更新不会清除已下载的游戏资源和服务器设置。";

            var builder = new AlertDialog.Builder(activity);
            builder.SetTitle(title);
            builder.SetMessage(message);
            builder.SetCancelable(true);
            builder.SetPositiveButton("立即更新", (_, _) => StartDownloadAndInstall(activity, currentCode, remote));
            builder.SetNegativeButton("稍后再说", (_, _) => { });
            builder.Show();
        }

        private static void StartDownloadAndInstall(Activity activity, long currentCode, RemoteVersionInfo remote)
        {
            var cts = new CancellationTokenSource();

            var container = new LinearLayout(activity)
            {
                Orientation = Orientation.Vertical
            };
            int pad = (int)(20 * activity.Resources!.DisplayMetrics!.Density);
            container.SetPadding(pad, pad / 2, pad, pad / 2);

            string? notesText = remote.DisplayNotes;
            var statusText = new TextView(activity)
            {
                Text = string.IsNullOrWhiteSpace(notesText)
                    ? "发现新版本，正在自动更新..."
                    : $"{notesText.Trim()}\n\n正在高速下载更新包（不会清除游戏资源）..."
            };
            container.AddView(statusText);

            var progressBar = new ProgressBar(activity, null, Android.Resource.Attribute.ProgressBarStyleHorizontal)
            {
                Indeterminate = false,
                Max = 100,
                Progress = 0
            };
            var barParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.WrapContent);
            barParams.TopMargin = pad / 2;
            container.AddView(progressBar, barParams);

            var dialog = new AlertDialog.Builder(activity)
                .SetTitle($"自动更新至 v{remote.VersionName}")
                .SetView(container)
                .SetCancelable(false)
                .SetNegativeButton("稍后更新", (_, _) => cts.Cancel())
                .Create()!;

            dialog.Show();

            _ = Task.Run(async () =>
            {
                string updateDir = Path.Combine(activity.CacheDir!.AbsolutePath, "updates");
                Directory.CreateDirectory(updateDir);
                string apkPath = Path.Combine(updateDir, "MuMono-update.apk");
                string markerPath = Path.Combine(updateDir, "MuMono-update.ver");
                string tempPath = apkPath + ".part";
                string patchPath = Path.Combine(updateDir, "MuMono-update.apkpatch");

                // If this exact versionCode was already downloaded, launch installer immediately without re-downloading!
                if (File.Exists(apkPath) && File.Exists(markerPath) &&
                    File.ReadAllText(markerPath).Trim() == remote.VersionCode.ToString() &&
                    new FileInfo(apkPath).Length > 1024 * 1024)
                {
                    activity.RunOnUiThread(() =>
                    {
                        try { dialog.Dismiss(); } catch { }
                        LaunchPackageInstaller(activity);
                    });
                    return;
                }

                try
                {
                    using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("MuMono-Android-Updater/1.0");

                    bool producedViaDelta = false;
                    string? baseApkPath = activity.ApplicationInfo?.SourceDir;
                    if (remote.DeltaFromVersionCode > 0 &&
                        currentCode == remote.DeltaFromVersionCode &&
                        !string.IsNullOrWhiteSpace(remote.DeltaUrl) &&
                        !string.IsNullOrWhiteSpace(baseApkPath) &&
                        File.Exists(baseApkPath))
                    {
                        try
                        {
                            string dSep = remote.DeltaUrl.Contains('?') ? "&" : "?";
                            string deltaUrl = $"{remote.DeltaUrl}{dSep}v={remote.VersionCode}";
                            await DownloadFileWithProgressAsync(
                                http, deltaUrl, patchPath, remote.DeltaSize,
                                activity, progressBar, statusText, "增量下载", cts.Token).ConfigureAwait(false);

                            bool patchShaOk = true;
                            if (!string.IsNullOrWhiteSpace(remote.DeltaSha256))
                            {
                                string gotDeltaSha = Convert.ToHexString(ApkDeltaPatcher.ComputeFileSha256Bytes(patchPath, cts.Token));
                                patchShaOk = string.Equals(gotDeltaSha, remote.DeltaSha256.Trim(), StringComparison.OrdinalIgnoreCase);
                            }

                            if (patchShaOk)
                            {
                                activity.RunOnUiThread(() =>
                                {
                                    progressBar.Indeterminate = false;
                                    progressBar.Progress = 0;
                                    statusText.Text = "正在本地合成安装包（省流增量更新）...";
                                });

                                producedViaDelta = ApkDeltaPatcher.TryApply(
                                    baseApkPath,
                                    patchPath,
                                    tempPath,
                                    remote.ApkSha256,
                                    (written, total) =>
                                    {
                                        int pct = total > 0 ? (int)Math.Clamp(written * 100L / total, 0, 100) : 0;
                                        activity.RunOnUiThread(() =>
                                        {
                                            progressBar.Progress = pct;
                                            statusText.Text = $"正在合成安装包 ({pct}%)...";
                                        });
                                    },
                                    cts.Token,
                                    out string deltaErr);

                                if (!producedViaDelta)
                                    Log.Warn(Tag, $"Delta apply failed ({deltaErr}); falling back to full APK.");
                            }
                            else
                            {
                                Log.Warn(Tag, "Delta patch SHA-256 mismatch; falling back to full APK.");
                            }
                        }
                        catch (System.OperationCanceledException)
                        {
                            throw;
                        }
                        catch (Exception deltaEx)
                        {
                            Log.Warn(Tag, $"Delta download/apply error ({deltaEx.Message}); falling back to full APK.");
                            producedViaDelta = false;
                        }
                        finally
                        {
                            try { if (File.Exists(patchPath)) File.Delete(patchPath); } catch { }
                        }
                    }

                    if (!producedViaDelta)
                    {
                        try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                        string sep = remote.ApkUrl!.Contains('?') ? "&" : "?";
                        string downloadUrl = $"{remote.ApkUrl}{sep}v={remote.VersionCode}";
                        await DownloadFileWithProgressAsync(
                            http, downloadUrl, tempPath, -1,
                            activity, progressBar, statusText, "已下载", cts.Token).ConfigureAwait(false);
                    }

                    if (File.Exists(apkPath))
                        File.Delete(apkPath);
                    File.Move(tempPath, apkPath);
                    File.WriteAllText(markerPath, remote.VersionCode.ToString());

                    activity.RunOnUiThread(() =>
                    {
                        try { dialog.Dismiss(); } catch { }
                        LaunchPackageInstaller(activity);
                    });
                }
                catch (System.OperationCanceledException)
                {
                    try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                    try { if (File.Exists(patchPath)) File.Delete(patchPath); } catch { }
                    activity.RunOnUiThread(() =>
                    {
                        try { dialog.Dismiss(); } catch { }
                        Toast.MakeText(activity, "已取消更新下载", ToastLength.Short)?.Show();
                    });
                }
                catch (Exception ex)
                {
                    try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                    try { if (File.Exists(patchPath)) File.Delete(patchPath); } catch { }
                    Log.Error(Tag, $"Update download failed: {ex}");
                    activity.RunOnUiThread(() =>
                    {
                        try { dialog.Dismiss(); } catch { }
                        new AlertDialog.Builder(activity)
                            .SetTitle("更新下载失败")
                            .SetMessage($"下载新版本失败：{ex.Message}\n\n请检查网络后重试。")
                            .SetPositiveButton("重试", (_, _) => StartDownloadAndInstall(activity, currentCode, remote))
                            .SetNegativeButton("关闭", (_, _) => { })
                            .Show();
                    });
                }
            });
        }

        private static async Task DownloadFileWithProgressAsync(
            HttpClient http,
            string url,
            string destPath,
            long fallbackTotalBytes,
            Activity activity,
            ProgressBar progressBar,
            TextView statusText,
            string labelPrefix,
            CancellationToken ct)
        {
            using var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();

            long totalBytes = resp.Content.Headers.ContentLength ?? fallbackTotalBytes;
            await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using var dst = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, true);
            byte[] buffer = new byte[65536];
            long downloaded = 0;
            long lastUiTick = 0;
            int read;
            while ((read = await src.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                downloaded += read;

                long now = System.Environment.TickCount64;
                if (now - lastUiTick >= 150)
                {
                    lastUiTick = now;
                    long dlSnapshot = downloaded;
                    activity.RunOnUiThread(() =>
                    {
                        if (totalBytes > 0)
                        {
                            int pct = (int)Math.Clamp(dlSnapshot * 100L / totalBytes, 0, 100);
                            progressBar.Indeterminate = false;
                            progressBar.Progress = pct;
                            statusText.Text = $"{labelPrefix} {dlSnapshot / 1048576.0:F2} MB / {totalBytes / 1048576.0:F2} MB ({pct}%)";
                        }
                        else
                        {
                            progressBar.Indeterminate = true;
                            statusText.Text = $"{labelPrefix} {dlSnapshot / 1048576.0:F2} MB...";
                        }
                    });
                }
            }
        }

        private static void LaunchPackageInstaller(Activity activity)
        {
            try
            {
                if (Build.VERSION.SdkInt >= BuildVersionCodes.O &&
                    activity.PackageManager != null &&
                    !activity.PackageManager.CanRequestPackageInstalls())
                {
                    new AlertDialog.Builder(activity)
                        .SetTitle("需要允许安装权限")
                        .SetMessage("安装包已下载完成。请在系统设置中开启「允许来自此来源的应用」，返回后即可自动安装更新。")
                        .SetPositiveButton("去开启", (_, _) =>
                        {
                            var settingsIntent = new Intent(Settings.ActionManageUnknownAppSources,
                                Android.Net.Uri.Parse($"package:{activity.PackageName}"));
                            settingsIntent.AddFlags(ActivityFlags.NewTask);
                            activity.StartActivity(settingsIntent);
                        })
                        .SetNegativeButton("直接尝试安装", (_, _) => StartInstallIntent(activity))
                        .Show();
                    return;
                }

                StartInstallIntent(activity);
            }
            catch (Exception ex)
            {
                Log.Error(Tag, $"Failed to launch installer: {ex}");
                Toast.MakeText(activity, $"拉起安装程序失败: {ex.Message}", ToastLength.Long)?.Show();
            }
        }

        private static void StartInstallIntent(Activity activity)
        {
            var apkUri = ApkFileProvider.GetUpdateApkUri();
            var intent = new Intent(Intent.ActionView);
            intent.SetDataAndType(apkUri, "application/vnd.android.package-archive");
            intent.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.NewTask);
            activity.StartActivity(intent);
        }
    }
}
