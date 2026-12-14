using Client.Main.Configuration;
using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Controls;
using Client.Main.Controls.UI;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Data;
using Client.Main.Diagnostics;
using Client.Main.Graphics;
using Client.Main.Networking;
using Client.Main.Objects;
using Client.Main.Scenes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Client.Telemetry;


namespace Client.Main
{
    public class MuGame : Game
    {
        private const string LocalSettingsFileName = "appsettings.local.json";
        public readonly record struct SlowFrameSnapshot(
            long Sequence,
            long FrameIndex,
            long ObservedTimestamp,
            double CpuFrameMs,
            double UpdateMs,
            double DrawMs,
            double AllocatedKb,
            double UpdateAllocatedKb,
            double DrawAllocatedKb,
            double ProcessAllocatedKb,
            UpdatePassProfiler.Snapshot UpdatePasses,
            RenderPassProfiler.Snapshot RenderPasses,
            double LongestObjectUpdateMs,
            string LongestObjectUpdateType,
            string LongestObjectUpdateName,
            ushort LongestObjectUpdateNetworkId);

        public readonly record struct DrawExceptionSnapshot(
            long Sequence,
            long FrameIndex,
            long ObservedTimestamp,
            string Phase,
            string ExceptionType,
            string Message);

        private const int MaxMainThreadActionsPerFrame = 96;
        private static readonly TimeSpan MaxMainThreadActionTimePerFrame = TimeSpan.FromMilliseconds(2);
        private const int FastLoadingMaxMainThreadActionsPerFrame = 256;
        private static readonly TimeSpan FastLoadingMaxMainThreadActionTimePerFrame = TimeSpan.FromMilliseconds(22);
        private static int _fastLoadingDepth;
        private static readonly TimeSpan SimulationFixedStep = TimeSpan.FromSeconds(1.0 / 60.0);

        public static bool IsFastLoadingActive => Volatile.Read(ref _fastLoadingDepth) > 0;

        public static void BeginFastLoading() => Interlocked.Increment(ref _fastLoadingDepth);

        public static void EndFastLoading()
        {
            int next = Interlocked.Decrement(ref _fastLoadingDepth);
            if (next < 0)
                Interlocked.Exchange(ref _fastLoadingDepth, 0);
        }
        private const int SimulationMaxStepsPerFrame = 4;
        private static readonly TimeSpan SimulationMaxAcceptedElapsed = TimeSpan.FromMilliseconds(250);
        // Static Fields
        private static Controllers.TaskScheduler _taskScheduler;
        private static readonly MainThreadDispatcher _mainThreadDispatcher = new(null, MaxMainThreadActionsPerFrame, MaxMainThreadActionTimePerFrame);
        private static int _mainThreadId;
        private static readonly FrameProfiler _frameProfiler = new();
        private static long _slowFrameSequence;
        private static SlowFrameSnapshot _latestSlowFrame;
        private static long _drawExceptionSequence;
        private static DrawExceptionSnapshot _latestDrawException;

        // Static Properties
        public static MuGame Instance { get; private set; }
        public static Random Random { get; } = new Random();
        public static IConfiguration AppConfiguration { get; private set; }
        public static ILoggerFactory AppLoggerFactory { get; private set; }
        public static ILoggerProvider PlatformLoggerProvider { get; set; }
        public static Action PlatformExitHandler { get; set; }

        public static void QuitApplication()
        {
            try { Network?.MarkIntentionalExit(); } catch { }
            ScheduleOnMainThread(() =>
            {
                var handler = PlatformExitHandler;
                if (handler != null)
                {
                    handler();
                    return;
                }
#if !IOS
                Instance?.Exit();
                if (OperatingSystem.IsAndroid())
                    Environment.Exit(0);
#endif
            });
        }
        public static MuOnlineSettings AppSettings { get; private set; }
        public static NetworkManager Network { get; private set; }
        public static string ConfigDirectory { get; private set; }
        public static string LocalSettingsPath => Path.Combine(ConfigDirectory ?? AppContext.BaseDirectory, LocalSettingsFileName);
        public static Controllers.TaskScheduler TaskScheduler => _taskScheduler;
        public static int FrameIndex { get; private set; }
        public static int MainThreadPendingActions => _mainThreadDispatcher.PendingCount;
        public static bool IsMainThread => _mainThreadId != 0 && Environment.CurrentManagedThreadId == _mainThreadId;
        public static int MainThreadProcessedActionsLastFrame => _mainThreadDispatcher.LastProcessedCount;
        public static long MainThreadProcessedActionsTotal => _mainThreadDispatcher.TotalProcessedCount;
        public static double MainThreadProcessingMs => _mainThreadDispatcher.LastProcessDurationMs;
        public static double MainThreadLongestActionMs => _mainThreadDispatcher.LastLongestActionDurationMs;
        public static double MainThreadLongestActionQueueMs => _mainThreadDispatcher.LastLongestActionQueueMs;
        public static string MainThreadLongestActionName => _mainThreadDispatcher.LastLongestActionName;
        public static bool MainThreadBudgetExceeded => _mainThreadDispatcher.LastBudgetExceeded;
        public static double MainThreadBudgetOverrunMs => _mainThreadDispatcher.LastBudgetOverrunMs;
        public static MainThreadDispatcher.SlowActionSnapshot MainThreadLatestSlowAction => _mainThreadDispatcher.LatestSlowAction;
        public static int LastSimulationStepCount { get; private set; }
        public static double LastSimulationAcceptedElapsedMs { get; private set; }
        public static double LastSimulationAccumulationAlpha { get; private set; }
        public static FrameProfiler.Snapshot FramePerformance => _frameProfiler.Current;
        public static SlowFrameSnapshot LatestSlowFrame => _latestSlowFrame;
        public static DrawExceptionSnapshot LatestDrawException => _latestDrawException;
        public static TelemetryPublisher Diagnostics => Instance?._telemetryPublisher;

        // Instance Fields
        private readonly GraphicsDeviceManager _graphics;
        private ILogger _logger = AppLoggerFactory?.CreateLogger<MuGame>();
        private readonly DeterministicFrameClock _simulationClock = new(
            SimulationFixedStep,
            SimulationMaxStepsPerFrame,
            SimulationMaxAcceptedElapsed);
        private bool _networkDisposed = false;
        private CharacterState _characterState;
        private ScopeManager _scopeManager;
        private readonly SemaphoreSlim _sceneChangeLock = new(1, 1);
        private int _sceneChangeGeneration;
        private float _scaleFactor;
        private TelemetryPublisher _telemetryPublisher;
        private bool _effectCacheValid = false;
        private Point _lastEffectTargetSize;
        private Matrix _cachedEffectOrtho;
        private Vector2 _cachedEffectResolution;
        private Vector2 _lastValidMouseInBackBuffer;
        private Vector2 _lastMouseRayBackBufferPos = new Vector2(float.NaN, float.NaN);
        private Point _lastMouseRayBackBufferSize;
        private ulong _lastMouseRayCameraVersion = ulong.MaxValue;
        private int _mobileViewWidth;
        private int _mobileViewHeight;
        private int _mobileSurfaceWidth;
        private int _mobileSurfaceHeight;
        private Rectangle _lastSyncedClientBounds;
        private int _lastMobileApplyWidth;
        private int _lastMobileApplyHeight;
        private Rectangle _lastMobileApplyBounds;
        private int _mobileApplyRetryCount;
        private long _lastMobileApplyTickMs;
        private long _lastMobileMemoryTrimTickMs;
        private int _lastSlowFrameEventFrame = -1000;
        private int _lastHighAllocationEventFrame = -1000;
        // Black-frame diagnostics: throttled frame indexes of the last logged
        // empty-world frame, black fallback (no recovery) and recovery present.
        private int _lastEmptyWorldFrameLog = -100000;
        private int _lastBlackFallbackLog = -100000;
        private int _lastRecoveryFallbackLog = -100000;
        private const double SlowCpuFrameEventThresholdMs = 25d;
        private const double HighAllocationFrameThresholdKb = 256d;
        private const int PassiveDetailedProfileIntervalFrames = 15;
        private const double DetailedProfileContinuationThresholdMs = 16.0d;
        private static readonly Color FallbackClearColor = new(12, 12, 20);
        private string _currentDrawPhase = "Idle";
        private bool _detailedPassProfilingThisFrame;
        private long _lastUserInteractionTicks = Stopwatch.GetTimestamp();
        private long _lastPacedFrameTicks = Stopwatch.GetTimestamp();
        private const double AfkPowerSaveIdleSeconds = 25.0;
        private const int AfkPowerSaveFps = 15;

        // Public Instance Properties
        public BaseScene ActiveScene { get; private set; }
        public int Width => _graphics.PreferredBackBufferWidth;
        public int Height => _graphics.PreferredBackBufferHeight;
        public bool IsVSyncEnabled => _graphics.SynchronizeWithVerticalRetrace;
        public GameWindow GameWindow => this.Window;
        public MouseState PrevMouseState { get; private set; }
        public MouseState Mouse { get; set; }
        public MouseState PrevUiMouseState { get; private set; }
        public MouseState UiMouseState { get; private set; }
        public Point UiMousePosition { get; private set; }
        public KeyboardState PrevKeyboard { get; private set; }
        public KeyboardState Keyboard { get; private set; }
        public TouchCollection PrevTouchState { get; private set; }
        public TouchCollection Touch { get; private set; }
        public TouchLocation PrimaryTouch { get; private set; }
        public Point UiTouchPosition { get; private set; }
        public Ray MouseRay { get; private set; }
        /// <summary>
        /// Mouse position converted to back buffer space (for 3D raycasting).
        /// In fullscreen borderless mode, window size may differ from back buffer size.
        /// </summary>
        public Vector2 MouseInBackBuffer { get; private set; }
        public GameTime GameTime { get; private set; }
        public DepthStencilState DisableDepthMask { get; } = new DepthStencilState
        {
            DepthBufferEnable = true,
            DepthBufferWriteEnable = false
        };

        // Constructors
        public MuGame()
        {
            _mainThreadId = Environment.CurrentManagedThreadId;
            Instance = this;

            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            _graphics = new GraphicsDeviceManager(this)
            {
                PreferredBackBufferWidth = 1280,
                PreferredBackBufferHeight = 720,
                // MSAA lives on the scene render target (Constants.MSAA_SAMPLES); the backbuffer never needs it.
                PreferMultiSampling = false,
                HardwareModeSwitch = false // Required for dynamic resolution changes at runtime
            };

#if WINDOWS_DX && !NATIVE_BACKEND
            // UI render caches switch targets while drawing. On DX11 the preserved backbuffer can
            // resume their drawing without the additional full-window scene copy.
            _graphics.PreparingDeviceSettings += (_, args) =>
                args.GraphicsDeviceInformation.PresentationParameters.RenderTargetUsage = RenderTargetUsage.PreserveContents;
#endif

            if (OperatingSystem.IsAndroid())
            {
                _graphics.IsFullScreen = true;
                _graphics.SupportedOrientations = DisplayOrientation.LandscapeLeft | DisplayOrientation.LandscapeRight;
                _graphics.SynchronizeWithVerticalRetrace = true;
                // Let VSync pace presentation without a second fixed 60 Hz clock; IsFixedTimeStep=true
                // with VSync causes double-wait & catch-up Update spirals that trap mobile FPS at 20-29.
                IsFixedTimeStep = false;
                TargetElapsedTime = TimeSpan.FromSeconds(1.0 / 60.0);
            }
            else if (OperatingSystem.IsIOS())
            {
                _graphics.IsFullScreen = true;
                _graphics.SynchronizeWithVerticalRetrace = true;
                IsFixedTimeStep = false;
                TargetElapsedTime = TimeSpan.FromMilliseconds(16.67);
            }
            else
            {
                bool runUncapped = Constants.UNLIMITED_FPS || Constants.DISABLE_VSYNC;
                _graphics.SynchronizeWithVerticalRetrace = !runUncapped;
                IsFixedTimeStep = false;
                TargetElapsedTime = runUncapped
                    ? TimeSpan.FromMilliseconds(1)
                    : TimeSpan.FromSeconds(1.0 / 60.0);
            }

            _graphics.GraphicsProfile = GraphicsProfile.HiDef;
            _graphics.PreferredBackBufferFormat = SurfaceFormat.Color;
            _graphics.PreferredDepthStencilFormat = DepthFormat.Depth24Stencil8;
            _graphics.ApplyChanges();

            // UiScaler configuration moved to Initialize() - Window.ClientBounds may be invalid in constructor

            Content.RootDirectory = "Content";

            if (!OperatingSystem.IsAndroid() && !OperatingSystem.IsIOS())
                IsMouseVisible = true;

            // Register handler for game exit (X button, Alt+F4, etc.)
            // This ensures proper cleanup and process termination.
            this.Exiting += OnGameExiting;
        }

        /// <summary>
        /// Schedules an action to be executed on the main game thread during the next Update cycle.
        /// </summary>
        /// <param name="action">The action to execute.</param>
        public static void ScheduleOnMainThread(
            Action action,
            MainThreadDispatcher.WorkPriority priority = MainThreadDispatcher.WorkPriority.Normal,
            string name = null)
        {
            _mainThreadDispatcher.Enqueue(action, priority, name);
        }

        /// <summary>
        /// Schedules a stateful action to be executed on the main game thread without creating a closure.
        /// </summary>
        public static void ScheduleOnMainThread<TState>(
            Action<TState> action,
            TState state,
            MainThreadDispatcher.WorkPriority priority = MainThreadDispatcher.WorkPriority.Normal,
            string name = null)
        {
            _mainThreadDispatcher.Enqueue(action, state, priority, name);
        }

        /// <summary>
        /// Schedules an async action to be started on the main game thread.
        /// </summary>
        public static void ScheduleOnMainThread(
            Func<Task> action,
            MainThreadDispatcher.WorkPriority priority = MainThreadDispatcher.WorkPriority.Normal,
            string name = null)
        {
            _mainThreadDispatcher.Enqueue(action, priority, name);
        }

        /// <summary>
        /// Suspends the current async workflow until the dispatcher reaches the next update.
        /// The continuation is completed on the game thread, which allows expensive scene and
        /// world transitions to be split into named, frame-budgeted phases without touching
        /// graphics resources from a worker thread.
        /// </summary>
        public static MainThreadNextFrameAwaitable YieldToNextFrameAsync(
            string name,
            MainThreadDispatcher.WorkPriority priority = MainThreadDispatcher.WorkPriority.High)
            => new(
                _mainThreadDispatcher,
                priority,
                string.IsNullOrWhiteSpace(name) ? "MainThread.Yield" : name);

        /// <summary>
        /// Awaitable which schedules the async state-machine continuation itself for the next
        /// dispatcher frame. Unlike completing a TaskCompletionSource inside the dispatcher,
        /// this cannot resume a chain of parent async methods inline in the current action.
        /// </summary>
        public readonly struct MainThreadNextFrameAwaitable
        {
            private readonly MainThreadDispatcher _dispatcher;
            private readonly MainThreadDispatcher.WorkPriority _priority;
            private readonly string _name;

            internal MainThreadNextFrameAwaitable(
                MainThreadDispatcher dispatcher,
                MainThreadDispatcher.WorkPriority priority,
                string name)
            {
                _dispatcher = dispatcher;
                _priority = priority;
                _name = name;
            }

            public Awaiter GetAwaiter() => new(_dispatcher, _priority, _name);

            public readonly struct Awaiter : ICriticalNotifyCompletion
            {
                private readonly MainThreadDispatcher _dispatcher;
                private readonly MainThreadDispatcher.WorkPriority _priority;
                private readonly string _name;

                internal Awaiter(
                    MainThreadDispatcher dispatcher,
                    MainThreadDispatcher.WorkPriority priority,
                    string name)
                {
                    _dispatcher = dispatcher;
                    _priority = priority;
                    _name = name;
                }

                public bool IsCompleted => false;
                public void GetResult() { }

                public void OnCompleted(Action continuation)
                    => QueueContinuation(continuation);

                public void UnsafeOnCompleted(Action continuation)
                    => QueueContinuation(continuation);

                private void QueueContinuation(Action continuation)
                {
                    if (continuation == null)
                        throw new ArgumentNullException(nameof(continuation));

                    _dispatcher.EnqueueNextFrame(continuation, _priority, _name);
                }
            }
        }

        /// <summary>
        /// Clears rolling frame statistics after a scene or world boundary. Current-frame
        /// timing remains valid, while the next frame starts a fresh wall-time interval.
        /// </summary>
        public static void ResetFramePerformanceWindow(string reason)
        {
            _frameProfiler.ResetRollingWindow();
            Instance?._telemetryPublisher?.PublishEvent(
                "performance",
                $"Frame statistics reset: {reason}",
                TelemetrySeverity.Info);
        }

        private static bool ValidateSettings(MuOnlineSettings settings, ILogger logger)
        {
            // Reuse the validation logic from MuOnlineConsole's App.axaml.cs
            // (Ensure necessary using for TargetProtocolVersion is present)
            if (settings == null) { logger.LogError("❌ Failed to load config from 'MuOnlineSettings'."); return false; }
            bool isValid = true;
            if (string.IsNullOrWhiteSpace(settings.ConnectServerHost) || settings.ConnectServerPort == 0) { logger.LogError("❌ Connect Server host/port invalid."); isValid = false; }
            if (string.IsNullOrWhiteSpace(settings.ProtocolVersion) || !Enum.TryParse<TargetProtocolVersion>(settings.ProtocolVersion, true, out _)) // Case-insensitive parse
            { logger.LogError("❌ ProtocolVersion '{V}' invalid. Valid: {Vs}", settings.ProtocolVersion, string.Join(", ", Enum.GetNames<TargetProtocolVersion>())); isValid = false; }
            if (string.IsNullOrWhiteSpace(settings.ClientVersion)) { logger.LogWarning("⚠️ ClientVersion not set."); }
            if (string.IsNullOrWhiteSpace(settings.ClientSerial)) { logger.LogWarning("⚠️ ClientSerial not set."); }
            if (settings.Graphics == null)
            {
                logger.LogError("❌ Graphics settings missing from configuration.");
                isValid = false;
            }
            else
            {
                if (settings.Graphics.Width <= 0 || settings.Graphics.Height <= 0)
                {
                    logger.LogError("❌ Graphics resolution {W}x{H} invalid.", settings.Graphics.Width, settings.Graphics.Height);
                    isValid = false;
                }

                if (settings.Graphics.UiVirtualWidth <= 0 || settings.Graphics.UiVirtualHeight <= 0)
                {
                    logger.LogError("❌ UI virtual resolution {W}x{H} invalid.", settings.Graphics.UiVirtualWidth, settings.Graphics.UiVirtualHeight);
                    isValid = false;
                }

                settings.Graphics.DynamicLightUpdateFps = Constants.ClampPerformanceFps(settings.Graphics.DynamicLightUpdateFps);
                settings.Graphics.AnimationUpdateFps = Constants.ClampPerformanceFps(settings.Graphics.AnimationUpdateFps);
            }
            return isValid;
        }

