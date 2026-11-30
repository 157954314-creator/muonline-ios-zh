using Client.Main.Controls.UI.Loading;
using Client.Main.Controllers;
using Client.Main.Controls.UI;
using Client.Main.Core.Utilities;
using Client.Main.Data;
using Client.Main.Helpers;
using Client.Main.Models;
using Client.Main.Worlds;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Client.Main.Scenes
{
    public class LoadScene : BaseScene
    {
        #region Constants & Configuration

        // Download tuning - balanced for all platforms
        private const int ChunkSize = 2 * 1024 * 1024;            // 2 MB per chunk (safer for mobile)
        private const int BufferSize = 128 * 1024;                 // 128 KB read buffer
        private const int MaxRetryAttempts = 5;
        private const int RetryDelayMs = 1000;

        // A chunk that receives nothing for this long is abandoned and retried.
        private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan StallCheckInterval = TimeSpan.FromSeconds(5);
        private const int StallAbandonGraceMs = 2000;

        private static readonly TimeSpan HttpTimeout = TimeSpan.FromMinutes(30);
        private static readonly TimeSpan SpeedUpdateInterval = TimeSpan.FromMilliseconds(300);

        // Parallel chunks based on platform
        private static int MaxParallelChunks => IsAndroid ? 4 : 6;

        // UI Layout
        private const int ProgressBarHeight = 24;
        private const int ProgressBarMargin = 60;
        private const int ProgressBarBottomOffset = 80;

        #endregion

        #region Platform Detection

        private static bool IsAndroid => OperatingSystem.IsAndroid();

        #endregion

        #region Fields

        // Separate clients for metadata vs download (no decompression for downloads!)
        private static readonly Lazy<HttpClient> MetadataClient = new(CreateMetadataClient, LazyThreadSafetyMode.ExecutionAndPublication);
        private static readonly Lazy<HttpClient> DownloadClient = new(CreateDownloadClient, LazyThreadSafetyMode.ExecutionAndPublication);

        private Texture2D _backgroundTexture;
        private Texture2D _pixelTexture;
        private BasicEffect _basicEffect;
        private LoadingScreenView _loadingView;

        private readonly object _progressLock = new();
        private DownloadProgress _currentProgress = new();

        private CancellationTokenSource _loadingCts;
        private bool _isDisposed;

        private readonly string _dataPathUrl = Constants.DataPathUrl;

        // Speed calculation with sliding window
        private readonly ConcurrentQueue<(long Ticks, long Bytes)> _speedSamples = new();
        private const int MaxSpeedSamples = 12;

        #endregion

        #region Progress Data

        private sealed class DownloadProgress
        {
            public string StatusText { get; set; } = "Initializing...";
            public float Progress { get; set; }
            public long DownloadedBytes { get; set; }
            public long TotalBytes { get; set; }
            public double SpeedBytesPerSecond { get; set; }
            public TimeSpan? EstimatedTimeRemaining { get; set; }
            public bool IsDownloading { get; set; }
        }

        #endregion

        #region HttpClient Configuration

        /// <summary>
        /// Client for HEAD requests and metadata - can use compression
        /// </summary>
        private static HttpClient CreateMetadataClient()
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.None, // We want raw size
                AllowAutoRedirect = true,
                MaxAutomaticRedirections = 5
            };

#if DEBUG
            handler.ServerCertificateCustomValidationCallback = (_, _, _, _) => true;
#endif

            var client = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(30)
            };

            client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("MuClient", "1.0"));
            return client;
        }

        /// <summary>
        /// Client for actual file downloads - NO decompression to get accurate byte counts
        /// </summary>
        private static HttpClient CreateDownloadClient()
        {
            var handler = new HttpClientHandler
            {
                // CRITICAL: No automatic decompression for downloads!
                // This ensures Content-Length matches actual bytes we read
                AutomaticDecompression = DecompressionMethods.None,
                AllowAutoRedirect = true,
                MaxAutomaticRedirections = 5,
                MaxConnectionsPerServer = MaxParallelChunks + 2
            };

#if DEBUG
            handler.ServerCertificateCustomValidationCallback = (_, _, _, _) => true;
#endif

            var client = new HttpClient(handler)
            {
                Timeout = HttpTimeout
            };

            client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("MuClient", "1.0"));
            client.DefaultRequestHeaders.Connection.Add("keep-alive");

            // Don't ask for compressed content - we want raw bytes
            // (If server sends compressed anyway, Content-Length will match)

            return client;
        }

        #endregion

        #region Lifecycle

        public LoadScene()
        {
            _loadingCts = new CancellationTokenSource();
        }

        public override async Task Load()
        {
            await base.Load();

            try
            {
                _backgroundTexture = MuGame.Instance.Content.Load<Texture2D>("Background");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[LoadScene] Background load failed: {ex.Message}");
            }

            _pixelTexture = new Texture2D(GraphicsDevice, 1, 1);
            _pixelTexture.SetData(new[] { Color.White });

            InitializeGraphics();
            _loadingView = new LoadingScreenView
            {
                ShowStats = true,
                FallbackTexture = _backgroundTexture,
                Subtitle = "Preparing",
                Title = "Game Data"
            };
            // Decode the loading kit now so later loading screens (character select, entering the world) have it.
            _ = LoadingScreenView.PreloadAsync();
            Controls.Add(_loadingView);
            await InitializeWorld();
        }

        private void InitializeGraphics()
        {
            _basicEffect = new BasicEffect(GraphicsDevice)
            {
                VertexColorEnabled = true,
                TextureEnabled = false,
                Projection = Matrix.CreateOrthographicOffCenter(
                    0, UiScaler.VirtualSize.X,
                    UiScaler.VirtualSize.Y, 0, 0, 1),
                View = Matrix.Identity,
                World = Matrix.Identity
            };
        }

        private async Task InitializeWorld()
        {
            var loadWorld = new LoadWorld();
            Controls.Add(loadWorld);
            await loadWorld.Initialize();
            World = loadWorld;
        }

        public override void AfterLoad()
        {
            base.AfterLoad();
            _ = PerformInitialLoadAndTransitionAsync();
        }

        #endregion

        #region Core Loading Logic

        private async Task PerformInitialLoadAndTransitionAsync()
        {
            var ct = _loadingCts.Token;

            try
            {
                string localZip = Path.Combine(Constants.DataPath, "Data.zip");
                string extractPath = Constants.DataPath;

                EnsureDirectoryExists(extractPath);

                bool zh = Localization.Loc.IsChinese;
                int retryRound = 0;
                while (!CheckAssetsExist(extractPath))
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        await DownloadAndExtractAssetsAsync(localZip, extractPath, ct);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception dlEx)
                    {
                        retryRound++;
                        Debug.WriteLine($"[LoadScene] Asset download/extract failed (round {retryRound}): {dlEx}");
                        SafeDeleteFile(localZip);
                        UpdateProgress(p =>
                        {
                            p.IsDownloading = false;
                            p.StatusText = zh
                                ? $"资源下载失败（第{retryRound}次重试中）：{dlEx.Message}"
                                : $"Asset download failed (retry #{retryRound}): {dlEx.Message}";
                        });
                        await Task.Delay(5000, ct);
                    }
                }

                UpdateProgress(p =>
                {
                    p.StatusText = zh ? "正在检查零件增量更新..." : "Checking modular updates...";
                    p.Progress = 0.9f;
                });
                await ApplyModularPartsPatchesAsync(extractPath, ct);
                UpdateProgress(p =>
                {
                    p.StatusText = zh ? "资源校验完成，正在进入游戏..." : "Assets ready.";
                    p.Progress = 1f;
                });
                await Task.Delay(250, ct);

                await GateDataManager.Instance.LoadData();
                await SkillDatabase.Initialize();

                await TransitionToNextSceneAsync(ct);
            }
            catch (OperationCanceledException)
            {
                Debug.WriteLine("[LoadScene] Loading cancelled.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[LoadScene] Critical error: {ex}");
                UpdateProgress(p => p.StatusText = Localization.Loc.IsChinese
                    ? $"加载异常：{ex.Message}，请重启客户端重试。"
                    : $"Error: {ex.Message}");
                // Never blindly transition into LoginScene if Data assets are missing (causes black screen).
                if (CheckAssetsExist(Constants.DataPath))
                {
                    await Task.Delay(3000, CancellationToken.None);
                    await TransitionToNextSceneAsync(CancellationToken.None);
                }
            }
        }

        #region Modular Parts Hot-Patcher

        private sealed class ModularPatchManifest
        {
            public int schemaVersion { get; set; }
            public ModularPatchArchive[] archives { get; set; }
            public ModularPatchPart[] parts { get; set; }
        }

        private sealed class ModularPatchArchive
        {
            public string id { get; set; }
            public string markerFile { get; set; }
            public string sha256 { get; set; }
            public string url { get; set; }
            public long size { get; set; }
        }

        private sealed class ModularPatchPart
        {
            public string id { get; set; }
            public string path { get; set; }
            public string sha256 { get; set; }
            public string url { get; set; }
            public long size { get; set; }
        }

        /// <summary>
        /// Downloads ONLY changed archive bundles (e.g. ClientAssets.zip once) and individual
        /// data/localization/UI files listed in patches.json, verified by SHA-256.
        /// Never touches unmodified files and never re-downloads Data.zip.
        /// </summary>
        private async Task ApplyModularPartsPatchesAsync(string dataRoot, CancellationToken ct)
        {
            string manifestUrl = MuGame.AppSettings?.MobilePatchManifestUrl;
            if (string.IsNullOrWhiteSpace(manifestUrl))
                manifestUrl = "https://luopeng.oss-cn-beijing.aliyuncs.com/mobile/patches.json";

            try
            {
                using var metaHttp = CreateMetadataClient();
                metaHttp.Timeout = TimeSpan.FromSeconds(8);
                string sep = manifestUrl.Contains('?') ? "&" : "?";
                string json = await metaHttp.GetStringAsync($"{manifestUrl}{sep}t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}", ct).ConfigureAwait(false);
                var manifest = System.Text.Json.JsonSerializer.Deserialize<ModularPatchManifest>(json);
                if (manifest == null)
                    return;

                bool extractedAny = false;

                // 1. Archive bundles (e.g. externalized UI/Remaster ClientAssets.zip — downloaded ONCE)
                if (manifest.archives != null && manifest.archives.Length > 0)
                {
                    using var archHttp = CreateDownloadClient();
                    foreach (var arch in manifest.archives)
                    {
                        if (arch == null || string.IsNullOrWhiteSpace(arch.url) || string.IsNullOrWhiteSpace(arch.markerFile))
                            continue;

                        string markerName = Path.GetFileName(arch.markerFile);
                        string markerPath = Path.Combine(dataRoot, markerName);
                        if (!string.IsNullOrWhiteSpace(arch.sha256) && File.Exists(markerPath))
                        {
                            string existing = File.ReadAllText(markerPath).Trim();
                            if (string.Equals(existing, arch.sha256, StringComparison.OrdinalIgnoreCase))
                                continue;
                        }

                        string tmpZip = Path.Combine(dataRoot, $".{markerName}.zip.part");
                        UpdateProgress(p =>
                        {
                            p.IsDownloading = true;
                            p.StatusText = Localization.Loc.IsChinese
                                ? "首次下载界面与高清贴图包（仅下载一次）..."
                                : "Downloading UI & texture pack (one-time)...";
                            p.Progress = 0f;
                        });

                        using (var resp = await archHttp.GetAsync(arch.url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                        {
                            resp.EnsureSuccessStatusCode();
                            long total = resp.Content.Headers.ContentLength ?? arch.size;
                            long got = 0;
                            long lastTick = 0;
                            await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                            await using var dst = new FileStream(tmpZip, FileMode.Create, FileAccess.Write, FileShare.None, 65536, true);
                            byte[] buf = new byte[65536];
                            int n;
                            while ((n = await src.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
                            {
                                await dst.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
                                got += n;
                                long now = Environment.TickCount64;
                                if (total > 0 && now - lastTick >= 150)
                                {
                                    lastTick = now;
                                    long snap = got;
                                    UpdateProgress(p =>
                                    {
                                        p.Progress = Math.Clamp((float)snap / total, 0f, 0.95f);
                                        p.StatusText = Localization.Loc.IsChinese
                                            ? $"下载界面资源包 {snap / 1048576.0:F1} / {total / 1048576.0:F1} MB..."
                                            : $"Downloading UI pack {snap / 1048576.0:F1} / {total / 1048576.0:F1} MB...";
                                    });
                                }
                            }
                        }

                        if (!string.IsNullOrWhiteSpace(arch.sha256))
                        {
                            string gotHash = ComputeFileSha256(tmpZip);
                            if (!string.Equals(gotHash, arch.sha256, StringComparison.OrdinalIgnoreCase))
                            {
                                SafeDeleteFile(tmpZip);
                                continue;
                            }
                        }

                        UpdateProgress(p =>
                        {
                            p.IsDownloading = false;
                            p.StatusText = Localization.Loc.IsChinese ? "正在解压界面资源包..." : "Extracting UI pack...";
                            p.Progress = 0.96f;
                        });

                        using (var zip = ZipFile.OpenRead(tmpZip))
                        {
                            string fullRoot = Path.GetFullPath(dataRoot);
                            foreach (var entry in zip.Entries)
                            {
                                if (string.IsNullOrEmpty(entry.Name))
                                    continue;
                                string relPath = entry.FullName.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
                                string destPath = Path.GetFullPath(Path.Combine(fullRoot, relPath));
                                if (!destPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                                    continue;
                                string destDir = Path.GetDirectoryName(destPath);
                                if (!string.IsNullOrEmpty(destDir))
                                    Directory.CreateDirectory(destDir);
                                entry.ExtractToFile(destPath, overwrite: true);
                            }
                        }

                        SafeDeleteFile(tmpZip);
                        if (!string.IsNullOrWhiteSpace(arch.sha256))
                            File.WriteAllText(markerPath, arch.sha256);
                        extractedAny = true;
                    }
                }

                if (extractedAny)
                {
                    Content.TextureLoader.Instance.RefreshExternalAssets();
                    _ = LoadingScreenView.PreloadAsync();
                }

                if (manifest.parts == null || manifest.parts.Length == 0)
                    return;

                var pending = new System.Collections.Generic.List<ModularPatchPart>();
                foreach (var part in manifest.parts)
                {
                    if (part == null || string.IsNullOrWhiteSpace(part.path) || string.IsNullOrWhiteSpace(part.url))
                        continue;

                    string rel = part.path.Replace('\\', '/').TrimStart('/');
                    if (rel.Contains("..", StringComparison.Ordinal))
                        continue;

                    string localPath = Path.Combine(dataRoot, rel.Replace('/', Path.DirectorySeparatorChar));
                    if (File.Exists(localPath) && !string.IsNullOrWhiteSpace(part.sha256))
                    {
                        string localHash = ComputeFileSha256(localPath);
                        if (string.Equals(localHash, part.sha256, StringComparison.OrdinalIgnoreCase))
                            continue;
                    }
                    pending.Add(part);
                }

                if (pending.Count == 0)
                    return;

                using var dlHttp = CreateDownloadClient();
                for (int i = 0; i < pending.Count; i++)
                {
                    var part = pending[i];
                    string rel = part.path.Replace('\\', '/').TrimStart('/');
                    string localPath = Path.Combine(dataRoot, rel.Replace('/', Path.DirectorySeparatorChar));
                    string dir = Path.GetDirectoryName(localPath);
                    if (!string.IsNullOrEmpty(dir))
                        Directory.CreateDirectory(dir);

                    int idx = i + 1;
                    int total = pending.Count;
                    UpdateProgress(p =>
                    {
                        p.StatusText = Localization.Loc.IsChinese
                            ? $"正在增量更新零件 ({idx}/{total}): {Path.GetFileName(rel)}"
                            : $"Updating part ({idx}/{total}): {Path.GetFileName(rel)}";
                        p.Progress = (float)i / total;
                    });

                    string tmpPath = localPath + ".part";
                    using var resp = await dlHttp.GetAsync(part.url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                    resp.EnsureSuccessStatusCode();
                    await using (var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
                    await using (var dst = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 32768, true))
                    {
                        await src.CopyToAsync(dst, ct).ConfigureAwait(false);
                    }

                    if (!string.IsNullOrWhiteSpace(part.sha256))
                    {
                        string gotHash = ComputeFileSha256(tmpPath);
                        if (!string.Equals(gotHash, part.sha256, StringComparison.OrdinalIgnoreCase))
                        {
                            try { File.Delete(tmpPath); } catch { }
                            continue;
                        }
                    }

                    File.Move(tmpPath, localPath, overwrite: true);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[LoadScene] Modular patch check skipped: {ex.Message}");
            }
        }

        private static string ComputeFileSha256(string path)
        {
            using var sha = System.Security.Cryptography.SHA256.Create();
            using var fs = File.OpenRead(path);
            byte[] hash = sha.ComputeHash(fs);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        #endregion

        private async Task DownloadAndExtractAssetsAsync(string localZip, string extractPath, CancellationToken ct)
        {
            bool zh = Localization.Loc.IsChinese;
            string[] urls = {
                MuGame.AppSettings?.MobileDataZipUrl,
                _dataPathUrl,
                Constants.DefaultDataPathUrl
            };
            Exception lastError = null;

            foreach (var url in urls.Where(u => !string.IsNullOrWhiteSpace(u)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    UpdateProgress(p =>
                    {
                        p.StatusText = zh ? "正在连接资源服务器..." : "Connecting...";
                        p.IsDownloading = true;
                        p.Progress = 0;
                    });

                    // Clear speed samples for fresh calculation
                    while (_speedSamples.TryDequeue(out _)) { }

                    await DownloadFileAsync(url, localZip, ct);

                    // Verify download completed correctly
                    if (!File.Exists(localZip))
                        throw new IOException("Download failed - file not created");

                    var fileInfo = new FileInfo(localZip);
                    if (fileInfo.Length == 0)
                        throw new IOException("Download failed - file is empty");

                    lastError = null;
                    break;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    lastError = ex;
                    Debug.WriteLine($"[LoadScene] Download failed from {url}: {ex.Message}");
                    SafeDeleteFile(localZip);
                    UpdateProgress(p => p.StatusText = zh ? "正在切换备用下载源..." : "Trying alternative source...");
                    await Task.Delay(RetryDelayMs, ct);
                }
            }

            if (lastError != null)
                throw new InvalidOperationException(zh ? "资源包下载失败，请检查网络后重试。" : "Failed to download from all sources.", lastError);

            // Extract
            UpdateProgress(p =>
            {
                p.StatusText = zh ? "正在解压游戏资源（首次启动需几分钟）..." : "Extracting...";
                p.IsDownloading = false;
                p.Progress = 0f;
            });

            await ExtractZipWithProgressAsync(localZip, extractPath, ct);

            UpdateProgress(p => p.StatusText = zh ? "正在清理临时文件..." : "Cleaning up...");
            SafeDeleteFile(localZip);
        }

        private async Task TransitionToNextSceneAsync(CancellationToken ct)
        {
            Type nextSceneType;

            if (OperatingSystem.IsAndroid() &&
                (string.IsNullOrWhiteSpace(MuGame.AppSettings?.ConnectServerHost) ||
                 MuGame.AppSettings.ConnectServerHost == "127.0.0.1"))
                nextSceneType = typeof(ServerConfigScene);
            else
                nextSceneType = Constants.ENTRY_SCENE == typeof(LoadScene)
                    ? typeof(LoginScene)
                    : Constants.ENTRY_SCENE;

            UpdateProgress(p =>
            {
                p.StatusText = $"Loading {nextSceneType.Name}...";
                p.Progress = 0f;
                p.IsDownloading = false;
            });

            var nextScene = (BaseScene)Activator.CreateInstance(nextSceneType)!;
            await nextScene.InitializeWithProgressReporting((text, prog) =>
                UpdateProgress(p => { p.StatusText = text; p.Progress = prog; }));

            UpdateProgress(p => { p.StatusText = "Starting..."; p.Progress = 1f; });
            await Task.Delay(200, ct);
            MuGame.Instance.ChangeScene(nextScene);
        }

        #endregion

        #region Download Implementation

        private async Task DownloadFileAsync(string url, string destination, CancellationToken ct)
        {
            // Step 1: Get file info
            var (totalSize, supportsRanges) = await GetFileInfoAsync(url, ct);

            Debug.WriteLine($"[LoadScene] File size: {totalSize}, Ranges: {supportsRanges}");

            // Step 2: Choose download strategy
            if (totalSize > 0 && supportsRanges && totalSize > ChunkSize * 2)
            {
                try
                {
                    await DownloadParallelAsync(url, destination, totalSize, ct);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[LoadScene] Parallel download failed ({ex.Message}), falling back to sequential stream...");
                    SafeDeleteFile(destination);
                    await DownloadSequentialAsync(url, destination, totalSize, ct);
                }
            }
            else
            {
                await DownloadSequentialAsync(url, destination, totalSize, ct);
            }
        }

        private async Task<(long Size, bool SupportsRanges)> GetFileInfoAsync(string url, CancellationToken ct)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Head, url);
                using var response = await MetadataClient.Value.SendAsync(request, ct);
                response.EnsureSuccessStatusCode();

                long size = response.Content.Headers.ContentLength ?? -1;
                bool ranges = response.Headers.AcceptRanges.Contains("bytes");

                return (size, ranges);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[LoadScene] HEAD request failed: {ex.Message}");
                return (-1, false);
            }
        }

        #endregion

        #region Sequential Download

        private async Task DownloadSequentialAsync(string url, string destination, long expectedSize, CancellationToken ct)
        {
            byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferSize);

            try
            {
                using var response = await DownloadClient.Value.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
                response.EnsureSuccessStatusCode();

                // Use actual Content-Length from response (more reliable)
                long totalBytes = response.Content.Headers.ContentLength ?? expectedSize;
                if (totalBytes <= 0) totalBytes = expectedSize;

                UpdateProgress(p =>
                {
                    p.TotalBytes = totalBytes;
                    p.DownloadedBytes = 0;
                    p.StatusText = "Downloading...";
                });

                var stopwatch = Stopwatch.StartNew();
                var lastUpdate = Stopwatch.StartNew();
                long downloadedBytes = 0;

                await using var source = await response.Content.ReadAsStreamAsync(ct);
                await using var dest = new FileStream(destination, FileMode.Create, FileAccess.Write,
                    FileShare.None, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);

                int bytesRead;
                while ((bytesRead = await source.ReadAsync(buffer.AsMemory(0, BufferSize), ct)) > 0)
                {
                    await dest.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
                    downloadedBytes += bytesRead;

                    if (lastUpdate.Elapsed >= SpeedUpdateInterval)
                    {
                        lastUpdate.Restart();
                        ReportProgress(downloadedBytes, totalBytes);
                    }
                }

                await dest.FlushAsync(ct);
                ReportProgress(downloadedBytes, downloadedBytes); // Use actual size for 100%

                UpdateProgress(p => p.StatusText = "Download complete!");
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        #endregion

        #region Parallel Chunked Download

        private async Task DownloadParallelAsync(string url, string destination, long totalSize, CancellationToken ct)
        {
            UpdateProgress(p =>
            {
                p.TotalBytes = totalSize;
                p.DownloadedBytes = 0;
                p.StatusText = "Downloading...";
            });

            // Pre-allocate file
            await using (var fs = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.SetLength(totalSize);
            }

            // Calculate chunks
            var chunks = new List<ChunkInfo>();
            long position = 0;
            int index = 0;

            while (position < totalSize)
            {
                long end = Math.Min(position + ChunkSize - 1, totalSize - 1);
                chunks.Add(new ChunkInfo
                {
                    Index = index++,
                    Start = position,
                    End = end,
                    Size = end - position + 1
                });
                position = end + 1;
            }

            // Track progress per chunk
            var chunkDownloaded = new long[chunks.Count];
            var lastUpdateTime = Stopwatch.StartNew();
            var downloadStart = Stopwatch.StartNew();

            // Semaphore to limit parallelism
            using var semaphore = new SemaphoreSlim(MaxParallelChunks);

            var tasks = chunks.Select(async chunk =>
            {
                await semaphore.WaitAsync(ct);
                try
                {
                    await DownloadChunkWithRetryAsync(url, destination, chunk, bytes =>
                    {
                        // Track this chunk's progress (not cumulative, just this chunk)
                        Interlocked.Exchange(ref chunkDownloaded[chunk.Index], bytes);

                        if (lastUpdateTime.Elapsed >= SpeedUpdateInterval)
                        {
                            lock (_progressLock)
                            {
                                if (lastUpdateTime.Elapsed >= SpeedUpdateInterval)
                                {
                                    lastUpdateTime.Restart();
                                    long total = chunkDownloaded.Sum();
                                    ReportProgress(total, totalSize);
                                }
                            }
                        }
                    }, ct);
                }
                finally
                {
                    semaphore.Release();
                }
            }).ToArray();

            await Task.WhenAll(tasks);

            // Final progress
            ReportProgress(totalSize, totalSize);
            UpdateProgress(p => p.StatusText = "Download complete!");

            // Verify file size
            var actualSize = new FileInfo(destination).Length;
            if (actualSize != totalSize)
            {
                throw new IOException($"Download size mismatch: expected {totalSize}, got {actualSize}");
            }
        }

        private sealed class ChunkInfo
        {
            public int Index { get; set; }
            public long Start { get; set; }
            public long End { get; set; }
            public long Size { get; set; }
        }

        private async Task DownloadChunkWithRetryAsync(
            string url, string destination, ChunkInfo chunk,
            Action<long> onProgress, CancellationToken ct)
        {
            Exception lastError = null;

            for (int attempt = 1; attempt <= MaxRetryAttempts; attempt++)
            {
                try
                {
                    await DownloadChunkWithStallGuardAsync(url, destination, chunk, onProgress, ct);
                    return;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    lastError = ex;
                    Debug.WriteLine($"[LoadScene] Chunk {chunk.Index} attempt {attempt} failed: {ex.Message}");

                    // Reset progress for this chunk on retry
                    onProgress?.Invoke(0);

                    if (attempt < MaxRetryAttempts)
                        await Task.Delay(RetryDelayMs * attempt, ct);
                }
            }

            throw new IOException($"Chunk {chunk.Index} failed after {MaxRetryAttempts} attempts", lastError);
        }

        /// <summary>
        /// Runs one chunk attempt and gives it up when no byte arrives for <see cref="StallTimeout"/>.
        /// The Android HTTP handler neither times out nor cancels a read on a dead connection, so a
        /// stalled chunk would otherwise keep the whole download waiting forever.
        /// </summary>
        private async Task DownloadChunkWithStallGuardAsync(
            string url, string destination, ChunkInfo chunk,
            Action<long> onProgress, CancellationToken ct)
        {
            var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            long lastActivity = Stopwatch.GetTimestamp();

            Task attempt = Task.Run(() => DownloadChunkAsync(url, destination, chunk, bytes =>
            {
                Interlocked.Exchange(ref lastActivity, Stopwatch.GetTimestamp());
                onProgress?.Invoke(bytes);
            }, attemptCts.Token), ct);

            while (true)
            {
                Task finished = await Task.WhenAny(attempt, Task.Delay(StallCheckInterval, ct));
                if (finished == attempt)
                    break;

                ct.ThrowIfCancellationRequested();

                if (Stopwatch.GetElapsedTime(Interlocked.Read(ref lastActivity)) < StallTimeout)
                    continue;

                // The attempt may be blocked in a read that ignores cancellation: leave it behind (it
                // releases its own buffer and handles once the connection finally drops) and retry.
                attemptCts.Cancel();
                await Task.WhenAny(attempt, Task.Delay(StallAbandonGraceMs, CancellationToken.None));
                _ = attempt.ContinueWith(static t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                throw new TimeoutException($"No data received for {StallTimeout.TotalSeconds:F0} s");
            }

            attemptCts.Dispose();
            await attempt;
        }

        private async Task DownloadChunkAsync(
            string url, string destination, ChunkInfo chunk,
            Action<long> onProgress, CancellationToken ct)
        {
            byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferSize);

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Range = new RangeHeaderValue(chunk.Start, chunk.End);

                using var response = await DownloadClient.Value.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);

                if (response.StatusCode != HttpStatusCode.PartialContent &&
                    response.StatusCode != HttpStatusCode.OK)
                {
                    throw new HttpRequestException($"Unexpected status: {response.StatusCode}");
                }

                await using var source = await response.Content.ReadAsStreamAsync(ct);
                await using var dest = new FileStream(destination, FileMode.Open, FileAccess.Write, FileShare.Write,
                    BufferSize, FileOptions.Asynchronous);

                dest.Seek(chunk.Start, SeekOrigin.Begin);

                long bytesWritten = 0;
                long maxBytes = chunk.Size; // Don't read more than chunk size!
                int bytesRead;

                while (bytesWritten < maxBytes &&
                       (bytesRead = await source.ReadAsync(buffer.AsMemory(0, (int)Math.Min(BufferSize, maxBytes - bytesWritten)), ct)) > 0)
                {
                    await dest.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
                    bytesWritten += bytesRead;
                    onProgress?.Invoke(bytesWritten);
                }

                // Verify we got the expected amount
                if (bytesWritten != chunk.Size)
                {
                    throw new IOException($"Chunk size mismatch: expected {chunk.Size}, got {bytesWritten}");
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        #endregion

        #region Progress Tracking

        private void ReportProgress(long downloaded, long total)
        {
            // Clamp to prevent > 100%
            downloaded = Math.Min(downloaded, total);

            // Add sample for speed calculation
            long now = Stopwatch.GetTimestamp();
            _speedSamples.Enqueue((now, downloaded));

            while (_speedSamples.Count > MaxSpeedSamples)
                _speedSamples.TryDequeue(out _);

            // Calculate speed
            double speed = 0;
            var samples = _speedSamples.ToArray();

            if (samples.Length >= 2)
            {
                var oldest = samples[0];
                var newest = samples[^1];
                double seconds = (newest.Ticks - oldest.Ticks) / (double)Stopwatch.Frequency;

                if (seconds > 0.1)
                    speed = (newest.Bytes - oldest.Bytes) / seconds;
            }

            // Calculate ETA
            TimeSpan? eta = null;
            if (speed > 100 && total > 0 && downloaded < total)
            {
                double remaining = total - downloaded;
                double seconds = remaining / speed;
                if (seconds is > 0 and < 86400)
                    eta = TimeSpan.FromSeconds(seconds);
            }

            UpdateProgress(p =>
            {
                p.DownloadedBytes = downloaded;
                p.TotalBytes = total;
                p.Progress = total > 0 ? Math.Min(1f, (float)downloaded / total) : 0;
                p.SpeedBytesPerSecond = speed;
                p.EstimatedTimeRemaining = eta;
                p.IsDownloading = true;
            });
        }

        private void UpdateProgress(Action<DownloadProgress> update)
        {
            lock (_progressLock)
            {
                update(_currentProgress);
            }
        }

        private DownloadProgress GetProgress()
        {
            lock (_progressLock)
            {
                return new DownloadProgress
                {
                    StatusText = _currentProgress.StatusText,
                    Progress = _currentProgress.Progress,
                    DownloadedBytes = _currentProgress.DownloadedBytes,
                    TotalBytes = _currentProgress.TotalBytes,
                    SpeedBytesPerSecond = _currentProgress.SpeedBytesPerSecond,
                    EstimatedTimeRemaining = _currentProgress.EstimatedTimeRemaining,
                    IsDownloading = _currentProgress.IsDownloading
                };
            }
        }

        #endregion

        #region Extraction

        private async Task ExtractZipWithProgressAsync(string zipPath, string outputDirectory, CancellationToken ct)
        {
            await Task.Run(() =>
            {
                using var archive = ZipFile.OpenRead(zipPath);
                var entries = archive.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToArray();

                if (entries.Length == 0)
                    throw new InvalidDataException("ZIP archive is empty.");

                int processed = 0;
                var stopwatch = Stopwatch.StartNew();
                string outputFullPath = Path.GetFullPath(outputDirectory);

                foreach (var entry in entries)
                {
                    ct.ThrowIfCancellationRequested();

                    string relativePath = NormalizeEntryPath(entry.FullName);
                    string fullPath = Path.GetFullPath(Path.Combine(outputDirectory, relativePath));

                    // Security: prevent path traversal
                    if (!fullPath.StartsWith(outputFullPath, StringComparison.OrdinalIgnoreCase))
                    {
                        Debug.WriteLine($"[Extract] Skipping unsafe path: {entry.FullName}");
                        continue;
                    }

                    string dir = Path.GetDirectoryName(fullPath);
                    if (!string.IsNullOrEmpty(dir))
                        Directory.CreateDirectory(dir);

                    try
                    {
                        entry.ExtractToFile(fullPath, overwrite: true);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[Extract] Failed: {entry.Name} - {ex.Message}");
                    }

                    processed++;

                    if (stopwatch.ElapsedMilliseconds >= 100)
                    {
                        stopwatch.Restart();
                        float progress = (float)processed / entries.Length;
                        UpdateProgress(p =>
                        {
                            p.Progress = progress;
                            p.StatusText = $"Extracting: {entry.Name}";
                        });
                    }
                }

                UpdateProgress(p =>
                {
                    p.Progress = 1f;
                    p.StatusText = "Extraction complete!";
                });
                try
                {
                    File.WriteAllText(Path.Combine(outputDirectory, ".assets_ready_v1"), DateTimeOffset.UtcNow.ToString("O"));
                }
                catch { }
            }, ct);
        }

        private static string NormalizeEntryPath(string entryFullName)
        {
            string normalized = entryFullName.Replace('\\', '/');

            // Remove common root prefixes
            foreach (var prefix in new[] { "Data/", "data/" })
            {
                if (normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    normalized = normalized[prefix.Length..];
                    break;
                }
            }

            return normalized.Replace('/', Path.DirectorySeparatorChar);
        }

        #endregion

        #region Helpers

        private static void EnsureDirectoryExists(string path)
        {
            if (!Directory.Exists(path))
                Directory.CreateDirectory(path);
        }

        private static bool CheckAssetsExist(string dataPath)
        {
            try
            {
                // Verify core game asset folders & files actually exist (prevents a leftover
                // .part/.tmp file or an interrupted half-extraction from skipping download and
                // causing a permanent black screen or invisible monsters on any platform).
                string world1 = Path.Combine(dataPath, "World1");
                string iface = Path.Combine(dataPath, "Interface");
                string local = Path.Combine(dataPath, "Local");
                string player = Path.Combine(dataPath, "Player");
                string monster = Path.Combine(dataPath, "Monster");
                string world95 = Path.Combine(dataPath, "World95");

                if (!Directory.Exists(world1) || !Directory.Exists(iface) ||
                    !Directory.Exists(local) || !Directory.Exists(player) ||
                    !Directory.Exists(monster))
                    return false;

                if (File.Exists(Path.Combine(dataPath, ".assets_ready_v1")))
                    return true;

                // Legacy installs without marker: ensure Monster/ wasn't truncated mid-extract
                // and World95/ (alphabetically near end of Data.zip) is present.
                if (!Directory.Exists(world95))
                    return false;

                int monsterCount = 0;
                foreach (var _ in Directory.EnumerateFiles(monster))
                {
                    if (++monsterCount >= 500)
                        break;
                }

                return monsterCount >= 500 &&
                       Directory.EnumerateFiles(world1).Any() &&
                       Directory.EnumerateFiles(iface).Any();
            }
            catch { return false; }
        }

        private static void SafeDeleteFile(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception ex) { Debug.WriteLine($"[Delete] {ex.Message}"); }
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes < 0) return "?";
            string[] units = { "B", "KB", "MB", "GB" };
            int i = 0;
            double size = bytes;
            while (size >= 1024 && i < units.Length - 1) { size /= 1024; i++; }
            return $"{size:F1} {units[i]}";
        }

        private static string FormatSpeed(double bytesPerSecond)
        {
            if (bytesPerSecond <= 0) return "-- MB/s";
            if (bytesPerSecond >= 1024 * 1024)
                return $"{bytesPerSecond / (1024 * 1024):F1} MB/s";
            if (bytesPerSecond >= 1024)
                return $"{bytesPerSecond / 1024:F0} KB/s";
            return $"{bytesPerSecond:F0} B/s";
        }

        private static string FormatEta(TimeSpan? eta)
        {
            if (!eta.HasValue) return "--:--";
            var ts = eta.Value;
            if (ts.TotalHours >= 1) return $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}";
            return $"{ts.Minutes}:{ts.Seconds:D2}";
        }

        #endregion

        #region Update & Draw

        public override void Update(GameTime gameTime)
        {
            if (Status == GameControlStatus.NonInitialized)
                _ = Initialize();

            if (Status != GameControlStatus.Ready || !Visible) return;

            base.Update(gameTime);
        }

        public override void Draw(GameTime gameTime)
        {
            if (Status != GameControlStatus.Ready || !Visible)
                return;

            GraphicsDevice.Clear(new Color(12, 12, 20));
            var progress = GetProgress();
            _loadingView.Progress = progress.Progress;
            _loadingView.StatusText = progress.StatusText;
            _loadingView.SizeText = $"{FormatBytes(progress.DownloadedBytes)} / {FormatBytes(progress.TotalBytes)}";
            _loadingView.SpeedText = FormatSpeed(progress.SpeedBytesPerSecond);
            _loadingView.EtaText = FormatEta(progress.EstimatedTimeRemaining);
            _loadingView.Visible = true;
            DrawLoadingView(_loadingView, gameTime);
        }


        #endregion

        #region Disposal

        public override void Dispose()
        {
            if (_isDisposed) return;
            _loadingCts?.Cancel();
            _loadingCts?.Dispose();
            _basicEffect?.Dispose();
            _pixelTexture?.Dispose();
            _isDisposed = true;
            base.Dispose();
        }

        #endregion
    }
}