        private static void ApplyPerformanceCapsFromSettings(GraphicsSettings graphics)
        {
            if (graphics == null)
                return;

            int dynamicLightUpdateFps = Constants.ClampPerformanceFps(graphics.DynamicLightUpdateFps);
            int animationUpdateFps = Constants.ClampPerformanceFps(graphics.AnimationUpdateFps);

            graphics.DynamicLightUpdateFps = dynamicLightUpdateFps;
            graphics.AnimationUpdateFps = animationUpdateFps;

            Constants.DYNAMIC_LIGHT_UPDATE_FPS = dynamicLightUpdateFps;
            Constants.ANIMATION_UPDATE_FPS = animationUpdateFps;
            Constants.ENABLE_CROWD_SPATIAL_CULLING = graphics.EnableCrowdSpatialCulling;
            Constants.REMASTERED_TEXTURES = graphics.RemasteredTextures;
            bool isMobileGles = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
            Constants.ENABLE_WALKER_CROWD_INSTANCING = !isMobileGles && graphics.EnableWalkerCrowdInstancing;
            Constants.ENABLE_WALKER_CROWD_INSTANCING_WITH_CHILDREN = !isMobileGles && graphics.EnableWalkerCrowdInstancingWithChildren;
            if (isMobileGles)
            {
                Constants.ENABLE_GPU_SKINNING = false;
                Constants.ENABLE_ANIMATED_MAP_CROWD_INSTANCING = false;
                Constants.OPTIMIZE_FOR_INTEGRATED_GPU = true;
                Constants.DYNAMIC_LIGHT_UPDATE_FPS = Math.Min(Constants.DYNAMIC_LIGHT_UPDATE_FPS, 18);
                Constants.ANIMATION_UPDATE_FPS = Math.Min(Constants.ANIMATION_UPDATE_FPS, 20);
                // Halve full-screen alpha-blended leaf/snow particles on mobile to cut fill-rate load
                // while preserving the exact same atmospheric look.
                if (AppSettings?.Environment?.LorenciaLeaf != null)
                    AppSettings.Environment.LorenciaLeaf.MaxParticles = Math.Min(AppSettings.Environment.LorenciaLeaf.MaxParticles, 60);
                if (AppSettings?.Environment?.NoriaLeaf != null)
                    AppSettings.Environment.NoriaLeaf.MaxParticles = Math.Min(AppSettings.Environment.NoriaLeaf.MaxParticles, 45);
                if (AppSettings?.Environment?.DeviasSnow != null)
                    AppSettings.Environment.DeviasSnow.MaxParticles = Math.Min(AppSettings.Environment.DeviasSnow.MaxParticles, 100);
            }
            Constants.ENABLE_ANIMATION_THROTTLING = graphics.EnableAnimationThrottling;
            Constants.ENABLE_SHARED_ANIMATION_PALETTES = graphics.EnableSharedAnimationPalettes;
            Constants.ENABLE_BMD_MESH_BATCHING = graphics.EnableBmdMeshBatching;
            Constants.ENABLE_EFFECT_POOLING = graphics.EnableEffectPooling;
            Constants.RENDER_METRICS_LEVEL = Math.Clamp(graphics.RenderMetricsLevel, 0, 2);
        }

        public static void DisposeInstance()
        {
            if (Instance != null)
            {
                Instance.Dispose();
                Instance = null;
            }
        }

        // Public Instance Methods
        public void ChangeScene<T>() where T : BaseScene, new()
        {
            if (typeof(T) == typeof(GameScene))
            {
                // This code should never be called for GameScene anymore
                // You can throw an exception or log a warning
                throw new InvalidOperationException("GameScene requires parameters. Use ChangeScene(BaseScene newScene) instead.");
            }
            _logger.LogInformation(">>> ChangeScene<{SceneType}>() called (generic)", typeof(T).Name);
            BaseScene newScene = new T(); // Creating an instance using the parameterless constructor
            _ = ObserveSceneChangeAsync(ChangeSceneInternalAsync(newScene));
        }

        // NEW method accepting a scene instance
        public void ChangeScene(BaseScene newScene)
        {
            if (newScene == null)
            {
                _logger.LogError("Attempted to change scene to a null instance.");
                throw new ArgumentNullException(nameof(newScene));
            }
            _logger.LogInformation(">>> ChangeScene(BaseScene newScene) called with scene type: {SceneType}", newScene.GetType().Name);
            _ = ObserveSceneChangeAsync(ChangeSceneInternalAsync(newScene));
        }

        // Protected Instance Methods
        /// <summary>
        /// Gets the actual screen size using GraphicsAdapter for mobile platforms.
        /// </summary>
        private Point GetActualScreenSize()
        {
            if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS())
            {
                // On MonoGame Android, CurrentDisplayMode reports the live SurfaceView pixel size
                // (GameView.Width x GameView.Height). Prefer it over PresentationParameters so we
                // never lock onto MonoGame's initial 16:9 letterboxed backbuffer from constructor.
                var adapter = base.GraphicsDevice?.Adapter ?? GraphicsAdapter.DefaultAdapter;
                if (adapter != null)
                {
                    var displayMode = adapter.CurrentDisplayMode;
                    if (displayMode.Width > 0 && displayMode.Height > 0)
                    {
                        return new Point(displayMode.Width, displayMode.Height);
                    }
                }

                if (_mobileViewWidth > 0 && _mobileViewHeight > 0)
                {
                    return new Point(_mobileViewWidth, _mobileViewHeight);
                }

                var pp = base.GraphicsDevice?.PresentationParameters;
                if (pp != null && pp.BackBufferWidth > 0 && pp.BackBufferHeight > 0)
                {
                    return new Point(pp.BackBufferWidth, pp.BackBufferHeight);
                }

                return new Point(_graphics.PreferredBackBufferWidth, _graphics.PreferredBackBufferHeight);
            }
            else
            {
                return new Point(_graphics.PreferredBackBufferWidth, _graphics.PreferredBackBufferHeight);
            }
        }

        private static (string Directory, string FileName) ResolveSettingsFileLocation()
        {
            string configuredPath = string.IsNullOrWhiteSpace(Constants.SETTINGS_PATH)
                ? "appsettings.json"
                : Constants.SETTINGS_PATH;

            if (Path.IsPathRooted(configuredPath))
            {
                string fullPath = Path.GetFullPath(configuredPath);
                return (Path.GetDirectoryName(fullPath) ?? AppContext.BaseDirectory, Path.GetFileName(fullPath));
            }

            // Prefer output folder so "dotnet run --project ..." works from any cwd.
            string outputCandidate = Path.Combine(AppContext.BaseDirectory, configuredPath);
            if (File.Exists(outputCandidate))
            {
                return (Path.GetDirectoryName(outputCandidate) ?? AppContext.BaseDirectory, Path.GetFileName(outputCandidate));
            }

            string currentDirectoryCandidate = Path.GetFullPath(configuredPath);
            return (Path.GetDirectoryName(currentDirectoryCandidate) ?? AppContext.BaseDirectory, Path.GetFileName(currentDirectoryCandidate));
        }

        protected override void Initialize()
        {
            (string configDirectory, string configFileName) = ResolveSettingsFileLocation();
            ConfigDirectory = configDirectory;
            var configurationBuilder = new ConfigurationBuilder()
                .SetBasePath(ConfigDirectory)
#if PERFORMANCE_RELEASE
                .AddJsonFile(configFileName, optional: false, reloadOnChange: false)
                .AddJsonFile(LocalSettingsFileName, optional: true, reloadOnChange: false)
                .AddJsonFile("appsettings.performance.json", optional: true, reloadOnChange: false);
#else
                .AddJsonFile(configFileName, optional: false, reloadOnChange: true)
                .AddJsonFile(LocalSettingsFileName, optional: true, reloadOnChange: true);
#endif
            AppConfiguration = configurationBuilder.Build();

            // --- Logging Setup ---
#if PERFORMANCE_RELEASE
            // Keep platform warnings/errors + in-memory diagnostic ring buffer available in shipping builds.
            AppLoggerFactory = LoggerFactory.Create(builder =>
            {
                builder.SetMinimumLevel(LogLevel.Warning);
                if (PlatformLoggerProvider != null)
                    builder.AddProvider(PlatformLoggerProvider);
                builder.AddProvider(ClientLogUploader.LoggerProvider);
            });
#else
            AppLoggerFactory = LoggerFactory.Create(builder =>
            {
                builder.ClearProviders();
                builder.AddConfiguration(AppConfiguration.GetSection("Logging"));
                builder.AddProvider(ClientLogUploader.LoggerProvider);
                builder.AddFilter("Client.Main.MuGame", LogLevel.Information);
                builder.AddFilter("Client.Main.Scenes", LogLevel.Information);
                if (PlatformLoggerProvider != null)
                {
                    builder.AddProvider(PlatformLoggerProvider);
                    if (PlatformLoggerProvider is Core.Logging.FileLoggerProvider)
                    {
                        builder.AddFilter<Core.Logging.FileLoggerProvider>("Client.Main.MuGame", LogLevel.Information);
                        builder.AddFilter<Core.Logging.FileLoggerProvider>("Client.Main.Scenes", LogLevel.Information);
                        builder.AddFilter<Core.Logging.FileLoggerProvider>("Client.Main.Controls.WorldControl", LogLevel.Information);
                        builder.AddFilter<Core.Logging.FileLoggerProvider>("Client.Main.Controls.UI.Game.MoveCommandWindow", LogLevel.Information);
                        builder.AddFilter<Core.Logging.FileLoggerProvider>("Client.Main.Networking", LogLevel.Information);
                    }
                }

                bool enableSimpleConsole = AppConfiguration.GetValue("Logging:SimpleConsole:Enabled", false);
                if (enableSimpleConsole)
                {
                    builder.AddSimpleConsole(options =>
                    {
                        AppConfiguration.GetSection("Logging:SimpleConsole").Bind(options);
                    });
                }
            });
#endif

            _logger = AppLoggerFactory.CreateLogger<MuGame>();
            _mainThreadDispatcher.SetLogger(_logger);
            var bootLogger = AppLoggerFactory.CreateLogger("MuGame.Boot"); // Logger for startup

            // --- Load Settings ---
            AppSettings = AppConfiguration.GetSection("MuOnlineSettings").Get<MuOnlineSettings>();
            if (AppSettings != null)
            {
                // Trim/AOT-safe explicit parse for Dictionary<byte, byte> DirectionMap
                // (TypeDescriptor ByteConverter is trimmed on Android Release AOT builds).
                AppSettings.DirectionMap ??= new Dictionary<byte, byte>();
                foreach (var child in AppConfiguration.GetSection("MuOnlineSettings:DirectionMap").GetChildren())
                {
                    if (byte.TryParse(child.Key, out byte clientDir) &&
                        byte.TryParse(child.Value, out byte serverDir))
                    {
                        AppSettings.DirectionMap[clientDir] = serverDir;
                    }
                }
            }
            if (AppSettings == null || !ValidateSettings(AppSettings, bootLogger)) // Add validation
            {
                bootLogger.LogCritical("❌ Invalid application settings found in appsettings.json. Shutting down.");
#if !IOS
                Exit(); // Stop the game if settings are invalid
#endif
                return;
            }
            bootLogger.LogInformation("✅ Configuration loaded.");

            AppSettings.Ui ??= new UiSettings();
            UiThemeManager.ConfigurePersistence(PersistUiTheme);
            // Plan B on mobile: keep Modern dark-fantasy HP/MP orb bottom bar and overlay
            // virtual joystick + attack/skill/pickup touch controls on top.
            string initialTheme = (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS())
                ? nameof(UiThemeId.Modern)
                : AppSettings.Ui.Theme;
            UiThemeManager.Initialize(initialTheme, bootLogger);
            AppSettings.Ui.Theme = UiThemeManager.CurrentId.ToString();

            if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS())
            {
                bool isLegacyLocalHost =
                    string.IsNullOrWhiteSpace(AppSettings.ConnectServerHost) ||
                    AppSettings.ConnectServerHost == "127.0.0.1" ||
                    AppSettings.ConnectServerHost == "192.168.50.116";

                if (isLegacyLocalHost)
                {
                    AppSettings.ConnectServerHost = "47.107.70.67";
                    AppSettings.ConnectServerPort = 44415;
                    AppSettings.MobilePublicReleaseMode = true;
                }
                else if (AppSettings.ConnectServerPort <= 0)
                {
                    AppSettings.ConnectServerPort = 44415;
                }

                if (string.IsNullOrWhiteSpace(AppSettings.MobileDataZipUrl))
                {
                    AppSettings.MobileDataZipUrl = "https://luopeng.oss-cn-beijing.aliyuncs.com/mobile/Data.zip";
                }

                if (string.IsNullOrWhiteSpace(AppSettings.MobileUpdateManifestUrl))
                {
                    AppSettings.MobileUpdateManifestUrl = "https://luopeng.oss-cn-beijing.aliyuncs.com/mobile/version.json";
                }

                if (string.IsNullOrWhiteSpace(AppSettings.MobilePatchManifestUrl))
                {
                    AppSettings.MobilePatchManifestUrl = "https://luopeng.oss-cn-beijing.aliyuncs.com/mobile/patches.json";
                }

                if (string.IsNullOrWhiteSpace(AppSettings.ClientLogUploadUrl))
                {
                    AppSettings.ClientLogUploadUrl = ClientLogUploader.DefaultUploadUrl;
                }

                AppSettings.QuickLogin ??= new QuickLoginSettings();
                if (AppSettings.MobilePublicReleaseMode)
                {
                    // Public release mode: never hardcode dev account "test0"/"test1".
                    // First launch prompts player to enter their own credentials; subsequent launches
                    // automatically remember and log in with their saved account.
                    if (string.Equals(AppSettings.QuickLogin.Username, "test0", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(AppSettings.QuickLogin.Username, "test1", StringComparison.OrdinalIgnoreCase))
                    {
                        AppSettings.QuickLogin.Enabled = false;
                        AppSettings.QuickLogin.Username = string.Empty;
                        AppSettings.QuickLogin.Password = string.Empty;
                    }
                    else if (!string.IsNullOrWhiteSpace(AppSettings.QuickLogin.Username))
                    {
                        AppSettings.QuickLogin.Enabled = true;
                        AppSettings.QuickLogin.AutoSelectServer = true;
                        AppSettings.QuickLogin.AutoSubmit = true;
                    }
                }
                else
                {
                    AppSettings.QuickLogin.Enabled = true;
                    AppSettings.QuickLogin.AutoSelectServer = true;
                    AppSettings.QuickLogin.AutoSubmit = true;
                    if (string.IsNullOrWhiteSpace(AppSettings.QuickLogin.Username) ||
                        string.Equals(AppSettings.QuickLogin.Username, "test0", StringComparison.OrdinalIgnoreCase))
                    {
                        AppSettings.QuickLogin.Username = "test1";
                        AppSettings.QuickLogin.Password = "test1";
                        AppSettings.QuickLogin.ServerIndex = 0;
                    }
                }

                InitializeSavedAccounts(bootLogger);
            }

            // --- Initialize Network Manager ---
            // Needs CharacterState and ScopeManager - create basic instances for now
            // You'll likely manage these more centrally later
            _characterState = new CharacterState(AppLoggerFactory);
            _scopeManager = new ScopeManager(AppLoggerFactory, _characterState);
            Network = new NetworkManager(AppLoggerFactory, AppSettings, _characterState, _scopeManager);
            bootLogger.LogInformation("✅ Network Manager initialized.");

            // Initialize TaskScheduler
            _taskScheduler = new Controllers.TaskScheduler(AppLoggerFactory, _mainThreadDispatcher);
            bootLogger.LogInformation("✅ TaskScheduler initialized.");

#if PERFORMANCE_RELEASE
            _telemetryPublisher = null;
#else
            var diagnosticsOptions = AppConfiguration.GetSection("Diagnostics").Get<TelemetryPublisherOptions>()
                ?? new TelemetryPublisherOptions();
            if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS())
                diagnosticsOptions.Enabled = false;

            if (diagnosticsOptions.Enabled)
            {
                _telemetryPublisher = new TelemetryPublisher(
                    diagnosticsOptions,
                    AppLoggerFactory.CreateLogger<TelemetryPublisher>());
                _telemetryPublisher.Start();
                bootLogger.LogInformation("✅ Diagnostics telemetry enabled. Pipe={PipeName}", diagnosticsOptions.PipeName);
            }
            else
            {
                _telemetryPublisher = null;
                bootLogger.LogInformation("Diagnostics telemetry is disabled.");
            }
#endif

            IsMouseVisible = false; // Keep this if you want a custom cursor

            ApplyGraphicsConfiguration(AppSettings.Graphics);
            GraphicsQualityManager.ApplyFromSettings(AppSettings.Graphics, GraphicsDevice?.Adapter ?? GraphicsAdapter.DefaultAdapter, _logger);
            ApplyPerformanceCapsFromSettings(AppSettings.Graphics);
            // Values chosen in the settings window (sound, frame rate, quality toggles, lighting...).
            if (!Client.Main.Diagnostics.StressHarness.Enabled || Environment.GetEnvironmentVariable("MU_STRESS_RESTORE") == "1")
                Client.Main.Controls.UI.Game.PauseMenu.Settings.SettingsPersistence.Restore();
            ApplyGraphicsOptions();

            // Configure screen size for mobile platforms AFTER graphics device is ready
            if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS())
            {
                var screenSize = GetActualScreenSize();
                ApplyMobileDisplaySize(screenSize.X, screenSize.Y);

                bootLogger.LogInformation("✅ Mobile UiScaler configured: Screen={Width}x{Height}, Virtual={VWidth}x{VHeight}, ScaleX={ScaleX:F4}, ScaleY={ScaleY:F4}",
                    screenSize.X, screenSize.Y,
                    UiScaler.VirtualSize.X, UiScaler.VirtualSize.Y,
                    UiScaler.ScaleX, UiScaler.ScaleY);
            }
            else
            {
                int actualW = GraphicsDevice?.PresentationParameters.BackBufferWidth ?? _graphics.PreferredBackBufferWidth;
                int actualH = GraphicsDevice?.PresentationParameters.BackBufferHeight ?? _graphics.PreferredBackBufferHeight;
                UiScaler.ConfigureAdaptive(actualW, actualH);
                Camera.Instance.AspectRatio = (float)actualW / Math.Max(1, actualH);
            }

            _logger?.LogDebug("UI scale factor set to {Scale:F3} (virtual {VirtualWidth}x{VirtualHeight} -> actual {ActualWidth}x{ActualHeight}).",
                UiScaler.Scale,
                UiScaler.VirtualSize.X,
                UiScaler.VirtualSize.Y,
                UiScaler.ActualSize.X,
                UiScaler.ActualSize.Y);

            // Silently upload any pending crash reports from previous runs in the background.
            ClientLogUploader.TriggerPendingCrashUploadInBackground();

            base.Initialize();
        }

        protected override void UnloadContent()
        {
            ClientLogUploader.MarkCleanExit();
            _interfaceTarget?.Dispose();
            BmdPreviewRenderer.ClearCache(releaseGpuResources: true);
            UiRenderTargetPool.Clear();
            base.UnloadContent();
            GraphicsManager.Instance.Dispose();
            DisposeNetworkSafely();   // ← only place called in UnloadContent
            DisposeTelemetrySafely();
            AppLoggerFactory?.Dispose(); // AppLoggerFactory can be null if Initialize failed early
        }

        protected override void Update(GameTime gameTime)
        {
#if PERFORMANCE_RELEASE
            _detailedPassProfilingThisFrame = false;
#else
            _frameProfiler.BeginUpdate(FrameIndex + 1L);
            _detailedPassProfilingThisFrame = ShouldCollectDetailedPassTimings();
#endif
            UpdatePassProfiler.BeginFrame(_detailedPassProfilingThisFrame);

            long dispatcherStarted = UpdatePassProfiler.Start();
            UPSCounter.Instance.CalcUPS(gameTime);

            var simStep = _simulationClock.Advance(gameTime.ElapsedGameTime);
            LastSimulationStepCount = simStep.StepCount;
            LastSimulationAcceptedElapsedMs = simStep.AcceptedElapsed.TotalMilliseconds;
            LastSimulationAccumulationAlpha = simStep.InterpolationAlpha;

            // Keep background/main-thread work on a fixed budget. Scaling it after a slow
            // frame creates a feedback loop that makes the next frame even slower.
            ProcessMainThreadActions();
            UpdatePassProfiler.AddDispatcher(dispatcherStarted);

            try // outer try
            {
                long globalStarted = UpdatePassProfiler.Start();
                GameTime = gameTime;
                FrameIndex++;
                UpdateInputInfo(gameTime);
                UpdateAfkPowerSaveState();
                CheckShaderToggles();
                SunCycleManager.Update();
                Camera.Instance.UpdateShake((float)gameTime.ElapsedGameTime.TotalSeconds);
                SoundController.Instance.Update();
                UpdatePassProfiler.AddGlobal(globalStarted);

                long sceneStarted = UpdatePassProfiler.Start();
                try // inner try for ActiveScene.Update
                {
                    ActiveScene?.Update(gameTime);
                }
                catch (Exception sceneEx)
                {
                    long exceptionStarted = UpdatePassProfiler.Start();
                    UpdatePassProfiler.RecordSceneException(sceneEx, FrameIndex);
                    _logger?.LogCritical(sceneEx, "Unhandled exception in ActiveScene.Update ({SceneType})!", ActiveScene?.GetType().Name ?? "null");
                    UpdatePassProfiler.AddSceneException(exceptionStarted);
                    // Keep the client alive, but retain the exception in telemetry so a slow
                    // frame caused by synchronous logging is not reported as unexplained.
                }
                finally
                {
                    UpdatePassProfiler.AddScene(sceneStarted);
                }

                try // inner try for base.Update
                {
                    long frameworkStarted = UpdatePassProfiler.Start();
                    base.Update(gameTime);
                    UpdatePassProfiler.AddFramework(frameworkStarted);
                }
                catch (Exception baseEx)
                {
                    _logger?.LogCritical(baseEx, "Unhandled exception in base.Update!");
                    // Consider stopping the game
                    // Exit();
                }
            }
            catch (Exception e) // Catch other unexpected errors in Update
            {
                _logger?.LogCritical(e, "Unhandled exception in MuGame.Update loop (outside scene/base update)!");
                // Exit();
            }
            finally
            {
#if PERFORMANCE_RELEASE
                UpdatePassProfiler.EndFrame(0d);
#else
                _frameProfiler.EndUpdate();
                UpdatePassProfiler.EndFrame(_frameProfiler.Current.UpdateMs);
#endif
            }
        }


        private bool ShouldCollectDetailedPassTimings()
        {
#if PERFORMANCE_RELEASE
            return false;
#else
            if (ActiveScene?.DebugPanel?.Visible == true || Client.Main.Diagnostics.StressHarness.Enabled)
                return true;

            if (_telemetryPublisher is { Enabled: true, IsConnected: true })
                return true;

            if (_frameProfiler.Current.CpuFrameMs >= DetailedProfileContinuationThresholdMs)
                return true;

            return FrameIndex % PassiveDetailedProfileIntervalFrames == 0;
#endif
        }

        private void ProcessMainThreadActions()
        {
            _taskScheduler?.BeginFrame();
            if (IsFastLoadingActive)
                _mainThreadDispatcher.ProcessPending(FastLoadingMaxMainThreadActionsPerFrame, FastLoadingMaxMainThreadActionTimePerFrame);
            else
            {
                // The original client handles every received packet in the frame it arrives. A fixed
                // 2 ms budget let walk/hit packets pile up whenever many monsters were around, so the
                // world drifted further and further behind the server (monsters shown far away or
                // standing still while their hits already landed). Drain harder when a backlog forms.
                int pending = _mainThreadDispatcher.PendingCount;
                double oldestAgeMs = pending > 0 ? _mainThreadDispatcher.OldestPendingAgeMs : 0d;
                if (oldestAgeMs > 400d || pending > 300)
                    _mainThreadDispatcher.ProcessPending(4096, TimeSpan.FromMilliseconds(24));
                else if (oldestAgeMs > 80d || pending > 48)
                    _mainThreadDispatcher.ProcessPending(1024, TimeSpan.FromMilliseconds(10));
                else
                    _mainThreadDispatcher.ProcessPending();
            }
            _taskScheduler?.EndFrame(_mainThreadDispatcher.LastProcessDurationMs);
        }

        protected override void LoadContent()
        {
            GraphicsManager.Instance.Init(GraphicsDevice, Content);

            // Warm up the item database before inventory/NPC shop packets arrive. Public
            // lookups remain synchronous for compatibility, but normally complete from memory.
            _ = ItemDatabase.PreloadAsync().ContinueWith(t =>
            {
                if (t.Exception != null)
                    _logger?.LogWarning(t.Exception, "Failed to preload item database");
            }, System.Threading.Tasks.TaskScheduler.Default);

            // --- LOAD PLAYER IDLE POSE DATA ---
            // Load bone transformations from Player.bmd for inventory item rendering
            // Equipment items (armor, boots, etc.) use LinkParentAnimation and need player bone poses
            _ = PlayerIdlePoseProvider.EnsureLoadedAsync().ContinueWith(t =>
            {
                if (t.Exception != null)
                    _logger?.LogWarning(t.Exception, "Failed to load player idle pose data for inventory rendering");
                else
                    _logger?.LogDebug("Player idle pose data loaded successfully for inventory");
            });
            // --- END PLAYER IDLE POSE DATA ---

            // --- DIAGNOSTIC AUTO LOGIN (MU_AUTOLOGIN_USER) ---
            Client.Main.Diagnostics.AutoLogin.Attach(this);
            Client.Main.Networking.QuickLoginHelper.Attach(this);

            // --- OFFLINE CROWD STRESS SCENES (MU_STRESS=1) ---
            if (Client.Main.Diagnostics.StressHarness.Enabled && Network != null)
            {
                Client.Main.Diagnostics.StressHarness.Start(this);
                return;
            }

            // --- START NETWORK CONNECTION ---
            // Start connecting to the Connect Server when the game loads
            // We do this *after* GraphicsManager is init because some UI might depend on it
            if (Network != null) // Ensure network was initialized
            {
                // Start connection without blocking LoadContent
                _ = Network.ConnectToConnectServerAsync();
            }
            else
            {
                _logger?.LogCritical("Network Manager is null during LoadContent. Cannot connect.");
                // Potentially exit or handle error
            }
            // --- END NETWORK CONNECTION ---

            // Load the initial scene (e.g., LoginScene) AFTER network connection starts.
            _ = ObserveSceneChangeAsync(ChangeSceneAsync(Constants.ENTRY_SCENE));
        }

        protected override void Draw(GameTime gameTime)
        {
#if !PERFORMANCE_RELEASE
            bool publishTelemetry = _telemetryPublisher?.TryBeginSnapshot() == true;
            _frameProfiler.BeginDraw();
#endif

            // Section profilers are sampled during normal gameplay and become continuous
            // whenever diagnostics are visible/connected or the previous frame was slow.
            // The overall FrameProfiler remains active every frame.
            RenderPassProfiler.BeginFrame(_detailedPassProfilingThisFrame);
            RenderDrawCounter.BeginFrame();
            _currentDrawPhase = "Frame.Begin";
            try
            {
                _currentDrawPhase = "Frame.Metrics";
                DynamicBufferPool.BeginFrame(FrameIndex);
                BMDLoader.Instance.BeginFrame();
                ModelObject.BeginFrameGpuSkinningMetrics();
                // Textures requested by merged player meshes are copied into their atlas before the scene
                // render target is bound.
                Client.Main.Graphics.PlayerPartAtlas.ProcessPending(GraphicsDevice);
                // Bone palettes of the visible skinned objects go up in one texture upload.
                ModelObject.PrepareGpuSkinPalettes(GraphicsDevice, ActiveScene?.World?.VisibleObjects);

                FPSCounter.Instance.CalcFPS(gameTime);
                bool recoveredFrame = false;
                if (ShouldUseIntermediateRenderTarget())
                {
                    _currentDrawPhase = "RenderTargets.Ensure";
                    bool alphaRgbEnabled = GraphicsManager.Instance.IsAlphaRGBEnabled && GraphicsManager.Instance.AlphaRGBEffect != null;
                    bool fxaaEnabled = GraphicsManager.Instance.IsFXAAEnabled && GraphicsManager.Instance.FXAAEffect != null;
                    int postProcessPasses = (alphaRgbEnabled ? 1 : 0) + (fxaaEnabled ? 1 : 0);
                    bool gameSceneRecovery = ActiveScene is GameScene;
                    GraphicsManager.Instance.EnsureRenderTargets(
                        requireTempTarget1: postProcessPasses >= 1,
                        requireTempTarget2: postProcessPasses >= 2,
                        requireRecoveryTarget: gameSceneRecovery,
                        worldGlowHandlesMsaa: ActiveScene?.World?.WorldGlowEnabled == true);
                    RenderTarget2D interfaceTarget = null;
                    if (!CanDrawInterfaceToBackBuffer())
                    {
                        EnsureInterfaceTarget();
                        interfaceTarget = _interfaceTarget;
                    }

                    // The interface is held back and drawn after post-processing at the window's resolution.
                    Client.Main.Scenes.BaseScene.DeferInterface = true;
                    bool containedRenderFailure;
                    try
                    {
                        containedRenderFailure = DrawSceneToMainRenderTarget(gameTime);
                    }
                    finally
                    {
                        Client.Main.Scenes.BaseScene.DeferInterface = false;
                    }
                    LogBlackFrameDiagnostics(containedRenderFailure);
                    if (gameSceneRecovery &&
                        containedRenderFailure &&
                        GraphicsManager.Instance.HasRecoveryFrame)
                    {
                        // WorldControl contains individual model/batch failures so one bad newly
                        // loaded object does not terminate the client. Do not treat that partial
                        // render as a complete frame or replace the last known-good scene with it.
                        _currentDrawPhase = "Frame.RecoverContainedRenderFailure";
                        DrawEmergencyFallbackFrame(interfaceTarget);
                        recoveredFrame = true;
                    }
                    else
                    {
                        _currentDrawPhase = "PostProcess";
                        var postProcessStarted = RenderPassProfiler.Start();
                        ApplyPostProcessingEffects(interfaceTarget);
                        RenderPassProfiler.AddPostProcess(postProcessStarted);
                    }

                    long interfaceStarted = RenderPassProfiler.StartCpuSection();
                    DrawDeferredInterface(gameTime, interfaceTarget);
                    RenderPassProfiler.AddInterface(interfaceStarted);
                    if (interfaceTarget != null)
                        DrawFinalImageToScreen(interfaceTarget);
                }
                else
                {
                    DrawSceneDirectToBackBuffer(gameTime);
                }

                _currentDrawPhase = "FrameworkDraw";
                var frameworkDrawStarted = RenderPassProfiler.Start();
                base.Draw(gameTime);
                RenderPassProfiler.AddFrameworkDraw(frameworkDrawStarted);

                // Commit only a fully completed GameScene frame. The next frame renders into
                // the alternate target after a deterministic black clear, while the just-
                // completed image remains untouched for emergency recovery.
                if (ActiveScene is GameScene && !recoveredFrame)
                    GraphicsManager.Instance.CommitSceneFrame();

                _currentDrawPhase = "Frame.Complete";
            }
            catch (Exception exception)
            {
                RecordDrawException(exception, _currentDrawPhase);
                DrawEmergencyFallbackFrame();
            }
            finally
            {
                try
                {
                    GraphicsDevice.SetRenderTarget(null);
                }
                catch (Exception resetException)
                {
                    RecordDrawException(resetException, "Frame.Finally.ResetRenderTarget");
                }

                _currentDrawPhase = "Idle";
#if !PERFORMANCE_RELEASE
                _frameProfiler.EndDraw();
                PublishSlowCpuFrameEvent();
                PublishHighAllocationFrameEvent();
                if (publishTelemetry)
                    _telemetryPublisher?.PublishSnapshot(this);
#endif
                if (Client.Main.Diagnostics.StressHarness.Enabled && !Client.Main.Diagnostics.StressHarness.CaptureSuitePresentation)
                    Client.Main.Diagnostics.StressHarness.OnFrame(this, _frameProfiler.Current);
                if (Client.Main.Diagnostics.AutoLogin.Enabled)
                    Client.Main.Diagnostics.AutoLogin.OnFrame(this);
                else if (Client.Main.Networking.QuickLoginHelper.IsEnabled)
                    Client.Main.Networking.QuickLoginHelper.OnFrame(this);
            }
        }

        protected override void EndDraw()
        {
            if (!Client.Main.Diagnostics.StressHarness.CaptureSuitePresentation)
            {
                base.EndDraw();
                PaceMobileFrame();
                return;
            }

            var deviceMetrics = Client.Main.Diagnostics.StressHarness.CaptureSuiteDeviceMetrics
                ? GraphicsDevice.Metrics : default;
            long started = Stopwatch.GetTimestamp();
            base.EndDraw();
            Client.Main.Diagnostics.StressHarness.OnFrame(this, _frameProfiler.Current, deviceMetrics,
                Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            PaceMobileFrame();
        }

        private void UpdateAfkPowerSaveState()
        {
            if (!Constants.MOBILE_AFK_POWER_SAVE ||
                IsFastLoadingActive ||
                ActiveScene is not GameScene gameScene ||
                gameScene.MuHelper?.IsRunning != true)
            {
                Constants.IsAfkPowerSaveActive = false;
                return;
            }

            double idleSec = Stopwatch.GetElapsedTime(_lastUserInteractionTicks).TotalSeconds;
            Constants.IsAfkPowerSaveActive = idleSec >= AfkPowerSaveIdleSeconds;
        }

        private void PaceMobileFrame()
        {
            if (IsFastLoadingActive)
            {
                _lastPacedFrameTicks = Stopwatch.GetTimestamp();
                return;
            }

            int targetFps = Constants.IsAfkPowerSaveActive
                ? AfkPowerSaveFps
                : ((OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()) ? Constants.MOBILE_TARGET_FPS : 0);

            if (targetFps <= 0)
            {
                _lastPacedFrameTicks = Stopwatch.GetTimestamp();
                return;
            }

            double targetMs = 1000.0 / targetFps;
            double elapsedMs = Stopwatch.GetElapsedTime(_lastPacedFrameTicks).TotalMilliseconds;
            double remainingMs = targetMs - elapsedMs;
            if (remainingMs > 2.0)
            {
                int sleepMs = (int)Math.Min(remainingMs - 1.5, 80.0);
                if (sleepMs > 0)
                    Thread.Sleep(sleepMs);
            }
            _lastPacedFrameTicks = Stopwatch.GetTimestamp();
        }

        /// <summary>
        /// Lightweight black-frame diagnostics. All probes are throttled and
        /// allocate nothing unless they fire: a frame that would present black
        /// leaves one of these lines in the log with the exact cause.
        /// </summary>
        private void LogBlackFrameDiagnostics(bool containedRenderFailure)
        {
            // Probe 1: a contained render failure presents the recovery frame
            // (visible freeze, not black) — but a black MainRenderTarget would
            // poison the next recovery via CommitSceneFrame.
            if (containedRenderFailure &&
                ActiveScene is GameScene &&
                FrameIndex - _lastRecoveryFallbackLog >= 600)
            {
                _lastRecoveryFallbackLog = FrameIndex;
                _logger?.LogWarning(
                    "Black-frame probe: presenting recovery frame after contained render failure on frame {FrameIndex}.",
                    FrameIndex);
            }

            // Probe 2: world Ready and culling had candidates, but produced zero
            // visible objects. The hero is force-visible, so an empty list means
            // this frame presents (almost) black. HUD is unaffected (same target,
            // drawn later). Requiring candidates > 0 excludes the legitimate
            // loading window where the world is simply still empty.
            var world = ActiveScene?.World;
            if (world != null &&
                world.Status == Models.GameControlStatus.Ready &&
                world.FrameMetrics.CullCandidates > 0 &&
                world.FrameMetrics.VisibleObjects == 0 &&
                FrameIndex - _lastEmptyWorldFrameLog >= 300)
            {
                _lastEmptyWorldFrameLog = FrameIndex;
                Vector3 cameraPos = Camera.Instance.Position;
                _logger?.LogWarning(
                    "Black-frame probe: zero visible objects with world Ready on frame {FrameIndex} (cull candidates {CullCandidates}, camera {CameraX:F0},{CameraY:F0},{CameraZ:F0}).",
                    FrameIndex,
                    world.FrameMetrics.CullCandidates,
                    cameraPos.X, cameraPos.Y, cameraPos.Z);
            }
        }

        private void RecordDrawException(Exception exception, string phase)
        {
            long sequence = Interlocked.Increment(ref _drawExceptionSequence);
            _latestDrawException = new DrawExceptionSnapshot(
                sequence,
                FrameIndex,
                Stopwatch.GetTimestamp(),
                phase ?? "Unknown",
                exception.GetType().FullName ?? exception.GetType().Name,
                exception.Message);

            _logger?.LogError(
                exception,
                "Unhandled draw exception in phase {DrawPhase} on frame {FrameIndex}. Emergency fallback frame will be presented.",
                phase,
                FrameIndex);

            _telemetryPublisher?.PublishEvent(
                "draw-exception",
                $"Unhandled draw exception in {phase}",
                TelemetrySeverity.Error,
                new Dictionary<string, string>
                {
                    ["phase"] = phase ?? "Unknown",
                    ["frameIndex"] = FrameIndex.ToString(CultureInfo.InvariantCulture),
                    ["exceptionType"] = exception.GetType().FullName ?? exception.GetType().Name,
                    ["message"] = exception.Message
                });
        }

        private void DrawEmergencyFallbackFrame(RenderTarget2D destination = null)
        {
            try
            {
                GraphicsDevice.SetRenderTarget(destination);
                Helpers.SpriteBatchScope.ForceReset();

                SpriteBatch sprite = GraphicsManager.Instance?.Sprite;
                var graphics = GraphicsManager.Instance;
                RenderTarget2D preservedScene = graphics?.RecoveryRenderTarget;
                if (ActiveScene is GameScene &&
                    graphics?.HasRecoveryFrame == true &&
                    sprite != null && preservedScene != null && !preservedScene.IsDisposed)
                {
                    // Present the preserved/partially recovered scene instead of replacing the
                    // whole frame with a dark clear. GameScene renders through a preserved
                    // intermediate target specifically so a contained loading/render fault
                    // cannot produce a one-frame black flash.
                    sprite.Begin(
                        SpriteSortMode.Deferred,
                        BlendState.Opaque,
                        GraphicsManager.GetQualityLinearSamplerState(),
                        DepthStencilState.None,
                        RasterizerState.CullNone,
                        null,
                        Matrix.Identity);
                    sprite.Draw(preservedScene, GraphicsDevice.Viewport.Bounds, Color.White);
                    sprite.End();
                    return;
                }

                // Probe 3: no recovery frame available — the fallback below presents
                // a pure black frame. Throttled: this is the smoking gun for a
                // one-frame black flash.
                if (FrameIndex - _lastBlackFallbackLog >= 300)
                {
                    _lastBlackFallbackLog = FrameIndex;
                    _logger?.LogWarning(
                        "Black-frame probe: presenting black fallback frame (no recovery available) on frame {FrameIndex}, phase {DrawPhase}.",
                        FrameIndex, _currentDrawPhase);
                }

                GraphicsDevice.Clear(FallbackClearColor);
                Texture2D pixel = GraphicsManager.Instance?.Pixel;
                if (pixel == null || sprite == null || pixel.IsDisposed)
                    return;

                sprite.Begin(
                    SpriteSortMode.Deferred,
                    BlendState.Opaque,
                    SamplerState.PointClamp,
                    DepthStencilState.None,
                    RasterizerState.CullNone,
                    null,
                    Matrix.Identity);
                sprite.Draw(pixel, GraphicsDevice.Viewport.Bounds, FallbackClearColor);
                sprite.End();
            }
            catch (Exception fallbackException)
            {
                _logger?.LogError(fallbackException, "Failed to draw emergency fallback frame.");
            }
        }

        private void PublishSlowCpuFrameEvent()
        {
            var frame = _frameProfiler.Current;
            if (frame.CpuFrameMs < SlowCpuFrameEventThresholdMs)
                return;

            var passes = RenderPassProfiler.Current;
            var updatePasses = UpdatePassProfiler.Current;
            var slowWorldMetrics = ActiveScene?.World?.FrameMetrics;
            long slowSequence = Interlocked.Increment(ref _slowFrameSequence);
            _latestSlowFrame = new SlowFrameSnapshot(
                slowSequence,
                FrameIndex,
                Stopwatch.GetTimestamp(),
                frame.CpuFrameMs,
                frame.UpdateMs,
                frame.DrawMs,
                frame.AllocatedKb,
                frame.UpdateAllocatedKb,
                frame.DrawAllocatedKb,
                frame.ProcessAllocatedKb,
                updatePasses,
                passes,
                slowWorldMetrics?.LongestObjectUpdateMs ?? 0d,
                slowWorldMetrics?.LongestObjectUpdateType,
                slowWorldMetrics?.LongestObjectUpdateName,
                slowWorldMetrics?.LongestObjectUpdateNetworkId ?? 0);

            // Avoid flooding the event stream during a sustained slow period. The latest full
            // record above is still retained and exported in every subsequent snapshot.
            if (FrameIndex - _lastSlowFrameEventFrame < 15 && frame.CpuFrameMs < 100d)
                return;

            _lastSlowFrameEventFrame = FrameIndex;
            var world = ActiveScene?.World;
            var worldMetrics = world?.FrameMetrics;
            var terrainMetrics = world?.Terrain?.FrameMetrics;
            int individuallyDrawnGpuSkinnedMeshes = Math.Max(
                0,
                ModelObject.LastFrameGpuSkinnedMeshesDrawn
                - ModelObject.LastFrameGpuSkinnedBatchedMeshes
                - ModelObject.LastFrameStaticMapInstancedMeshInstances
                - ModelObject.LastFrameWalkerCrowdMultiPoseMeshInstances);
            int estimatedDrawCalls = (terrainMetrics?.DrawCalls ?? 0)
                + individuallyDrawnGpuSkinnedMeshes
                + ModelObject.LastFrameGpuSkinnedBatchDrawCalls
                + ModelObject.LastFrameStaticMapInstancedDrawCalls
                + ModelObject.LastFrameWalkerCrowdMultiPoseDrawCalls
                + ModelObject.LastFrameModelFallbackDrawCalls;
            string Number(double value) => value.ToString("F3", CultureInfo.InvariantCulture);

            var properties = new Dictionary<string, string>(20)
            {
                ["frameIndex"] = FrameIndex.ToString(CultureInfo.InvariantCulture),
                ["scene"] = ActiveScene?.GetType().Name ?? "None",
                ["worldIndex"] = world?.WorldIndex.ToString(CultureInfo.InvariantCulture) ?? "",
                ["cpuFrameMs"] = Number(frame.CpuFrameMs),
                ["updateMs"] = Number(frame.UpdateMs),
                ["drawMs"] = Number(frame.DrawMs),
                ["sceneDrawMs"] = Number(passes.SceneDrawMs),
                ["worldObjectsMs"] = Number(passes.WorldObjectsMs),
                ["terrainOpaqueMs"] = Number(passes.TerrainOpaqueMs),
                ["frameworkDrawMs"] = Number(passes.FrameworkDrawMs),
                ["allocatedKb"] = Number(frame.AllocatedKb),
                ["updateAllocatedKb"] = Number(_frameProfiler.LastUpdateAllocatedKb),
                ["drawAllocatedKb"] = Number(_frameProfiler.LastDrawAllocatedKb),
                ["visibleObjects"] = (worldMetrics?.VisibleObjects ?? 0).ToString(CultureInfo.InvariantCulture),
                ["estimatedDrawCalls"] = estimatedDrawCalls.ToString(CultureInfo.InvariantCulture),
                ["terrainDrawCalls"] = (terrainMetrics?.DrawCalls ?? 0).ToString(CultureInfo.InvariantCulture),
                ["mainAction"] = MainThreadLongestActionName ?? string.Empty,
                ["mainActionMs"] = Number(MainThreadLongestActionMs),
                ["mainQueue"] = MainThreadPendingActions.ToString(CultureInfo.InvariantCulture),
                ["isActive"] = IsActive.ToString(),
                ["updateDispatcherMs"] = Number(updatePasses.DispatcherMs),
                ["updateGlobalMs"] = Number(updatePasses.GlobalMs),
                ["updateSceneMs"] = Number(updatePasses.SceneMs),
                ["updateFrameworkMs"] = Number(updatePasses.FrameworkMs),
                ["sceneInputMs"] = Number(updatePasses.SceneInputMs),
                ["sceneControlTreeMs"] = Number(updatePasses.SceneControlTreeMs),
                ["scenePostMs"] = Number(updatePasses.ScenePostMs),
                ["worldUpdateBaseMs"] = Number(updatePasses.WorldBaseMs),
                ["worldInitializationMs"] = Number(updatePasses.WorldInitializationMs),
                ["worldVisibilityMs"] = Number(updatePasses.WorldVisibilityMs),
                ["worldUpdateCullMs"] = Number(updatePasses.WorldCullMs),
                ["worldHoverMs"] = Number(updatePasses.WorldHoverMs),
                ["updateUnaccountedMs"] = Number(updatePasses.UnaccountedMs),
                ["sceneExceptionMs"] = Number(updatePasses.SceneExceptionMs),
                ["sceneExceptionType"] = updatePasses.SceneExceptionType ?? string.Empty,
                ["sceneDrawAllocatedKb"] = Number(passes.SceneDrawAllocatedKb),
                ["worldObjectsAllocatedKb"] = Number(passes.WorldObjectsAllocatedKb),
                ["terrainOpaqueAllocatedKb"] = Number(passes.TerrainOpaqueAllocatedKb),
                ["frameworkDrawAllocatedKb"] = Number(passes.FrameworkDrawAllocatedKb)
            };

            _telemetryPublisher?.PublishEvent(
                "slow-frame",
                $"CPU frame {frame.CpuFrameMs:F1} ms in {properties["scene"]}",
                frame.CpuFrameMs >= 50d ? TelemetrySeverity.Warning : TelemetrySeverity.Info,
                properties);
        }

        private void PublishHighAllocationFrameEvent()
        {
            var frame = _frameProfiler.Current;
            if (frame.AllocatedKb < HighAllocationFrameThresholdKb ||
                FrameIndex - _lastHighAllocationEventFrame < 120)
            {
                return;
            }

            _lastHighAllocationEventFrame = FrameIndex;
            var passes = RenderPassProfiler.Current;
            var properties = new Dictionary<string, string>(14)
            {
                ["frameIndex"] = FrameIndex.ToString(CultureInfo.InvariantCulture),
                ["scene"] = ActiveScene?.GetType().Name ?? "None",
                ["worldIndex"] = ActiveScene?.World?.WorldIndex.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                ["allocatedKb"] = frame.AllocatedKb.ToString("F3", CultureInfo.InvariantCulture),
                ["processAllocatedKb"] = frame.ProcessAllocatedKb.ToString("F3", CultureInfo.InvariantCulture),
                ["updateAllocatedKb"] = _frameProfiler.LastUpdateAllocatedKb.ToString("F3", CultureInfo.InvariantCulture),
                ["drawAllocatedKb"] = _frameProfiler.LastDrawAllocatedKb.ToString("F3", CultureInfo.InvariantCulture),
                ["updateMs"] = frame.UpdateMs.ToString("F3", CultureInfo.InvariantCulture),
                ["drawMs"] = frame.DrawMs.ToString("F3", CultureInfo.InvariantCulture),
                ["sceneDrawMs"] = passes.SceneDrawMs.ToString("F3", CultureInfo.InvariantCulture),
                ["worldObjectsMs"] = passes.WorldObjectsMs.ToString("F3", CultureInfo.InvariantCulture),
                ["sceneDrawAllocatedKb"] = passes.SceneDrawAllocatedKb.ToString("F3", CultureInfo.InvariantCulture),
                ["worldObjectsAllocatedKb"] = passes.WorldObjectsAllocatedKb.ToString("F3", CultureInfo.InvariantCulture),
                ["terrainOpaqueAllocatedKb"] = passes.TerrainOpaqueAllocatedKb.ToString("F3", CultureInfo.InvariantCulture),
                ["frameworkDrawAllocatedKb"] = passes.FrameworkDrawAllocatedKb.ToString("F3", CultureInfo.InvariantCulture),
                ["visibleObjects"] = (ActiveScene?.World?.FrameMetrics.VisibleObjects ?? 0).ToString(CultureInfo.InvariantCulture),
                ["isActive"] = IsActive.ToString()
            };

            _telemetryPublisher?.PublishEvent(
                "high-allocation",
                $"Allocated {frame.AllocatedKb:F0} KB in one frame ({properties["scene"]})",
                TelemetrySeverity.Warning,
                properties);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeNetworkSafely();   // ← won't be called a second time
                _taskScheduler?.Dispose();
                DisposeTelemetrySafely();
                AppLoggerFactory?.Dispose();
            }
            base.Dispose(disposing);
            Instance = null;
        }

        // Private Instance Methods
        // Private helper method for changing scenes. Scene changes are serialized so two
        // network/UI requests cannot dispose and initialize scenes concurrently.
        private async Task ChangeSceneInternalAsync(BaseScene newScene)
        {
            if (newScene == null)
                throw new ArgumentNullException(nameof(newScene));

            int requestGeneration = Interlocked.Increment(ref _sceneChangeGeneration);
            await _sceneChangeLock.WaitAsync();
            try
            {
                if (requestGeneration != Volatile.Read(ref _sceneChangeGeneration))
                {
                    newScene.Dispose();
                    return;
                }

                string sceneName = newScene.GetType().Name;
                _logger?.LogInformation("--- Scene change starting: {SceneType}", sceneName);
                _telemetryPublisher?.PublishEvent("scene", $"Loading {sceneName}", TelemetrySeverity.Info);

                // Returning to the dispatcher before transition work prevents the event
                // handler which requested the scene from owning the complete transition cost.
                await YieldToNextFrameAsync(
                    $"SceneChange.{sceneName}.Prepare",
                    MainThreadDispatcher.WorkPriority.Critical);

                BaseScene previousScene = ActiveScene;
                bool activateBeforeInitialization =
                    previousScene == null || newScene.CanRenderWhileInitializing;
                if (activateBeforeInitialization)
                {
                    try
                    {
                        // GameScene builds its loading shell while the previous scene is still
                        // visible. Its first active frame therefore already contains the
                        // background and progress UI instead of a cleared black target.
                        await newScene.PrepareForFirstPresentedFrameAsync();
                    }
                    catch (Exception preparationException)
                    {
                        try
                        {
                            newScene.Dispose();
                        }
                        catch (Exception disposeException)
                        {
                            _logger?.LogDebug(disposeException, "Failed disposing scene after presentation preparation error.");
                        }

                        _logger?.LogError(
                            preparationException,
                            "Scene presentation preparation failed for {SceneType}.",
                            sceneName);
                        _telemetryPublisher?.PublishEvent(
                            "scene",
                            $"Failed to prepare {sceneName}: {preparationException.Message}",
                            TelemetrySeverity.Error);
                        return;
                    }

                    if (requestGeneration != Volatile.Read(ref _sceneChangeGeneration))
                    {
                        newScene.Dispose();
                        return;
                    }
                }

                // Reserve the progressive path before the scene becomes active. Otherwise
                // GameControl.Update can start the generic Initialize() method on the first
                // transition frame and race the explicit scene-loading workflow.
                newScene.ReserveProgressiveInitialization();

                ushort? sourceMapId = previousScene?.World?.MapId;
                bool enteringGameFromCharacterSelection =
                    newScene is GameScene && previousScene is SelectCharacterScene;
                bool preserveCurrentMapScope =
                    newScene is GameScene &&
                    (enteringGameFromCharacterSelection ||
                     (sourceMapId.HasValue && sourceMapId.Value != _characterState.MapId));
                _scopeManager?.BeginWorldTransition(
                    sourceMapId,
                    preserveCurrentMapScope,
                    acceptCurrentMapScopeUpdates: enteringGameFromCharacterSelection);
                ModelObject.ResetWorldScopedInstancingState();

                if (activateBeforeInitialization)
                {
                    // Never publish a null ActiveScene. Scenes with a complete loading shell are
                    // activated first, so rendering continues seamlessly while initialization runs.
                    ActiveScene = newScene;
                    newScene.OnActivated();
                    _frameProfiler.ResetRollingWindow();

                    await YieldToNextFrameAsync(
                        $"SceneChange.{sceneName}.DisposePrevious",
                        MainThreadDispatcher.WorkPriority.Critical);

                    DisposePreviousScene(previousScene);

                    await YieldToNextFrameAsync(
                        $"SceneChange.{sceneName}.ReleasePreviewCache",
                        MainThreadDispatcher.WorkPriority.High);

                    BmdPreviewRenderer.ClearCache(releaseGpuResources: true);
                }

                try
                {
                    await YieldToNextFrameAsync(
                        $"SceneChange.{sceneName}.Initialize",
                        MainThreadDispatcher.WorkPriority.Critical);
                    await newScene.InitializeWithProgressReporting(null);

                    // A scene which was activated before initialization did not have its world
                    // yet when OnActivated was first called. Re-run the activation hook now so
                    // a newly created deferred menu-world camera is published before the next
                    // presented frame.
                    if (activateBeforeInitialization && ReferenceEquals(ActiveScene, newScene))
                        newScene.OnActivated();

                    // Scene initialization may complete from a dispatcher continuation. Force
                    // the parent transition to unwind before its final phase is queued.
                    await Task.Yield();
                }
                catch (Exception ex)
                {
                    if (Client.Main.Diagnostics.StressHarness.Enabled)
                        Console.WriteLine($"[stress] scene initialization failed: {ex}");
                    if (ReferenceEquals(ActiveScene, newScene))
                        ActiveScene = null;

                    try
                    {
                        newScene.Dispose();
                    }
                    catch (Exception disposeException)
                    {
                        _logger?.LogDebug(disposeException, "Failed disposing scene after initialization error.");
                    }

                    _scopeManager?.CompleteWorldTransition();
                    _logger?.LogError(ex, "Scene initialization failed for {SceneType}.", sceneName);
                    _telemetryPublisher?.PublishEvent(
                        "scene",
                        $"Failed to load {sceneName}: {ex.Message}",
                        TelemetrySeverity.Error);
                    return;
                }

                if (!activateBeforeInitialization)
                {
                    // Scenes without their own initialization renderer remain off-screen until
                    // fully ready. The previous scene stays visible, then the swap happens
                    // atomically without an intermediate black frame.
                    await YieldToNextFrameAsync(
                        $"SceneChange.{sceneName}.Activate",
                        MainThreadDispatcher.WorkPriority.Critical);

                    ActiveScene = newScene;
                    newScene.OnActivated();
                    _frameProfiler.ResetRollingWindow();

                    await YieldToNextFrameAsync(
                        $"SceneChange.{sceneName}.DisposePrevious",
                        MainThreadDispatcher.WorkPriority.Critical);

                    DisposePreviousScene(previousScene);

                    await YieldToNextFrameAsync(
                        $"SceneChange.{sceneName}.ReleasePreviewCache",
                        MainThreadDispatcher.WorkPriority.High);

                    BmdPreviewRenderer.ClearCache(releaseGpuResources: true);
                }

                await YieldToNextFrameAsync(
                    $"SceneChange.{sceneName}.Finalize",
                    MainThreadDispatcher.WorkPriority.Critical);

                _scopeManager?.CompleteWorldTransition();
                ResetFramePerformanceWindow($"scene {sceneName} ready");
                _logger?.LogInformation("--- Scene change completed: {SceneType}", sceneName);
                _telemetryPublisher?.PublishEvent("scene", $"Loaded {sceneName}", TelemetrySeverity.Info);
            }
            finally
            {
                _sceneChangeLock.Release();
            }
        }

        private void DisposePreviousScene(BaseScene previousScene)
        {
            if (previousScene == null)
                return;

            try
            {
                previousScene.Dispose();
            }
            catch (Exception disposeException)
            {
                _logger?.LogError(
                    disposeException,
                    "Failed disposing previous scene {SceneType}.",
                    previousScene.GetType().Name);
            }
        }

        private async Task ObserveSceneChangeAsync(Task sceneChangeTask)
        {
            try
            {
                await sceneChangeTask.ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Unhandled scene change failure.");
            }
        }

        private void CheckShaderToggles()
        {
            if (Keyboard.IsKeyDown(Keys.LeftShift))
            {
                if (PrevKeyboard.IsKeyDown(Keys.F1) && Keyboard.IsKeyUp(Keys.F1))
                    GraphicsManager.Instance.IsAlphaRGBEnabled = !GraphicsManager.Instance.IsAlphaRGBEnabled;
                else if (PrevKeyboard.IsKeyDown(Keys.F2) && Keyboard.IsKeyUp(Keys.F2))
                    GraphicsManager.Instance.IsFXAAEnabled = !GraphicsManager.Instance.IsFXAAEnabled;
            }

            if (Keyboard.IsKeyDown(Keys.LeftControl) || Keyboard.IsKeyDown(Keys.RightControl))
            {
                if (PrevKeyboard.IsKeyDown(Keys.F8) && Keyboard.IsKeyUp(Keys.F8))
                    Constants.DRAW_BOUNDING_BOXES = !Constants.DRAW_BOUNDING_BOXES;
                else if (PrevKeyboard.IsKeyDown(Keys.F9) && Keyboard.IsKeyUp(Keys.F9))
                    Constants.DRAW_BOUNDING_BOXES_INTERACTIVES = !Constants.DRAW_BOUNDING_BOXES_INTERACTIVES;
            }
        }

        public void ApplyGraphicsOptions()
        {
            bool graphicsDeviceChangeRequired = false;
#if !(ANDROID || IOS)
            bool runUncapped = Constants.UNLIMITED_FPS || Constants.DISABLE_VSYNC;
            bool desiredVSync = !runUncapped;
            graphicsDeviceChangeRequired |=
                _graphics.SynchronizeWithVerticalRetrace != desiredVSync;
            _graphics.SynchronizeWithVerticalRetrace = desiredVSync;
            // Present already paces VSync frames. A second, fixed 60 Hz update clock
            // adds waits and catch-up Updates before Draw when presentation drifts or
            // misses a refresh. Keep one variable-time Update per rendered frame, as
            // in uncapped mode; movement and animations already use ElapsedGameTime.
            IsFixedTimeStep = false;
            TargetElapsedTime = runUncapped
                ? TimeSpan.FromMilliseconds(1)
                : TimeSpan.FromSeconds(1.0 / 60.0);
#endif
            // MSAA is applied to the scene render target only (GraphicsManager.EnsureRenderTargets recreates it when
            // Constants.MSAA_SAMPLES changes), so switching it never resets the device.
            graphicsDeviceChangeRequired |= _graphics.PreferMultiSampling;
            _graphics.PreferMultiSampling = false;

            // ApplyChanges recreates the backbuffer and render targets. Never invoke it mid-game on
            // Android/iOS where resetting the EGL surface can hang or black-screen the GL thread.
#if !(ANDROID || IOS)
            if (graphicsDeviceChangeRequired)
                _graphics.ApplyChanges();
#endif
        }

        private Task ChangeSceneAsync(Type sceneType)
        {
            if (sceneType == null)
                throw new ArgumentNullException(nameof(sceneType));

            var scene = (BaseScene)Activator.CreateInstance(sceneType);
            return ChangeSceneInternalAsync(scene);
        }

        private void UpdateInputInfo(GameTime gameTime)
        {
            if (OperatingSystem.IsAndroid())
            {
                EnsureMobileDisplaySynced();
            }

            var mouseState = Microsoft.Xna.Framework.Input.Mouse.GetState();
            var touchState = TouchPanel.GetState();

            PrevMouseState = Mouse;
            PrevUiMouseState = UiMouseState;
            PrevKeyboard = Keyboard;
            PrevTouchState = Touch;

            // --- PHYSICAL DEVICES ---
            // Always update keyboard and touch state
            Keyboard = Microsoft.Xna.Framework.Input.Keyboard.GetState();
            Touch = touchState;

            bool hadInteraction = touchState.Count > 0 ||
                                  mouseState.LeftButton == ButtonState.Pressed ||
                                  mouseState.RightButton == ButtonState.Pressed ||
                                  Keyboard.GetPressedKeyCount() > 0;
            if (hadInteraction)
            {
                _lastUserInteractionTicks = Stopwatch.GetTimestamp();
                if (Constants.IsAfkPowerSaveActive)
                    Constants.IsAfkPowerSaveActive = false;
            }

            // Get back buffer and window dimensions
            int backBufferWidth = GraphicsDevice.PresentationParameters.BackBufferWidth;
            int backBufferHeight = GraphicsDevice.PresentationParameters.BackBufferHeight;

            // In borderless fullscreen, Window.ClientBounds may return screen size while
            // back buffer is smaller. We need to check if mouse needs scaling.
            // Use Window.ClientBounds for the actual area where mouse events are reported.
            var clientBounds = Window.ClientBounds;
            int inputAreaWidth = clientBounds.Width > 0 ? clientBounds.Width : backBufferWidth;
            int inputAreaHeight = clientBounds.Height > 0 ? clientBounds.Height : backBufferHeight;

            // Calculate scale factors for converting input coords to back buffer coords
            float scaleX = (float)backBufferWidth / inputAreaWidth;
            float scaleY = (float)backBufferHeight / inputAreaHeight;

            // Convert mouse position from window space to back buffer space
            float mouseBackBufferX = mouseState.X * scaleX;
            float mouseBackBufferY = mouseState.Y * scaleY;
            var mouseBackBufferPos = new Vector2(mouseBackBufferX, mouseBackBufferY);

            // Check if mouse is within back buffer bounds (using converted coordinates)
            var mouseInWindow = mouseBackBufferX >= 0 && mouseBackBufferX < backBufferWidth &&
                                mouseBackBufferY >= 0 && mouseBackBufferY < backBufferHeight;

            // --- VIRTUAL MOUSE (UI) + UNIFIED BACKBUFFER POINTER ---

            if (Touch.Count > 0)
            {
                // CASE 1: Touch detected (Android/Touchscreen).
                // Map touch into exact back buffer pixel coordinates immediately on frame 1 so
                // 3D ground picking (WalkableWorldControl), MouseRay (NPC/monster hover), and UI
                // all see the exact same current-frame pointer instead of a 1-frame stale Mouse.GetState().
                // When steering with the virtual joystick on one thumb and tapping with the other,
                // follow the non-joystick touch so the cursor tracks the active tap/target finger.
                var touch = SelectPrimaryTouch(Touch);
                PrimaryTouch = touch;
                var touchBackBufferPos = ConvertTouchToBackBuffer(touch.Position, backBufferWidth, backBufferHeight);
                int bbX = (int)MathF.Round(touchBackBufferPos.X);
                int bbY = (int)MathF.Round(touchBackBufferPos.Y);

                MouseInBackBuffer = touchBackBufferPos;
                _lastValidMouseInBackBuffer = touchBackBufferPos;

                // Touch as left mouse button.
                // Never synthesize a left-mouse press from the virtual joystick's own steering finger;
                // the joystick tracks its dedicated Touch.Id directly, so suppressing LeftButton here
                // prevents ground click-to-move / phantom world taps while steering or when the right thumb lifts.
                int joystickTouchId = Controls.UI.Game.Hud.VirtualJoystickControl.ActiveTouchId;
                bool isOwnedByJoystick = joystickTouchId >= 0 && touch.Id == joystickTouchId;

                // If a very fast tap pressed AND released inside the same frame without ever
                // emitting a Pressed frame in PrevTouchState, synthesize one Pressed frame now
                // so single-tap UI buttons (e.g. Inventory "学习技能") respond on the first tap.
                bool activeTouch = !isOwnedByJoystick && (touch.State == TouchLocationState.Pressed || touch.State == TouchLocationState.Moved);
                bool subFrameQuickTap = !isOwnedByJoystick
                    && !activeTouch
                    && touch.State == TouchLocationState.Released
                    && PrevUiMouseState.LeftButton == Microsoft.Xna.Framework.Input.ButtonState.Released
                    && !WasTouchActiveInCollection(PrevTouchState, touch.Id);
                var leftButtonState = (activeTouch || subFrameQuickTap)
                    ? Microsoft.Xna.Framework.Input.ButtonState.Pressed
                    : Microsoft.Xna.Framework.Input.ButtonState.Released;

                Mouse = new Microsoft.Xna.Framework.Input.MouseState(
                    bbX,
                    bbY,
                    0,
                    leftButtonState,
                    Microsoft.Xna.Framework.Input.ButtonState.Released,
                    Microsoft.Xna.Framework.Input.ButtonState.Released,
                    Microsoft.Xna.Framework.Input.ButtonState.Released,
                    Microsoft.Xna.Framework.Input.ButtonState.Released);

                var virtualTouchPos = UiScaler.ToVirtual(new Microsoft.Xna.Framework.Point(bbX, bbY));

                UiTouchPosition = virtualTouchPos;
                UiMousePosition = virtualTouchPos; // Mouse follows finger

                UiMouseState = new Microsoft.Xna.Framework.Input.MouseState(
                    virtualTouchPos.X,
                    virtualTouchPos.Y,
                    0,
                    leftButtonState,
                    Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released);
            }
            else if (OperatingSystem.IsAndroid())
            {
                // Keep pointer at the last touch position when finger is lifted so UI click-on-release
                // and world raycasts never jump back to stale Mouse.GetState() coordinates.
                MouseInBackBuffer = _lastValidMouseInBackBuffer;
                int bbX = (int)MathF.Round(MouseInBackBuffer.X);
                int bbY = (int)MathF.Round(MouseInBackBuffer.Y);

                Mouse = new Microsoft.Xna.Framework.Input.MouseState(
                    bbX,
                    bbY,
                    0,
                    Microsoft.Xna.Framework.Input.ButtonState.Released,
                    Microsoft.Xna.Framework.Input.ButtonState.Released,
                    Microsoft.Xna.Framework.Input.ButtonState.Released,
                    Microsoft.Xna.Framework.Input.ButtonState.Released,
                    Microsoft.Xna.Framework.Input.ButtonState.Released);

                UiMousePosition = PrevUiMouseState.Position;
                UiTouchPosition = PrevUiMouseState.Position;

                UiMouseState = new Microsoft.Xna.Framework.Input.MouseState(
                    UiMousePosition.X, UiMousePosition.Y,
                    0,
                    Microsoft.Xna.Framework.Input.ButtonState.Released,
                    Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released);
            }
            else
            {
                if (!IsActive || !mouseInWindow)
                {
                    Mouse = PrevMouseState;
                    MouseInBackBuffer = _lastValidMouseInBackBuffer;
                    Keyboard = new KeyboardState(); // Clear keyboard on PC when inactive
                }
                else
                {
                    Mouse = mouseState;
                    MouseInBackBuffer = mouseBackBufferPos;
                    _lastValidMouseInBackBuffer = mouseBackBufferPos;
                }

                // WINDOWS/DESKTOP: Use backbuffer-mapped mouse position so borderless fullscreen scaling stays 1:1 with UI.
                var mouseBackBufferPoint = new Microsoft.Xna.Framework.Point(
                    (int)MathF.Round(MouseInBackBuffer.X),
                    (int)MathF.Round(MouseInBackBuffer.Y));
                UiMousePosition = Controls.UI.Ornate.OrnatePointer.DiagnosticPosition ?? UiScaler.ToVirtual(mouseBackBufferPoint);
                UiTouchPosition = UiMousePosition;

                UiMouseState = new Microsoft.Xna.Framework.Input.MouseState(
                    UiMousePosition.X,
                    UiMousePosition.Y,
                    Mouse.ScrollWheelValue,
                    Mouse.LeftButton,
                    Mouse.MiddleButton,
                    Mouse.RightButton,
                    Mouse.XButton1,
                    Mouse.XButton2);
            }

            // Update MouseRay when pointer position, camera, or backbuffer dimensions change.
            bool shouldUpdateRay = false;
            var currentBackBufferSize = new Point(backBufferWidth, backBufferHeight);

            if (MouseInBackBuffer != _lastMouseRayBackBufferPos)
                shouldUpdateRay = true;

            if (currentBackBufferSize != _lastMouseRayBackBufferSize)
                shouldUpdateRay = true;

            ulong cameraVersion = Camera.Instance.StateVersion;
            if (_lastMouseRayCameraVersion != cameraVersion)
                shouldUpdateRay = true;

            if (shouldUpdateRay)
            {
                UpdateMouseRay();
                _lastMouseRayBackBufferPos = MouseInBackBuffer;
                _lastMouseRayBackBufferSize = currentBackBufferSize;
                _lastMouseRayCameraVersion = cameraVersion;
            }
        }

        private static bool WasTouchActiveInCollection(TouchCollection touches, int touchId)
        {
            for (int i = 0; i < touches.Count; i++)
            {
                var t = touches[i];
                if (t.Id == touchId && (t.State == TouchLocationState.Pressed || t.State == TouchLocationState.Moved))
                    return true;
            }
            return false;
        }

        private static TouchLocation SelectPrimaryTouch(TouchCollection touches)
        {
            if (touches.Count <= 1)
                return touches[0];

            int joystickTouchId = Controls.UI.Game.Hud.VirtualJoystickControl.ActiveTouchId;

            // 1. Prefer a newly Pressed non-joystick touch so a fresh tap never loses to an older Released finger.
            for (int i = 0; i < touches.Count; i++)
            {
                if (touches[i].Id != joystickTouchId && touches[i].State == TouchLocationState.Pressed)
                    return touches[i];
            }

            // 2. Next prefer an actively Moved non-joystick touch.
            for (int i = 0; i < touches.Count; i++)
            {
                if (touches[i].Id != joystickTouchId && touches[i].State == TouchLocationState.Moved)
                    return touches[i];
            }

            // 3. Fallback to any non-joystick touch, then touches[0].
            if (joystickTouchId >= 0)
            {
                for (int i = 0; i < touches.Count; i++)
                {
                    if (touches[i].Id != joystickTouchId)
                        return touches[i];
                }
            }

            return touches[0];
        }

        /// <summary>
        /// Converts a MonoGame <see cref="TouchLocation.Position"/> into virtual UI coordinates
        /// using the exact same backbuffer mapping as <see cref="UiMouseState"/> and <see cref="CursorControl"/>.
        /// </summary>
        public Point ConvertTouchToVirtual(Vector2 touchPos)
        {
            int backBufferWidth = GraphicsDevice?.PresentationParameters.BackBufferWidth ?? Math.Max(1, Width);
            int backBufferHeight = GraphicsDevice?.PresentationParameters.BackBufferHeight ?? Math.Max(1, Height);
            Vector2 bbPos = ConvertTouchToBackBuffer(touchPos, backBufferWidth, backBufferHeight);
            return UiScaler.ToVirtual(new Point((int)MathF.Round(bbPos.X), (int)MathF.Round(bbPos.Y)));
        }

        private Vector2 ConvertTouchToBackBuffer(Vector2 touchPos, int backBufferWidth, int backBufferHeight)
        {
            int touchDisplayW = TouchPanel.DisplayWidth > 0 ? TouchPanel.DisplayWidth : backBufferWidth;
            int touchDisplayH = TouchPanel.DisplayHeight > 0 ? TouchPanel.DisplayHeight : backBufferHeight;

            float bbX;
            float bbY;
            if (OperatingSystem.IsAndroid())
            {
                var clientBounds = Window.ClientBounds;
                int cbW = clientBounds.Width > 0 ? clientBounds.Width : touchDisplayW;
                int cbH = clientBounds.Height > 0 ? clientBounds.Height : touchDisplayH;

                int viewW = _mobileViewWidth > 0 ? _mobileViewWidth : cbW;
                int viewH = _mobileViewHeight > 0 ? _mobileViewHeight : cbH;

                // Fast exact 1:1 path guaranteed by EnsureMobileDisplaySynced():
                // ClientBounds == (0, 0, bbW, bbH) == SurfaceView == TouchPanel.Display.
                if (clientBounds.X == 0 && clientBounds.Y == 0 &&
                    cbW == backBufferWidth && cbH == backBufferHeight &&
                    touchDisplayW == backBufferWidth && touchDisplayH == backBufferHeight &&
                    viewW == backBufferWidth && viewH == backBufferHeight)
                {
                    bbX = touchPos.X;
                    bbY = touchPos.Y;
                }
                else
                {
                    // Recover raw SurfaceView-local MotionEvent pixels by inverting MonoGame's
                    // AndroidTouchEventManager (-ClientBounds.X/Y) and TouchPanelState (* Display / ClientBounds).
                    float viewX = touchPos.X * ((float)cbW / touchDisplayW) + clientBounds.X;
                    float viewY = touchPos.Y * ((float)cbH / touchDisplayH) + clientBounds.Y;

                    bool surfaceHardwareScaled =
                        _mobileSurfaceWidth > 0 && _mobileSurfaceHeight > 0 &&
                        (_mobileSurfaceWidth != viewW || _mobileSurfaceHeight != viewH);

                    if (surfaceHardwareScaled)
                    {
                        // OEM Game Booster / SurfaceFlinger stretches the smaller EGL surface across the full view.
                        bbX = viewX * ((float)backBufferWidth / viewW);
                        bbY = viewY * ((float)backBufferHeight / viewH);
                    }
                    else
                    {
                        // Default OpenGL ES framebuffer renders via GL.Viewport(0, 0, bbW, bbH) anchored
                        // at the bottom-left of the view (X in [0..bbW], Y in [viewH - bbH .. viewH]).
                        bbX = viewX;
                        bbY = viewY - Math.Max(0, viewH - backBufferHeight);
                    }
                }
            }
            else
            {
                // TouchPanel coordinates are already in TouchPanel.DisplayWidth x DisplayHeight space.
                bbX = touchPos.X * ((float)backBufferWidth / touchDisplayW);
                bbY = touchPos.Y * ((float)backBufferHeight / touchDisplayH);
            }

            return new Vector2(
                Math.Clamp(bbX, 0f, Math.Max(0, backBufferWidth - 1)),
                Math.Clamp(bbY, 0f, Math.Max(0, backBufferHeight - 1)));
        }

        private void UpdateMouseRay()
        {
            // MouseInBackBuffer is the unified, current-frame backbuffer pointer for both touch and mouse.
            Vector2 inputPosition = MouseInBackBuffer;

            // Create viewport matching actual back buffer size for correct unprojection
            // (GraphicsDevice.Viewport may be set to render target size from previous frame)
            var backBufferViewport = new Viewport(
                0, 0,
                GraphicsDevice.PresentationParameters.BackBufferWidth,
                GraphicsDevice.PresentationParameters.BackBufferHeight);

            Vector3 nearPoint = backBufferViewport.Unproject(
                new Vector3(inputPosition, 0f),
                Camera.Instance.Projection,
                Camera.Instance.View,
                Matrix.Identity);
            Vector3 farPoint = backBufferViewport.Unproject(
                new Vector3(inputPosition, 1f),
                Camera.Instance.Projection,
                Camera.Instance.View,
                Matrix.Identity);

            Vector3 direction = farPoint - nearPoint;
            if (direction.LengthSquared() > 1e-8f)
                direction.Normalize();
            else
                direction = Vector3.UnitZ;
            MouseRay = new Ray(nearPoint, direction);
        }

        private bool DrawSceneToMainRenderTarget(GameTime gameTime)
        {
            var world = ActiveScene?.World;
            long renderFailureSequence = world?.FrameMetrics.LastRenderFailureSequence ?? 0;

            // Finish off-screen shadows before touching the (potentially supersampled,
            // multisampled) scene. Switching away mid-scene resolves MSAA and preserves
            // the entire color/depth target just to resume it immediately afterward.
            _currentDrawPhase = "Scene.ShadowMap";
            if (ActiveScene is GameScene gameScene)
                gameScene.PrepareShadowMapForDraw();

            GraphicsDevice.SetRenderTarget(GraphicsManager.Instance.MainRenderTarget);

            // Always start the current image from the canonical scene background. Keeping
            // color data from an older frame caused stale terrain/objects to remain visible
            // in map holes. A separate recovery target now owns the last complete frame.
            GraphicsDevice.Clear(ActiveScene?.World?.ClearColor ?? FallbackClearColor);

            // Ensure correct culling for 3D models
            GraphicsDevice.RasterizerState = RasterizerState.CullCounterClockwise;
            GraphicsDevice.DepthStencilState = DepthStencilState.Default;
            GraphicsDevice.BlendState = BlendState.AlphaBlend;

            _currentDrawPhase = "Scene.Draw";
            var sceneDrawStarted = RenderPassProfiler.Start();
            ActiveScene?.Draw(gameTime);
            RenderPassProfiler.AddSceneDraw(sceneDrawStarted);

            _currentDrawPhase = "Scene.DrawAfter";
            var sceneAfterStarted = RenderPassProfiler.Start();
            ActiveScene?.DrawAfter(gameTime);
            RenderPassProfiler.AddSceneAfter(sceneAfterStarted);

            GraphicsDevice.SetRenderTarget(null);
            return world != null &&
                   world.FrameMetrics.LastRenderFailureSequence != renderFailureSequence;
        }

        private void DrawSceneDirectToBackBuffer(GameTime gameTime)
        {
            GraphicsDevice.SetRenderTarget(null);
            GraphicsDevice.Clear(ActiveScene?.World?.ClearColor ?? FallbackClearColor);

            // Keep the same scene state setup as the intermediate render path.
            GraphicsDevice.RasterizerState = RasterizerState.CullCounterClockwise;
            GraphicsDevice.DepthStencilState = DepthStencilState.Default;
            GraphicsDevice.BlendState = BlendState.AlphaBlend;

            _currentDrawPhase = "Scene.Draw";
            var sceneDrawStarted = RenderPassProfiler.Start();
            ActiveScene?.Draw(gameTime);
            RenderPassProfiler.AddSceneDraw(sceneDrawStarted);

            _currentDrawPhase = "Scene.DrawAfter";
            var sceneAfterStarted = RenderPassProfiler.Start();
            ActiveScene?.DrawAfter(gameTime);
            RenderPassProfiler.AddSceneAfter(sceneAfterStarted);
        }

        private bool ShouldUseIntermediateRenderTarget()
        {
            // GameScene always renders off-screen so a late render/resource failure can
            // present preserved scene color instead of flashing the backbuffer black.
            if (ActiveScene is GameScene)
                return true;

            // Required when resolution scaling is active or brightness/gamma-correction pass is needed.
            if (MathF.Abs(Constants.RENDER_SCALE - 1.0f) > 0.0001f ||
                MathF.Abs(Constants.GAME_BRIGHTNESS - 1.0f) > 0.005f ||
                Constants.MSAA_ENABLED)
                return true;

            var graphics = GraphicsManager.Instance;
            if (graphics == null)
                return false;

            bool alphaRgb = graphics.IsAlphaRGBEnabled && graphics.AlphaRGBEffect != null;
            bool fxaa = graphics.IsFXAAEnabled && graphics.FXAAEffect != null;
            return alphaRgb || fxaa;
        }

        private RenderTarget2D _interfaceTarget;

        private bool CanDrawInterfaceToBackBuffer()
        {
#if WINDOWS_DX && !NATIVE_BACKEND
            return Constants.ENABLE_DIRECT_BACKBUFFER_UI && ActiveScene is GameScene &&
                GraphicsDevice.PresentationParameters.RenderTargetUsage == RenderTargetUsage.PreserveContents;
#else
            return false;
#endif
        }

        private void EnsureInterfaceTarget()
        {
            var pp = GraphicsDevice.PresentationParameters;
            if (_interfaceTarget != null && !_interfaceTarget.IsDisposed &&
                _interfaceTarget.Width == pp.BackBufferWidth && _interfaceTarget.Height == pp.BackBufferHeight)
                return;

            _interfaceTarget?.Dispose();
            _interfaceTarget = new RenderTarget2D(GraphicsDevice, pp.BackBufferWidth, pp.BackBufferHeight,
                false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        }

        /// <summary>Draws the deferred interface at full resolution over the processed scene.</summary>
        private void DrawDeferredInterface(GameTime gameTime, RenderTarget2D destination)
        {
            if (ActiveScene is not Client.Main.Scenes.BaseScene scene)
                return;

            _currentDrawPhase = "Scene.Interface";
            GraphicsDevice.SetRenderTarget(destination);
            UiScaler.NativeResolutionPass = true;
            try
            {
                scene.DrawDeferredInterface(gameTime);
                if (Constants.IsAfkPowerSaveActive)
                    DrawAfkPowerSaveOverlay();
            }
            finally
            {
                UiScaler.NativeResolutionPass = false;
            }
        }

        private void DrawAfkPowerSaveOverlay()
        {
            var sb = GraphicsManager.Instance?.Sprite;
            var pixel = GraphicsManager.Instance?.Pixel;
            if (sb == null || pixel == null)
                return;

            var vp = GraphicsDevice.Viewport;
            if (vp.Width <= 0 || vp.Height <= 0)
                return;

            sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
            // Soft dark scrim to cut OLED display power draw while keeping battle and HP/MP softly visible.
            sb.Draw(pixel, new Rectangle(0, 0, vp.Width, vp.Height), Color.Black * 0.42f);

            var font = GraphicsManager.Instance.Font;
            if (font != null)
            {
                const string titleText = "省电模式已开启 · 轻触屏幕即可解除";
                const string subPrefix = "如需关闭自动省电，请前往 ";
                const string subHighlight = "系统设置";
                const string subSuffix = " 中关闭";

                float titleScale = Math.Clamp(vp.Height / 1080f * 0.66f, 0.42f, 0.88f);
                float subScale = titleScale * 0.78f;

                Vector2 titleRaw = font.MeasureString(titleText);
                Vector2 subPrefixRaw = font.MeasureString(subPrefix);
                Vector2 subHighRaw = font.MeasureString(subHighlight);
                Vector2 subSuffixRaw = font.MeasureString(subSuffix);
                float subRawW = subPrefixRaw.X + subHighRaw.X + subSuffixRaw.X;

                int padX = Math.Max(32, (int)(vp.Height * 0.044f));
                int padY = Math.Max(16, (int)(vp.Height * 0.021f));
                int diamondSize = Math.Max(6, (int)(vp.Height * 0.0078f));
                int diamondGap = Math.Max(12, (int)(vp.Height * 0.015f));
                int titleDecorExtra = (diamondSize + diamondGap) * 2;

                float maxInnerW = Math.Max(260f, vp.Width * 0.88f - padX * 2);
                float maxContentW = MathF.Max(titleRaw.X * titleScale + titleDecorExtra, subRawW * subScale);
                if (maxContentW > maxInnerW && maxContentW > 0f)
                {
                    float shrink = maxInnerW / maxContentW;
                    titleScale *= shrink;
                    subScale *= shrink;
                }

                Vector2 titleSize = titleRaw * titleScale;
                Vector2 subPrefixSize = subPrefixRaw * subScale;
                Vector2 subHighSize = subHighRaw * subScale;
                Vector2 subSuffixSize = subSuffixRaw * subScale;
                float subTotalW = subPrefixSize.X + subHighSize.X + subSuffixSize.X;
                float subHeight = MathF.Max(subPrefixSize.Y, MathF.Max(subHighSize.Y, subSuffixSize.Y));

                int dividerGap = Math.Max(9, (int)(vp.Height * 0.011f));
                int contentW = (int)MathF.Ceiling(MathF.Max(titleSize.X + titleDecorExtra, subTotalW));
                int cardW = contentW + padX * 2;
                int cardH = (int)MathF.Ceiling(titleSize.Y + subHeight) + dividerGap * 2 + 1 + padY * 2;
                int cardX = (vp.Width - cardW) / 2;
                int cardY = Math.Max(18, (int)(vp.Height * 0.145f));
                var cardRect = new Rectangle(cardX, cardY, cardW, cardH);

                // Gentle breathing pulse (smooth even at 15 FPS) so players know auto-hunt is alive.
                double nowSec = GameTime?.TotalGameTime.TotalSeconds ?? 0.0;
                float pulse = 0.5f + 0.5f * MathF.Sin((float)(nowSec * 2.1));

                // Soft layered drop shadow for depth over combat scene.
                sb.Draw(pixel, new Rectangle(cardX - 6, cardY - 4, cardW + 12, cardH + 10), Color.Black * 0.24f);
                sb.Draw(pixel, new Rectangle(cardX - 3, cardY - 2, cardW + 6, cardH + 6), Color.Black * 0.36f);

                // Deep obsidian translucent glass fill with subtle top metallic sheen.
                sb.Draw(pixel, cardRect, new Color(11, 13, 21, 224));
                int topSheenH = Math.Max(2, cardH / 2);
                sb.Draw(pixel, new Rectangle(cardX + 1, cardY + 1, cardW - 2, topSheenH), new Color(36, 40, 58, 36));
                sb.Draw(pixel, new Rectangle(cardX + 1, cardY + 1, cardW - 2, 2), new Color(255, 224, 150, 26));

                // Outer antique-gold frame & subtle inner hairline bezel.
                Color outerGold = new Color(188, 146, 76, (int)(175 + 45 * pulse));
                Color innerGold = new Color(236, 198, 122, (int)(70 + 30 * pulse));
                sb.Draw(pixel, new Rectangle(cardX, cardY, cardW, 1), outerGold);
                sb.Draw(pixel, new Rectangle(cardX, cardRect.Bottom - 1, cardW, 1), outerGold);
                sb.Draw(pixel, new Rectangle(cardX, cardY, 1, cardH), outerGold);
                sb.Draw(pixel, new Rectangle(cardRect.Right - 1, cardY, 1, cardH), outerGold);

                int inset = 3;
                sb.Draw(pixel, new Rectangle(cardX + inset, cardY + inset, cardW - inset * 2, 1), innerGold);
                sb.Draw(pixel, new Rectangle(cardX + inset, cardRect.Bottom - 1 - inset, cardW - inset * 2, 1), innerGold);
                sb.Draw(pixel, new Rectangle(cardX + inset, cardY + inset, 1, cardH - inset * 2), innerGold);
                sb.Draw(pixel, new Rectangle(cardRect.Right - 1 - inset, cardY + inset, 1, cardH - inset * 2), innerGold);

                // Ornate gold L-shaped corner brackets.
                int cornerLen = Math.Max(12, Math.Min(22, cardH / 4));
                Color cornerGold = new Color(244, 210, 132, (int)(205 + 40 * pulse));
                // Top-left
                sb.Draw(pixel, new Rectangle(cardX - 1, cardY - 1, cornerLen, 2), cornerGold);
                sb.Draw(pixel, new Rectangle(cardX - 1, cardY - 1, 2, cornerLen), cornerGold);
                // Top-right
                sb.Draw(pixel, new Rectangle(cardRect.Right - cornerLen + 1, cardY - 1, cornerLen, 2), cornerGold);
                sb.Draw(pixel, new Rectangle(cardRect.Right - 1, cardY - 1, 2, cornerLen), cornerGold);
                // Bottom-left
                sb.Draw(pixel, new Rectangle(cardX - 1, cardRect.Bottom - 1, cornerLen, 2), cornerGold);
                sb.Draw(pixel, new Rectangle(cardX - 1, cardRect.Bottom - cornerLen + 1, 2, cornerLen), cornerGold);
                // Bottom-right
                sb.Draw(pixel, new Rectangle(cardRect.Right - cornerLen + 1, cardRect.Bottom - 1, cornerLen, 2), cornerGold);
                sb.Draw(pixel, new Rectangle(cardRect.Right - 1, cardRect.Bottom - cornerLen + 1, 2, cornerLen), cornerGold);

                // Row 1: Title + twin rotated gold diamond emblems.
                float titleX = cardX + (cardW - titleSize.X) * 0.5f;
                float titleY = cardY + padY;
                float titleCenterY = titleY + titleSize.Y * 0.5f;

                Color diamondGlow = new Color(252, 218, 128, (int)(160 + 85 * pulse));
                Vector2 leftDiamondPos = new Vector2(titleX - diamondGap - diamondSize * 0.5f, titleCenterY);
                Vector2 rightDiamondPos = new Vector2(titleX + titleSize.X + diamondGap + diamondSize * 0.5f, titleCenterY);
                sb.Draw(pixel, leftDiamondPos, null, diamondGlow, MathHelper.PiOver4, new Vector2(0.5f, 0.5f), diamondSize, SpriteEffects.None, 0f);
                sb.Draw(pixel, rightDiamondPos, null, diamondGlow, MathHelper.PiOver4, new Vector2(0.5f, 0.5f), diamondSize, SpriteEffects.None, 0f);

                Color titleColor = Color.Lerp(new Color(244, 216, 146), new Color(255, 238, 186), pulse * 0.55f);
                sb.DrawString(font, titleText, new Vector2(titleX + 1f, titleY + 1.5f), Color.Black * 0.90f, 0f, Vector2.Zero, titleScale, SpriteEffects.None, 0f);
                sb.DrawString(font, titleText, new Vector2(titleX, titleY), titleColor, 0f, Vector2.Zero, titleScale, SpriteEffects.None, 0f);

                // Subtle center-lit fading gold divider line.
                int divY = (int)MathF.Round(titleY + titleSize.Y + dividerGap);
                int divTotalW = Math.Max(40, cardW - padX * 2);
                int divX = cardX + (cardW - divTotalW) / 2;
                int segW = divTotalW / 3;
                sb.Draw(pixel, new Rectangle(divX, divY, segW, 1), new Color(212, 174, 96, 42));
                sb.Draw(pixel, new Rectangle(divX + segW, divY, divTotalW - segW * 2, 1), new Color(238, 200, 120, 120));
                sb.Draw(pixel, new Rectangle(divX + divTotalW - segW, divY, segW, 1), new Color(212, 174, 96, 42));

                // Row 2: Soft muted subtitle with highlighted gold "系统设置".
                float subX = cardX + (cardW - subTotalW) * 0.5f;
                float subY = divY + 1 + dividerGap;
                Color subMuted = new Color(188, 184, 174, 230);
                Color subGold = new Color(246, 212, 128, 245);

                sb.DrawString(font, subPrefix, new Vector2(subX + 1f, subY + 1f), Color.Black * 0.85f, 0f, Vector2.Zero, subScale, SpriteEffects.None, 0f);
                sb.DrawString(font, subPrefix, new Vector2(subX, subY), subMuted, 0f, Vector2.Zero, subScale, SpriteEffects.None, 0f);

                float highX = subX + subPrefixSize.X;
                sb.DrawString(font, subHighlight, new Vector2(highX + 1f, subY + 1f), Color.Black * 0.85f, 0f, Vector2.Zero, subScale, SpriteEffects.None, 0f);
                sb.DrawString(font, subHighlight, new Vector2(highX, subY), subGold, 0f, Vector2.Zero, subScale, SpriteEffects.None, 0f);

                float sufX = highX + subHighSize.X;
                sb.DrawString(font, subSuffix, new Vector2(sufX + 1f, subY + 1f), Color.Black * 0.85f, 0f, Vector2.Zero, subScale, SpriteEffects.None, 0f);
                sb.DrawString(font, subSuffix, new Vector2(sufX, subY), subMuted, 0f, Vector2.Zero, subScale, SpriteEffects.None, 0f);
            }
            sb.End();
        }

        private void ApplyPostProcessingEffects(RenderTarget2D destinationTarget)
        {
            RenderTarget2D sourceTarget = GraphicsManager.Instance.MainRenderTarget;

            if (GraphicsManager.Instance.IsAlphaRGBEnabled && GraphicsManager.Instance.AlphaRGBEffect != null)
            {
                RenderTarget2D destination = GraphicsManager.Instance.TempTarget1;
                ApplyEffect(GraphicsManager.Instance.AlphaRGBEffect, sourceTarget, destination);
                sourceTarget = destination;
            }

            if (GraphicsManager.Instance.IsFXAAEnabled && GraphicsManager.Instance.FXAAEffect != null)
            {
                RenderTarget2D destination = ReferenceEquals(sourceTarget, GraphicsManager.Instance.MainRenderTarget)
                    ? GraphicsManager.Instance.TempTarget1
                    : GraphicsManager.Instance.TempTarget2;
                ApplyEffect(GraphicsManager.Instance.FXAAEffect, sourceTarget, destination);
                sourceTarget = destination;
            }

            DrawFinalImageToScreen(sourceTarget, destinationTarget, applyBrightness: true);
        }

        private void ApplyEffect(Effect effect, RenderTarget2D source, RenderTarget2D destination)
        {
            GraphicsDevice.SetRenderTarget(destination);

            // Every post-processing pass covers the full destination. Clearing and
            // alpha-blending add bandwidth without changing the final image.
            EnsureEffectCache(destination.Width, destination.Height);

            if (effect == GraphicsManager.Instance.FXAAEffect)
            {
                effect.Parameters["Resolution"]?.SetValue(_cachedEffectResolution);
            }

            if (effect == GraphicsManager.Instance.FXAAEffect || effect == GraphicsManager.Instance.AlphaRGBEffect)
            {
                effect.Parameters["WorldViewProjection"]?.SetValue(_cachedEffectOrtho);
            }

            GraphicsManager.Instance.Sprite.Begin(SpriteSortMode.Immediate, BlendState.Opaque, GraphicsManager.GetQualityLinearSamplerState(), DepthStencilState.None, RasterizerState.CullNone, effect);
            GraphicsManager.Instance.Sprite.Draw(source, GraphicsDevice.Viewport.Bounds, Color.White);
            GraphicsManager.Instance.Sprite.End();
        }

        private void DrawFinalImageToScreen(RenderTarget2D sourceTarget, RenderTarget2D destination = null, bool applyBrightness = false)
        {
            GraphicsDevice.SetRenderTarget(destination);
            // Opaque presentation covers every pixel, including when render scale differs.

            // The scene is plain (non-sRGB) colour end to end; the old sRGB->linear pass for MSAA made the
            // composited image much darker.
            Effect gammaEffect = null;
            float brightness = applyBrightness ? MathHelper.Clamp(Constants.GAME_BRIGHTNESS, 0.50f, 1.80f) : 1.0f;
            Color baseTint = brightness < 0.995f ? Color.White * brightness : Color.White;

            GraphicsManager.Instance.Sprite.Begin(
                SpriteSortMode.Deferred,
                BlendState.Opaque,
                GraphicsManager.GetQualityLinearSamplerState(),
                DepthStencilState.None,
                RasterizerState.CullNone,
                gammaEffect);

            GraphicsManager.Instance.Sprite.Draw(sourceTarget, GraphicsDevice.Viewport.Bounds, baseTint);
            GraphicsManager.Instance.Sprite.End();

            if (brightness > 1.005f)
            {
                GraphicsManager.Instance.Sprite.Begin(
                    SpriteSortMode.Deferred,
                    BlendState.Additive,
                    GraphicsManager.GetQualityLinearSamplerState(),
                    DepthStencilState.None,
                    RasterizerState.CullNone,
                    gammaEffect);

                GraphicsManager.Instance.Sprite.Draw(sourceTarget, GraphicsDevice.Viewport.Bounds, Color.White * (brightness - 1.0f));
                GraphicsManager.Instance.Sprite.End();
            }
        }

        public void NotifyScreenSizeChanged()
        {
            _scaleFactor = UiScaler.Scale;
            ActiveScene?.NotifyScreenSizeChanged();
        }

        public void UpdateMobileViewSize(int width, int height)
        {
            if (width <= 0 || height <= 0)
                return;

            _mobileViewWidth = width;
            _mobileViewHeight = height;
        }

        public void OnMobileSurfaceChanged(int width, int height)
        {
            if (width <= 0 || height <= 0)
                return;

            _mobileSurfaceWidth = width;
            _mobileSurfaceHeight = height;
        }

        private void EnsureMobileDisplaySynced()
        {
            if (GraphicsDevice == null || _graphics == null)
                return;

            var adapter = GraphicsDevice.Adapter ?? GraphicsAdapter.DefaultAdapter;
            var displayMode = adapter?.CurrentDisplayMode;
            // Prefer the actual GameView/SurfaceView dimensions (_mobileViewWidth/_mobileViewHeight)
            // so non-fullscreen tablet modes (split-screen, floating window, visible taskbar) keep
            // the backbuffer and touch coordinates 1:1 with the visible window instead of full displayMode.
            int viewW = _mobileViewWidth > 0 ? _mobileViewWidth : (displayMode?.Width ?? 0);
            int viewH = _mobileViewHeight > 0 ? _mobileViewHeight : (displayMode?.Height ?? 0);
            if (viewW <= 0 || viewH <= 0)
                return;

            _mobileViewWidth = viewW;
            _mobileViewHeight = viewH;

            int bbW = GraphicsDevice.PresentationParameters.BackBufferWidth;
            int bbH = GraphicsDevice.PresentationParameters.BackBufferHeight;
            var cb = Window.ClientBounds;

            bool needsDisplayApply =
                bbW != viewW ||
                bbH != viewH ||
                cb.X != 0 ||
                cb.Y != 0 ||
                cb.Width != bbW ||
                cb.Height != bbH ||
                UiScaler.ActualSize.X != bbW ||
                UiScaler.ActualSize.Y != bbH;

            if (needsDisplayApply)
            {
                long nowMs = Environment.TickCount64;
                bool sameTargetAsLastAttempt =
                    _lastMobileApplyWidth == viewW &&
                    _lastMobileApplyHeight == viewH &&
                    _lastMobileApplyBounds == cb;

                if (sameTargetAsLastAttempt)
                {
                    // Guard against infinite per-frame ApplyChanges() thrashing on containers
                    // (e.g. HarmonyOS DroiTong / multi-window insets) where ClientBounds or
                    // BackBuffer does not converge to the requested view dimensions.
                    if (_mobileApplyRetryCount >= 2 && nowMs - _lastMobileApplyTickMs < 1500)
                    {
                        if (TouchPanel.DisplayWidth != bbW ||
                            TouchPanel.DisplayHeight != bbH ||
                            cb != _lastSyncedClientBounds)
                        {
                            TouchPanel.DisplayWidth = bbW;
                            TouchPanel.DisplayHeight = bbH;
                            _lastSyncedClientBounds = cb;
                        }
                        return;
                    }
                    _mobileApplyRetryCount++;
                }
                else
                {
                    _lastMobileApplyWidth = viewW;
                    _lastMobileApplyHeight = viewH;
                    _lastMobileApplyBounds = cb;
                    _mobileApplyRetryCount = 1;
                }

                _lastMobileApplyTickMs = nowMs;
                ApplyMobileDisplaySize(viewW, viewH);
                return;
            }

            _mobileApplyRetryCount = 0;

            if (TouchPanel.DisplayWidth != bbW ||
                TouchPanel.DisplayHeight != bbH ||
                cb != _lastSyncedClientBounds)
            {
                TouchPanel.DisplayWidth = bbW;
                TouchPanel.DisplayHeight = bbH;
                _lastSyncedClientBounds = cb;
            }
        }

        public void ApplyMobileDisplaySize(int width, int height)
        {
            if (width <= 0 || height <= 0)
                return;

            // On Android, MonoGame's ResetClientBounds() compares PreferredBackBufferWidth/Height
            // against the GameView size. Keep the target aligned to the actual view dimensions
            // (already passed from _view.LayoutChange / SurfaceChanged or stored in _mobileViewWidth/Height)
            // so non-fullscreen tablet windows (split-screen, floating window, taskbar) stay 1:1.
            if (OperatingSystem.IsAndroid())
            {
                if (_mobileViewWidth > 0 && _mobileViewHeight > 0 && (width <= 0 || height <= 0))
                {
                    width = _mobileViewWidth;
                    height = _mobileViewHeight;
                }
                else if (width <= 0 || height <= 0)
                {
                    var displayMode = (GraphicsDevice?.Adapter ?? GraphicsAdapter.DefaultAdapter)?.CurrentDisplayMode;
                    if (displayMode != null && displayMode.Width > 0 && displayMode.Height > 0)
                    {
                        width = displayMode.Width;
                        height = displayMode.Height;
                    }
                }
            }

            _mobileViewWidth = width;
            _mobileViewHeight = height;

            var cb = Window.ClientBounds;
            bool backBufferMatches =
                GraphicsDevice != null &&
                GraphicsDevice.PresentationParameters.BackBufferWidth == width &&
                GraphicsDevice.PresentationParameters.BackBufferHeight == height;
            bool clientBoundsMatches =
                cb.X == 0 && cb.Y == 0 && cb.Width == width && cb.Height == height;

            bool appliedChanges = false;
            if (_graphics != null && (!backBufferMatches ||
                !clientBoundsMatches ||
                _graphics.PreferredBackBufferWidth != width ||
                _graphics.PreferredBackBufferHeight != height))
            {
                try
                {
                    _graphics.PreferredBackBufferWidth = width;
                    _graphics.PreferredBackBufferHeight = height;
                    _graphics.ApplyChanges();
                    appliedChanges = true;
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "ApplyMobileDisplaySize({Width}x{Height}) ApplyChanges failed; continuing with current surface.", width, height);
                }
            }

            int actualWidth = GraphicsDevice?.PresentationParameters.BackBufferWidth ?? width;
            int actualHeight = GraphicsDevice?.PresentationParameters.BackBufferHeight ?? height;
            if (actualWidth <= 0 || actualHeight <= 0)
            {
                actualWidth = width;
                actualHeight = height;
            }

            if (GraphicsDevice != null)
            {
                GraphicsDevice.Viewport = new Viewport(0, 0, actualWidth, actualHeight);
            }

            // Always assign TouchPanel.DisplayWidth/Height so MonoGame's TouchPanelState.UpdateTouchScale()
            // recomputes _touchScale against the latest Window.ClientBounds (yielding exact 1:1 scaling).
            TouchPanel.DisplayWidth = actualWidth;
            TouchPanel.DisplayHeight = actualHeight;
            _lastSyncedClientBounds = Window.ClientBounds;

            bool uiSizeChanged =
                !UiScaler.IsConfigured ||
                UiScaler.ActualSize.X != actualWidth ||
                UiScaler.ActualSize.Y != actualHeight;

            if (uiSizeChanged || appliedChanges)
            {
                // Full-screen adaptive virtual resolution: matches any phone/tablet/foldable aspect ratio
                // (16:9, 18:9, 19.5:9, 20:9, 21:9, 4:3, foldable) with zero black bars and ~1:1 uniform scale.
                UiScaler.ConfigureAdaptive(actualWidth, actualHeight);
                Camera.Instance.AspectRatio = (float)actualWidth / actualHeight;
                GraphicsManager.Instance?.UpdateRenderScale();
                NotifyScreenSizeChanged();
            }
        }

        /// <summary>
        /// Safely releases transient GPU/CPU caches when Android/iOS reports memory pressure
        /// (e.g. OnTrimMemory / OnLowMemory inside HarmonyOS DroiTong containers).
        /// </summary>
        public void HandleMobileMemoryPressure(bool aggressive = false)
        {
            long nowMs = Environment.TickCount64;
            long prevMs = Interlocked.Read(ref _lastMobileMemoryTrimTickMs);
            if (!aggressive && nowMs - prevMs < 3000)
                return;
            Interlocked.Exchange(ref _lastMobileMemoryTrimTickMs, nowMs);

            ScheduleOnMainThread(() =>
            {
                try
                {
                    BmdPreviewRenderer.ClearCache(releaseGpuResources: true);
                    UiRenderTargetPool.Clear();
                    SoundController.Instance.TrimMemory(aggressive);
                    int releasedTexBuffers = TextureLoader.Instance.ReleaseUploadedCpuBuffers();

                    if (aggressive)
                    {
                        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: false);
                    }
                    else
                    {
                        GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, blocking: false);
                    }

                    _logger?.LogWarning(
                        "HandleMobileMemoryPressure(aggressive={Aggressive}) completed. ReleasedCpuTextureBuffers={Count}",
                        aggressive,
                        releasedTexBuffers);
                    ClientLogUploader.AddBreadcrumb($"MemoryPressure(aggressive={aggressive}) trimmed={releasedTexBuffers}");
                    ClientLogUploader.FlushSessionBlackbox(urgent: true);
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "HandleMobileMemoryPressure failed.");
                }
            }, MainThreadDispatcher.WorkPriority.High, "Mobile.MemoryPressureTrim");
        }

        /// <summary>
        /// Returns a lightweight, exception-safe snapshot of current scene/graphics state for crash reports.
        /// </summary>
        public string GetDiagnosticSummary()
        {
            try
            {
                string sceneName = ActiveScene?.GetType().Name ?? "null";
                var world = ActiveScene?.World;
                string worldInfo = world != null
                    ? $"{world.GetType().Name}(MapId={world.MapId},WorldIndex={world.WorldIndex})"
                    : "none";
                int bbW = GraphicsDevice?.PresentationParameters.BackBufferWidth ?? 0;
                int bbH = GraphicsDevice?.PresentationParameters.BackBufferHeight ?? 0;
                int invCount = Network?.GetCharacterState()?.GetInventoryItems()?.Count ?? -1;
                return $"Scene={sceneName}, World={worldInfo}, Frame={FrameIndex}, DrawPhase={_currentDrawPhase}, " +
                       $"BB={bbW}x{bbH}, View={_mobileViewWidth}x{_mobileViewHeight}, " +
                       $"RenderScale={Constants.RENDER_SCALE:F2}, HQTex={Constants.HIGH_QUALITY_TEXTURES}, " +
                       $"DynLight={Constants.ENABLE_DYNAMIC_LIGHTS}, FXAA={GraphicsManager.Instance?.IsFXAAEnabled}, " +
                       $"Inv={invCount}, ItemDb={Core.Utilities.ItemDatabase.LoadedCount}";
            }
            catch
            {
                return "unavailable";
            }
        }

        public void ApplyGraphicsConfiguration(GraphicsSettings graphics)
        {
            if (graphics == null)
            {
                return;
            }

            if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS())
            {
                var screenSize = GetActualScreenSize();
                ApplyMobileDisplaySize(screenSize.X, screenSize.Y);

                _logger?.LogDebug("Mobile graphics configured: {Width}x{Height}, Virtual={VWidth}x{VHeight}, UiScaler: {ScaleX:F4}x{ScaleY:F4}",
                    screenSize.X, screenSize.Y,
                    UiScaler.VirtualSize.X, UiScaler.VirtualSize.Y,
                    UiScaler.ScaleX, UiScaler.ScaleY);
            }
            else
            {
                int targetWidth = Math.Max(1, graphics.Width);
                int targetHeight = Math.Max(1, graphics.Height);
                var adapter = GraphicsDevice?.Adapter ?? GraphicsAdapter.DefaultAdapter;
                var displayMode = adapter?.CurrentDisplayMode;

                if (!graphics.IsFullScreen)
                {
                    if (displayMode != null && displayMode.Width > 0 && displayMode.Height > 0)
                    {
                        int maxW = Math.Max(640, displayMode.Width - 64);
                        int maxH = Math.Max(480, displayMode.Height - 96);
                        if (targetWidth > maxW || targetHeight > maxH)
                        {
                            float scale = Math.Min((float)maxW / targetWidth, (float)maxH / targetHeight);
                            targetWidth = Math.Max(640, (int)Math.Round(targetWidth * scale));
                            targetHeight = Math.Max(480, (int)Math.Round(targetHeight * scale));
                        }
                    }
                }
                else if (displayMode != null && displayMode.Width > 0 && displayMode.Height > 0)
                {
                    // In fullscreen mode, if the configured resolution isn't natively supported by the display,
                    // fall back to the monitor's native resolution so ultrawide/16:10/4:3 displays fill the screen cleanly.
                    bool modeSupported = false;
                    foreach (var mode in adapter.SupportedDisplayModes)
                    {
                        if (mode.Width == targetWidth && mode.Height == targetHeight)
                        {
                            modeSupported = true;
                            break;
                        }
                    }

                    if (!modeSupported)
                    {
                        targetWidth = displayMode.Width;
                        targetHeight = displayMode.Height;
                        graphics.Width = targetWidth;
                        graphics.Height = targetHeight;
                    }
                }

                _graphics.PreferredBackBufferWidth = targetWidth;
                _graphics.PreferredBackBufferHeight = targetHeight;
                _graphics.IsFullScreen = graphics.IsFullScreen;

                // In fullscreen mode, use borderless desktop fullscreen when matching native desktop size
                // or hardware mode switch when requesting a different resolution.
                bool matchesNativeDesktop = displayMode != null &&
                    targetWidth == displayMode.Width &&
                    targetHeight == displayMode.Height;
                _graphics.HardwareModeSwitch = graphics.IsFullScreen && !matchesNativeDesktop;

                _graphics.ApplyChanges();

                // Get actual window/backbuffer size after ApplyChanges (may differ from preferred)
                int actualWidth = GraphicsDevice.PresentationParameters.BackBufferWidth;
                int actualHeight = GraphicsDevice.PresentationParameters.BackBufferHeight;

                // Update viewport to match actual back buffer size (required for correct mouse ray casting)
                GraphicsDevice.Viewport = new Viewport(0, 0, actualWidth, actualHeight);
                TouchPanel.DisplayWidth = actualWidth;
                TouchPanel.DisplayHeight = actualHeight;

                UiScaler.ConfigureAdaptive(actualWidth, actualHeight);

                // Update camera aspect ratio after resolution change
                Camera.Instance.AspectRatio = (float)actualWidth / actualHeight;
                NotifyScreenSizeChanged();
            }

            _scaleFactor = UiScaler.Scale;
        }

        private void EnsureEffectCache(int width, int height)
        {
            var size = new Point(width, height);
            if (_effectCacheValid && size == _lastEffectTargetSize)
            {
                return;
            }

            _lastEffectTargetSize = size;
            _cachedEffectResolution = new Vector2(width, height);
            _cachedEffectOrtho = Matrix.CreateOrthographicOffCenter(
                0,
                width,
                height,
                0,
                0,
                1);
            _effectCacheValid = true;
        }

        /// <summary>
        /// Synchronously disposes <see cref="Network"/> exactly once,
        /// swallowing <see cref="ObjectDisposedException"/> which occurs,
        /// if the CancellationTokenSource inside NetworkManager was already disposed.
        /// </summary>
        private void DisposeTelemetrySafely()
        {
            var publisher = Interlocked.Exchange(ref _telemetryPublisher, null);
            if (publisher == null)
                return;

            try
            {
                publisher.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            catch (Exception telemetryDisposeException)
            {
                _logger?.LogDebug(telemetryDisposeException, "Failed disposing diagnostics telemetry publisher.");
            }
        }

        private void DisposeNetworkSafely()
        {
            if (_networkDisposed || Network == null)
                return;

            _networkDisposed = true;

            try
            {
                // Fire-and-forget async dispose to avoid deadlock on shutdown.
                // Blocking here (e.g., .GetAwaiter().GetResult()) can cause a hang if async code needs the main thread.
                _ = Network.DisposeAsync();
            }
            catch (ObjectDisposedException)
            {
                // Ignore – NetworkManager already cleaned up earlier
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Unexpected error while disposing NetworkManager.");
            }
        }

        public static void PersistConnectSettings(string host, int port)
        {
            if (string.IsNullOrWhiteSpace(host) || port <= 0 || port > 65535)
            {
                return;
            }

            var logger = AppLoggerFactory?.CreateLogger<MuGame>();
            try
            {
                Directory.CreateDirectory(ConfigDirectory ?? AppContext.BaseDirectory);

                JsonObject root = LoadLocalSettings(logger);
                if (root["MuOnlineSettings"] is not JsonObject muSettings)
                {
                    muSettings = new JsonObject();
                    root["MuOnlineSettings"] = muSettings;
                }

                muSettings["ConnectServerHost"] = host;
                muSettings["ConnectServerPort"] = port;

                var options = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(LocalSettingsPath, root.ToJsonString(options));
                logger?.LogInformation("Saved ConnectServer settings to {Path}", LocalSettingsPath);
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Failed to persist connect server settings to disk.");
            }
        }

        public static void ClearQuickLoginCredentials()
        {
            if (AppSettings?.QuickLogin != null)
            {
                AppSettings.QuickLogin.Enabled = false;
                AppSettings.QuickLogin.Username = string.Empty;
                AppSettings.QuickLogin.Password = string.Empty;
                AppSettings.QuickLogin.AutoSelectServer = false;
                AppSettings.QuickLogin.AutoSubmit = false;
            }

            var logger = AppLoggerFactory?.CreateLogger<MuGame>();
            try
            {
                Directory.CreateDirectory(ConfigDirectory ?? AppContext.BaseDirectory);
                JsonObject root = LoadLocalSettings(logger);
                if (root["MuOnlineSettings"] is not JsonObject muSettings)
                {
                    muSettings = new JsonObject();
                    root["MuOnlineSettings"] = muSettings;
                }

                muSettings["QuickLogin"] = new JsonObject
                {
                    ["Enabled"] = false,
                    ["Username"] = string.Empty,
                    ["Password"] = string.Empty,
                    ["ServerIndex"] = AppSettings?.QuickLogin?.ServerIndex ?? 0,
                    ["AutoSelectServer"] = false,
                    ["AutoSubmit"] = false
                };

                var options = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(LocalSettingsPath, root.ToJsonString(options));
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Failed to clear QuickLogin credentials.");
            }
        }

        public static void PersistQuickLoginCredentials(string username, string password)
        {
            if (string.IsNullOrWhiteSpace(username))
                return;

            if (AppSettings != null)
            {
                AppSettings.QuickLogin ??= new QuickLoginSettings();
                AppSettings.QuickLogin.Enabled = true;
                AppSettings.QuickLogin.Username = username;
                AppSettings.QuickLogin.Password = password ?? string.Empty;
                AppSettings.QuickLogin.AutoSelectServer = true;
                AppSettings.QuickLogin.AutoSubmit = false;
            }

            var logger = AppLoggerFactory?.CreateLogger<MuGame>();
            try
            {
                Directory.CreateDirectory(ConfigDirectory ?? AppContext.BaseDirectory);
                JsonObject root = LoadLocalSettings(logger);
                if (root["MuOnlineSettings"] is not JsonObject muSettings)
                {
                    muSettings = new JsonObject();
                    root["MuOnlineSettings"] = muSettings;
                }

                muSettings["QuickLogin"] = new JsonObject
                {
                    ["Enabled"] = true,
                    ["Username"] = username,
                    ["Password"] = password ?? string.Empty,
                    ["ServerIndex"] = AppSettings?.QuickLogin?.ServerIndex ?? 0,
                    ["AutoSelectServer"] = true,
                    ["AutoSubmit"] = false
                };

                var options = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(LocalSettingsPath, root.ToJsonString(options));
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Failed to persist QuickLogin credentials.");
            }
        }

        public const int MaxSavedAccounts = 5;

        public static IReadOnlyList<SavedAccountEntry> GetSavedAccounts()
        {
            if (AppSettings?.SavedAccounts == null || AppSettings.SavedAccounts.Count == 0)
                return Array.Empty<SavedAccountEntry>();

            var result = new List<SavedAccountEntry>(AppSettings.SavedAccounts.Count);
            foreach (var entry in AppSettings.SavedAccounts)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.Username))
                    continue;

                result.Add(new SavedAccountEntry
                {
                    Username = entry.Username,
                    Password = entry.Password ?? string.Empty,
                    LastUsedTicks = entry.LastUsedTicks
                });
            }

            return result;
        }

        public static void SaveLoginAccount(string username, string password)
        {
            string trimmedUser = (username ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(trimmedUser))
                return;

            string safePassword = password ?? string.Empty;
            long nowTicks = DateTime.UtcNow.Ticks;

            if (AppSettings != null)
            {
                AppSettings.SavedAccounts ??= new List<SavedAccountEntry>();
                int existingIdx = AppSettings.SavedAccounts.FindIndex(
                    a => a != null && string.Equals(a.Username, trimmedUser, StringComparison.OrdinalIgnoreCase));

                if (existingIdx >= 0)
                {
                    AppSettings.SavedAccounts[existingIdx].Username = trimmedUser;
                    AppSettings.SavedAccounts[existingIdx].Password = safePassword;
                    AppSettings.SavedAccounts[existingIdx].LastUsedTicks = nowTicks;
                }
                else
                {
                    if (AppSettings.SavedAccounts.Count >= MaxSavedAccounts)
                    {
                        int evictIdx = 0;
                        long oldestTicks = AppSettings.SavedAccounts[0]?.LastUsedTicks ?? 0;
                        for (int i = 1; i < AppSettings.SavedAccounts.Count; i++)
                        {
                            long ticks = AppSettings.SavedAccounts[i]?.LastUsedTicks ?? 0;
                            if (ticks < oldestTicks)
                            {
                                oldestTicks = ticks;
                                evictIdx = i;
                            }
                        }

                        AppSettings.SavedAccounts.RemoveAt(evictIdx);
                    }

                    AppSettings.SavedAccounts.Add(new SavedAccountEntry
                    {
                        Username = trimmedUser,
                        Password = safePassword,
                        LastUsedTicks = nowTicks
                    });
                }
            }

            PersistSavedAccountsToDisk();
        }

        public static bool RemoveSavedAccount(string username)
        {
            string trimmedUser = (username ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(trimmedUser) || AppSettings?.SavedAccounts == null)
                return false;

            int removed = AppSettings.SavedAccounts.RemoveAll(
                a => a != null && string.Equals(a.Username, trimmedUser, StringComparison.OrdinalIgnoreCase));
            if (removed <= 0)
                return false;

            PersistSavedAccountsToDisk();

            if (AppSettings.QuickLogin != null &&
                string.Equals(AppSettings.QuickLogin.Username, trimmedUser, StringComparison.OrdinalIgnoreCase))
            {
                ClearQuickLoginCredentials();
            }

            return true;
        }

        private static void InitializeSavedAccounts(ILogger logger)
        {
            if (AppSettings == null)
                return;

            var loaded = new List<SavedAccountEntry>();
            try
            {
                JsonObject root = LoadLocalSettings(logger);
                if (root["MuOnlineSettings"] is JsonObject muSettings &&
                    muSettings["SavedAccounts"] is JsonArray accountsArray)
                {
                    foreach (JsonNode node in accountsArray)
                    {
                        if (node is not JsonObject obj)
                            continue;

                        string user = (obj["Username"]?.GetValue<string>() ?? string.Empty).Trim();
                        string pass = obj["Password"]?.GetValue<string>() ?? string.Empty;
                        long lastUsed = 0;
                        if (obj["LastUsedTicks"] != null)
                        {
                            try { lastUsed = obj["LastUsedTicks"].GetValue<long>(); } catch { }
                        }

                        if (string.IsNullOrWhiteSpace(user))
                            continue;

                        if (AppSettings.MobilePublicReleaseMode &&
                            (string.Equals(user, "test0", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(user, "test1", StringComparison.OrdinalIgnoreCase)))
                        {
                            continue;
                        }

                        if (loaded.Exists(a => string.Equals(a.Username, user, StringComparison.OrdinalIgnoreCase)))
                            continue;

                        loaded.Add(new SavedAccountEntry
                        {
                            Username = user,
                            Password = pass,
                            LastUsedTicks = lastUsed
                        });

                        if (loaded.Count >= MaxSavedAccounts)
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Failed to read SavedAccounts from local settings.");
            }

            // Migrate legacy single QuickLogin account into SavedAccounts on first upgrade.
            bool migrated = false;
            if (loaded.Count == 0 &&
                AppSettings.QuickLogin is { Enabled: true } q &&
                !string.IsNullOrWhiteSpace(q.Username) &&
                !string.IsNullOrWhiteSpace(q.Password))
            {
                bool isFilteredDevAccount = AppSettings.MobilePublicReleaseMode &&
                    (string.Equals(q.Username, "test0", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(q.Username, "test1", StringComparison.OrdinalIgnoreCase));
                if (!isFilteredDevAccount)
                {
                    loaded.Add(new SavedAccountEntry
                    {
                        Username = q.Username.Trim(),
                        Password = q.Password,
                        LastUsedTicks = DateTime.UtcNow.Ticks
                    });
                    migrated = true;
                }
            }

            AppSettings.SavedAccounts = loaded;
            if (migrated)
            {
                PersistSavedAccountsToDisk();
            }
        }

        private static void PersistSavedAccountsToDisk()
        {
            var logger = AppLoggerFactory?.CreateLogger<MuGame>();
            try
            {
                Directory.CreateDirectory(ConfigDirectory ?? AppContext.BaseDirectory);
                JsonObject root = LoadLocalSettings(logger);
                if (root["MuOnlineSettings"] is not JsonObject muSettings)
                {
                    muSettings = new JsonObject();
                    root["MuOnlineSettings"] = muSettings;
                }

                var accountsArray = new JsonArray();
                if (AppSettings?.SavedAccounts != null)
                {
                    foreach (var entry in AppSettings.SavedAccounts)
                    {
                        if (entry == null || string.IsNullOrWhiteSpace(entry.Username))
                            continue;

                        accountsArray.Add(new JsonObject
                        {
                            ["Username"] = entry.Username.Trim(),
                            ["Password"] = entry.Password ?? string.Empty,
                            ["LastUsedTicks"] = entry.LastUsedTicks
                        });
                    }
                }

                muSettings["SavedAccounts"] = accountsArray;

                var options = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(LocalSettingsPath, root.ToJsonString(options));
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Failed to persist SavedAccounts.");
            }
        }

        public static void PersistUiTheme(UiThemeId theme)
        {
            if (!Enum.IsDefined(theme))
                theme = UiThemeId.Modern;

            if (AppSettings?.Ui != null)
                AppSettings.Ui.Theme = theme.ToString();

            var logger = AppLoggerFactory?.CreateLogger<MuGame>();
            try
            {
                Directory.CreateDirectory(ConfigDirectory ?? AppContext.BaseDirectory);

                JsonObject root = LoadLocalSettings(logger);
                if (root["MuOnlineSettings"] is not JsonObject muSettings)
                {
                    muSettings = new JsonObject();
                    root["MuOnlineSettings"] = muSettings;
                }

                if (muSettings["Ui"] is not JsonObject uiSettings)
                {
                    uiSettings = new JsonObject();
                    muSettings["Ui"] = uiSettings;
                }

                uiSettings["Theme"] = theme.ToString();
                var options = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(LocalSettingsPath, root.ToJsonString(options));
                logger?.LogInformation("Saved UI theme {Theme} to {Path}", theme, LocalSettingsPath);
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Failed to persist UI theme {Theme}.", theme);
            }
        }

        public static bool TryLoadQuickSlotAssignments(
            string characterName,
            out int activeSkillSlot,
            out ushort?[] skillSlots,
            out (byte Group, int Id)?[] potionSlots)
        {
            activeSkillSlot = 3;
            skillSlots = new ushort?[13];
            // Keep reading legacy three-slot files while allowing Season6's five item slots.
            potionSlots = new (byte Group, int Id)?[5];

            string key = NormalizeQuickSlotCharacterKey(characterName);
            if (key == null)
            {
                return false;
            }

            var logger = AppLoggerFactory?.CreateLogger<MuGame>();
            try
            {
                JsonObject root = LoadLocalSettings(logger);
                if (root["MuOnlineSettings"] is not JsonObject muSettings ||
                    muSettings["Ui"] is not JsonObject uiSettings ||
                    uiSettings["QuickSlots"] is not JsonObject quickSlots ||
                    quickSlots[key] is not JsonObject characterSlots)
                {
                    return false;
                }

                if (characterSlots["ActiveSkillSlot"] is JsonValue activeValue &&
                    activeValue.TryGetValue(out int loadedActive))
                {
                    activeSkillSlot = loadedActive;
                }

                if (characterSlots["Skills"] is JsonArray skillsArray)
                {
                    for (int i = 0; i < Math.Min(skillSlots.Length, skillsArray.Count); i++)
                    {
                        if (skillsArray[i] is JsonValue skillValue &&
                            skillValue.TryGetValue(out ushort skillId))
                        {
                            skillSlots[i] = skillId;
                        }
                    }
                }

                if (characterSlots["Potions"] is JsonArray potionsArray)
                {
                    for (int i = 0; i < Math.Min(potionSlots.Length, potionsArray.Count); i++)
                    {
                        if (potionsArray[i] is not JsonObject potionObject)
                            continue;

                        if (potionObject["Group"] is JsonValue groupValue &&
                            potionObject["Id"] is JsonValue idValue &&
                            groupValue.TryGetValue(out byte group) &&
                            idValue.TryGetValue(out int id))
                        {
                            potionSlots[i] = (group, id);
                        }
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Failed to load quick slot assignments for character {CharacterName}.", characterName);
                return false;
            }
        }

        public static void PersistQuickSlotAssignments(
            string characterName,
            int activeSkillSlot,
            IReadOnlyList<ushort?> skillSlots,
            IReadOnlyList<(byte Group, int Id)?> potionSlots)
        {
            string key = NormalizeQuickSlotCharacterKey(characterName);
            if (key == null)
            {
                return;
            }

            var logger = AppLoggerFactory?.CreateLogger<MuGame>();
            try
            {
                Directory.CreateDirectory(ConfigDirectory ?? AppContext.BaseDirectory);

                JsonObject root = LoadLocalSettings(logger);
                if (root["MuOnlineSettings"] is not JsonObject muSettings)
                {
                    muSettings = new JsonObject();
                    root["MuOnlineSettings"] = muSettings;
                }

                if (muSettings["Ui"] is not JsonObject uiSettings)
                {
                    uiSettings = new JsonObject();
                    muSettings["Ui"] = uiSettings;
                }

                if (uiSettings["QuickSlots"] is not JsonObject quickSlots)
                {
                    quickSlots = new JsonObject();
                    uiSettings["QuickSlots"] = quickSlots;
                }

                var skillsArray = new JsonArray();
                for (int i = 0; i < skillSlots.Count; i++)
                {
                    skillsArray.Add(skillSlots[i].HasValue ? JsonValue.Create(skillSlots[i]!.Value) : null);
                }

                var potionsArray = new JsonArray();
                for (int i = 0; i < potionSlots.Count; i++)
                {
                    var potion = potionSlots[i];
                    if (!potion.HasValue)
                    {
                        potionsArray.Add(null);
                        continue;
                    }

                    potionsArray.Add(new JsonObject
                    {
                        ["Group"] = potion.Value.Group,
                        ["Id"] = potion.Value.Id
                    });
                }

                quickSlots[key] = new JsonObject
                {
                    ["CharacterName"] = characterName.Trim(),
                    ["ActiveSkillSlot"] = activeSkillSlot,
                    ["Skills"] = skillsArray,
                    ["Potions"] = potionsArray
                };

                var options = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(LocalSettingsPath, root.ToJsonString(options));
                logger?.LogInformation("Saved quick slot assignments for {CharacterName} to {Path}", characterName, LocalSettingsPath);
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Failed to persist quick slot assignments for character {CharacterName}.", characterName);
            }
        }

        public static void PersistGraphicsPreset(GraphicsQualityPreset preset)
        {
            var logger = AppLoggerFactory?.CreateLogger<MuGame>();
            try
            {
                Directory.CreateDirectory(ConfigDirectory ?? AppContext.BaseDirectory);

                JsonObject root = LoadLocalSettings(logger);
                if (root["MuOnlineSettings"] is not JsonObject muSettings)
                {
                    muSettings = new JsonObject();
                    root["MuOnlineSettings"] = muSettings;
                }

                if (muSettings["Graphics"] is not JsonObject graphics)
                {
                    graphics = new JsonObject();
                    muSettings["Graphics"] = graphics;
                }

                graphics["QualityPreset"] = preset.ToString();

                var options = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(LocalSettingsPath, root.ToJsonString(options));
                logger?.LogInformation("Saved graphics preset to {Path}", LocalSettingsPath);
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Failed to persist graphics preset to disk.");
            }
        }

        public static void PersistDisplaySettings(int width, int height, bool isFullScreen)
        {
            var logger = AppLoggerFactory?.CreateLogger<MuGame>();
            try
            {
                Directory.CreateDirectory(ConfigDirectory ?? AppContext.BaseDirectory);

                JsonObject root = LoadLocalSettings(logger);
                if (root["MuOnlineSettings"] is not JsonObject muSettings)
                {
                    muSettings = new JsonObject();
                    root["MuOnlineSettings"] = muSettings;
                }

                if (muSettings["Graphics"] is not JsonObject graphics)
                {
                    graphics = new JsonObject();
                    muSettings["Graphics"] = graphics;
                }

                graphics["Width"] = width;
                graphics["Height"] = height;
                graphics["IsFullScreen"] = isFullScreen;

                var options = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(LocalSettingsPath, root.ToJsonString(options));
                logger?.LogInformation("Saved display settings to {Path}", LocalSettingsPath);
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Failed to persist display settings to disk.");
            }
        }

        public static void PersistGraphicsPerformanceCaps(int dynamicLightFps, int animationFps)
        {
            int clampedDynamicLightFps = Constants.ClampPerformanceFps(dynamicLightFps);
            int clampedAnimationFps = Constants.ClampPerformanceFps(animationFps);

            var logger = AppLoggerFactory?.CreateLogger<MuGame>();
            try
            {
                Directory.CreateDirectory(ConfigDirectory ?? AppContext.BaseDirectory);

                JsonObject root = LoadLocalSettings(logger);
                if (root["MuOnlineSettings"] is not JsonObject muSettings)
                {
                    muSettings = new JsonObject();
                    root["MuOnlineSettings"] = muSettings;
                }

                if (muSettings["Graphics"] is not JsonObject graphics)
                {
                    graphics = new JsonObject();
                    muSettings["Graphics"] = graphics;
                }

                graphics["DynamicLightUpdateFps"] = clampedDynamicLightFps;
                graphics["AnimationUpdateFps"] = clampedAnimationFps;

                var options = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(LocalSettingsPath, root.ToJsonString(options));
                logger?.LogInformation("Saved graphics performance caps to {Path}", LocalSettingsPath);
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Failed to persist graphics performance caps to disk.");
            }
        }

        /// <summary>Writes a section under MuOnlineSettings in the local settings file (replacing it).</summary>
        internal static void PersistSettingsSection(string name, JsonObject values)
        {
            var logger = AppLoggerFactory?.CreateLogger<MuGame>();
            Directory.CreateDirectory(ConfigDirectory ?? AppContext.BaseDirectory);
            JsonObject root = LoadLocalSettings(logger);
            if (root["MuOnlineSettings"] is not JsonObject muSettings)
            {
                muSettings = new JsonObject();
                root["MuOnlineSettings"] = muSettings;
            }
            muSettings[name] = values;
            File.WriteAllText(LocalSettingsPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }

        /// <summary>A section under MuOnlineSettings in the local settings file, or null.</summary>
        internal static JsonObject ReadSettingsSection(string name)
        {
            JsonObject root = LoadLocalSettings(AppLoggerFactory?.CreateLogger<MuGame>());
            return (root["MuOnlineSettings"] as JsonObject)?[name]?.DeepClone() as JsonObject;
        }

        public static void PersistRemasteredTextures(bool enabled) =>
            PersistGraphicsValue("RemasteredTextures", enabled);

        private static void PersistGraphicsValue(string name, bool value)
        {
            var logger = AppLoggerFactory?.CreateLogger<MuGame>();
            try
            {
                Directory.CreateDirectory(ConfigDirectory ?? AppContext.BaseDirectory);
                JsonObject root = LoadLocalSettings(logger);
                if (root["MuOnlineSettings"] is not JsonObject muSettings)
                {
                    muSettings = new JsonObject();
                    root["MuOnlineSettings"] = muSettings;
                }
                if (muSettings["Graphics"] is not JsonObject graphics)
                {
                    graphics = new JsonObject();
                    muSettings["Graphics"] = graphics;
                }
                graphics[name] = value;
                File.WriteAllText(LocalSettingsPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Failed to save graphics setting {Name}", name);
            }
        }

        public static void PersistMonsterShadowMode(bool forceMonsterMeshShadows)
        {
            var logger = AppLoggerFactory?.CreateLogger<MuGame>();
            try
            {
                Directory.CreateDirectory(ConfigDirectory ?? AppContext.BaseDirectory);

                JsonObject root = LoadLocalSettings(logger);
                if (root["MuOnlineSettings"] is not JsonObject muSettings)
                {
                    muSettings = new JsonObject();
                    root["MuOnlineSettings"] = muSettings;
                }

                if (muSettings["Graphics"] is not JsonObject graphics)
                {
                    graphics = new JsonObject();
                    muSettings["Graphics"] = graphics;
                }

                graphics["ForceMonsterMeshShadows"] = forceMonsterMeshShadows;

                var options = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(LocalSettingsPath, root.ToJsonString(options));
                logger?.LogInformation("Saved monster shadow mode to {Path}", LocalSettingsPath);
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Failed to persist monster shadow mode to disk.");
            }
        }

        private static JsonObject LoadLocalSettings(ILogger logger)
        {
            if (!File.Exists(LocalSettingsPath))
            {
                return new JsonObject();
            }

            try
            {
                var text = File.ReadAllText(LocalSettingsPath);
                return JsonNode.Parse(text) as JsonObject ?? new JsonObject();
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Failed to read existing local settings; recreating file.");
                return new JsonObject();
            }
        }

        private static string NormalizeQuickSlotCharacterKey(string characterName)
        {
            string trimmed = characterName?.Trim();
            if (string.IsNullOrWhiteSpace(trimmed) || trimmed == "???")
            {
                return null;
            }

            return trimmed.ToUpperInvariant();
        }

        /// <summary>
        /// Handles the Game.Exiting event to ensure proper cleanup and process termination.
        /// </summary>
        private void OnGameExiting(object sender, EventArgs e)
        {
            // Dispose the game instance and all resources
            DisposeInstance();
            // Force process exit to avoid lingering background process
            Environment.Exit(0);
        }
    }
}
