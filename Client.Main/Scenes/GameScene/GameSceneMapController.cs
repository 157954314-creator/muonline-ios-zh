using Client.Main.Controls.UI.Loading;
using System;
using System.Threading.Tasks;
using System.Diagnostics.CodeAnalysis;
using Client.Main.Controllers;
using Client.Main.Controls;
using Client.Main.Core.Utilities;
using Client.Main.Controls.UI;
using Client.Main.Controls.UI.Game;
using Client.Main.Controls.UI.Game.Hud;
using Client.Main.Controls.UI.Game.Map;
using Client.Main.Models;
using Client.Main.Objects;
using Client.Main.Objects.Effects;
using Client.Main.Objects.Player;
using Client.Main.Worlds;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;

namespace Client.Main.Scenes
{
    internal sealed class GameSceneMapController
    {
        private readonly GameScene _scene;
        private readonly GameControl _hud;
        private readonly LoadingScreenView _loadingView;
        private readonly ChatLogWindow _chatLog;
        private readonly ChatInputBoxControl _chatInput;
        private readonly MapListControl _mapListControl;
        private readonly DebugPanel _debugPanel;
        private readonly CursorControl _cursor;
        private readonly GameSceneScopeImportController _scopeImportController;
        private readonly ILogger _logger;

        private LoadingScreenControl _loadingScreen;
        private bool _isChangingWorld;
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
        private Type _queuedWorldType;
        private MapNameControl _currentMapNameControl;

        public GameSceneMapController(
            GameScene scene,
            GameControl hud,
            LoadingScreenView loadingView,
            ChatLogWindow chatLog,
            ChatInputBoxControl chatInput,
            MapListControl mapListControl,
            DebugPanel debugPanel,
            CursorControl cursor,
            GameSceneScopeImportController scopeImportController,
            ILogger logger,
            LoadingScreenControl loadingScreen = null)
        {
            _scene = scene;
            _hud = hud;
            _loadingView = loadingView;
            _chatLog = chatLog;
            _chatInput = chatInput;
            _mapListControl = mapListControl;
            _debugPanel = debugPanel;
            _cursor = cursor;
            _scopeImportController = scopeImportController;
            _logger = logger;
            _loadingScreen = loadingScreen;
        }

        public bool IsChangingWorld => _isChangingWorld;
        public LoadingScreenControl LoadingScreen => _loadingScreen;
        public string LastError { get; private set; }

        public void EnsureLoadingScreen(string message = "Loading Game...")
        {
            if (_loadingScreen == null)
            {
                _loadingScreen = new LoadingScreenControl { Visible = true, Message = message };
                _scene.Controls.Add(_loadingScreen);
                _loadingScreen.BringToFront();
            }
            else
            {
                _loadingScreen.Visible = true;
                _loadingScreen.Message = message;
                _loadingScreen.BringToFront();
            }
        }

        public void DisposeLoadingScreen()
        {
            if (_loadingScreen != null)
            {
                _scene.Controls.Remove(_loadingScreen);
                _loadingScreen.Dispose();
                _loadingScreen = null;
            }
        }

        public void UpdateLoadProgress(string message, float progress)
        {
            void ApplyProgress()
            {
                if (_loadingScreen == null)
                    return;

                _loadingScreen.Message = message;
                _loadingScreen.Progress = progress;
            }

            if (MuGame.IsMainThread)
            {
                ApplyProgress();
                return;
            }

            MuGame.ScheduleOnMainThread(
                ApplyProgress,
                MainThreadDispatcher.WorkPriority.High,
                "MapChange.UpdateLoadProgress");
        }

        public void UpdateLoading(GameTime gameTime)
        {
            _loadingScreen?.Update(gameTime);
        }

        public async Task ChangeMap([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] Type worldType)
        {
            ArgumentNullException.ThrowIfNull(worldType);
            if (_isChangingWorld)
            {
                _logger?.LogWarning("Queueing overlapping map change to {WorldType}.", worldType.Name);
                _queuedWorldType = worldType;
                return;
            }

            _isChangingWorld = true;
            LastError = null;
            Client.Main.Diagnostics.ClientLogUploader.AddBreadcrumb($"ChangeMap -> {worldType.Name}");
            Client.Main.Diagnostics.ClientLogUploader.FlushSessionBlackbox(urgent: true);
            MuGame.BeginFastLoading();
            WorldControl previousWorld = _scene.World;
            WorldControl nextWorld = null;
            bool mapChangeSucceeded = false;

            try
            {
                if (!MuGame.IsMainThread)
                {
                    await MuGame.YieldToNextFrameAsync(
                        $"MapChange.{worldType.Name}.Begin",
                        MainThreadDispatcher.WorkPriority.Critical);
                }

                // The old world keeps updating until the new one is shown; hide it under the loading
                // overlay so it stops updating/culling every loading frame and suppresses area audio.
                if (previousWorld != null)
                {
                    previousWorld.AudioSuppressed = true;
                    previousWorld.Visible = false;
                }
                SoundController.Instance.StopAllManagedLoops();
                SoundController.Instance.StopAmbientSound();

                _scopeImportController?.ClearObjectTracking();
                EnsureLoadingScreen("Loading world...");
                _loadingScreen.Progress = 0.05f;
                _loadingView?.SetDestination(worldType);
                _ = LoadingScreenView.PreloadAsync(_loadingView?.Art);
                _hud.Visible = false;

                _scene.Hero.Hidden = true;
                _scene.Hero.Reset();

                nextWorld = (WorldControl)Activator.CreateInstance(worldType);
                nextWorld.Visible = false;
                nextWorld.AudioSuppressed = true;
                if (nextWorld is WalkableWorldControl walkable)
                    walkable.Walker = _scene.Hero;

                // Warm the destination audio cache while the world is still initializing.
                string nextMusic = nextWorld.BackgroundMusicPath;
                if (string.IsNullOrEmpty(nextMusic) && nextWorld.HasWorldInfo)
                    nextMusic = WorldAudioDatabase.GetMusic(nextWorld.MapId);
                if (!string.IsNullOrEmpty(nextMusic))
                    SoundController.Instance.PreloadBackgroundMusic(nextMusic);

                string nextAmbient = nextWorld.AmbientSoundPath;
                if (string.IsNullOrEmpty(nextAmbient) && nextWorld.HasWorldInfo)
                    nextAmbient = WorldAudioDatabase.GetAmbient(nextWorld.MapId);
                if (!string.IsNullOrEmpty(nextAmbient))
                    SoundController.Instance.PreloadSound(nextAmbient);

                // Attach the shell so initialization can resolve Scene and GraphicsDevice, but
                // keep it hidden and leave Scene.World on the old world until warm-up completes.
                _scene.Controls.Add(nextWorld);
                _loadingScreen.Progress = 0.1f;

                // Yield once so the loading screen paints immediately before heavy world initialization.
                await MuGame.YieldToNextFrameAsync(
                    $"MapChange.{worldType.Name}.InitializeWorld",
                    MainThreadDispatcher.WorkPriority.Critical);

                // On mobile devices (Android/iOS), holding two full 3D worlds in RAM + GPU memory
                // simultaneously during map changes (especially entering Devias with snow meshes)
                // can trigger the OS Low Memory Killer. Since the loading screen now covers the
                // viewport, release the previous world before initializing the destination world.
                // On PC (Windows/Desktop), keep previousWorld alive until nextWorld is ready so
                // any load failure cleanly rolls back instead of bricking the loading screen.
                if (previousWorld != null && (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()))
                {
                    previousWorld.Objects.Remove(_scene.Hero);
                    _scene.Hero.World = null;
                    _scene.SetWorldInternal(null);
                    _scene.Controls.Remove(previousWorld);
                    try
                    {
                        previousWorld.Dispose();
                    }
                    catch (Exception disposeEx)
                    {
                        _logger?.LogWarning(disposeEx, "GameScene.ChangeMap: Error disposing previous world early.");
                    }
                    previousWorld = null;
                    try
                    {
                        Client.Main.Controls.UI.Game.Inventory.BmdPreviewRenderer.ClearCache(releaseGpuResources: true);
                        Client.Main.Graphics.UiRenderTargetPool.Clear();
                        SoundController.Instance.TrimInactiveMusicCaches();
                        Client.Main.Content.TextureLoader.Instance.ReleaseUploadedCpuBuffers();
                    }
                    catch (Exception trimEx)
                    {
                        _logger?.LogDebug(trimEx, "GameScene.ChangeMap: Mobile memory trim warning.");
                    }
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, blocking: false);
                }

                _logger?.LogDebug("GameScene.ChangeMap<{World}>: Initializing hidden world...", worldType.Name);
                UpdateLoadProgress("Loading map terrain...", 0.25f);
                int initTimeoutMs = (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()) ? 35000 : 20000;
                var initTask = nextWorld.Initialize();
                if (await Task.WhenAny(initTask, Task.Delay(initTimeoutMs)) != initTask)
                {
                    _logger?.LogWarning("GameScene.ChangeMap<{World}>: nextWorld.Initialize timed out after {TimeoutMs}ms; continuing.", worldType.Name, initTimeoutMs);
                }
                else
                {
                    await initTask;
                }

                if (!MuGame.IsMainThread)
                {
                    await MuGame.YieldToNextFrameAsync(
                        $"MapChange.{worldType.Name}.AttachHiddenWorld",
                        MainThreadDispatcher.WorkPriority.Critical);
                }

                // Make imports target the hidden replacement world and align the camera with the
                // destination tile immediately so initial terrain LOD & visibility prewarm match arrival.
                previousWorld?.Objects.Remove(_scene.Hero);
                _scene.Hero.World = nextWorld;
                _scene.Hero.SnapToTerrainHeight(updateCamera: true);
                if (!nextWorld.Objects.Contains(_scene.Hero))
                    nextWorld.Objects.Add(_scene.Hero);
                _scene.SetWorldInternal(nextWorld);
                MapNameControl.PreloadMapArt(nextWorld.MapId);

                // The local PlayerObject survives map changes, therefore the server does not have
                // to resend slot 8. Explicitly restore the helper from the current equipment state
                // and reset its world-local spawn/interpolation state for the destination map.
                UpdateLoadProgress("Restoring companion...", 0.45f);
                var helperTask = _scene.Hero.RestoreEquippedHelperAfterWorldChangeAsync();
                if (await Task.WhenAny(helperTask, Task.Delay(4000)) != helperTask)
                {
                    _logger?.LogWarning("GameScene.ChangeMap<{World}>: RestoreEquippedHelperAfterWorldChangeAsync timed out after 4s; continuing.", worldType.Name);
                }
                else
                {
                    await helperTask;
                }

                if (!MuGame.IsMainThread)
                {
                    await MuGame.YieldToNextFrameAsync(
                        $"MapChange.{worldType.Name}.AfterHelper",
                        MainThreadDispatcher.WorkPriority.Critical);
                }

                if (nextWorld.Terrain?.Status == GameControlStatus.Error)
                {
                    throw new InvalidOperationException(
                        $"Destination terrain failed to load for {worldType.Name} (WorldIndex={nextWorld.WorldIndex}).");
                }

                if (nextWorld.Status != GameControlStatus.Ready)
                {
                    _logger?.LogWarning(
                        "GameScene.ChangeMap: World not ready after Initialize (Status: {Status}); forcing ready state.",
                        nextWorld.Status);
                    nextWorld.ForceReadyAfterTimeout();
                }

                if (nextWorld.Status == GameControlStatus.Ready)
                {
                    _loadingScreen.Progress = 0.55f;
                    await (_scopeImportController?.ImportPendingRemotePlayersAsync() ?? Task.CompletedTask);
                    await (_scopeImportController?.ImportPendingNpcsMonstersAsync() ?? Task.CompletedTask);
                    await (_scopeImportController?.ImportPendingDroppedItemsAsync() ?? Task.CompletedTask);
                }

                if (!MuGame.IsMainThread)
                {
                    await MuGame.YieldToNextFrameAsync(
                        $"MapChange.{worldType.Name}.PrepareResources",
                        MainThreadDispatcher.WorkPriority.Critical);
                }

                UpdateLoadProgress("Preparing render resources...", 0.72f);
                nextWorld.PrepareInitialVisibilitySnapshot();
                var prewarmTask = nextWorld.PrepareInitialRenderResourcesAsync(
                    $"MapChange.{worldType.Name}.PrewarmModel");
                if (await Task.WhenAny(prewarmTask, Task.Delay(5000)) != prewarmTask)
                {
                    _logger?.LogWarning("GameScene.ChangeMap<{World}>: PrepareInitialRenderResourcesAsync timed out after 5s; continuing.", worldType.Name);
                }
                else
                {
                    await prewarmTask;
                }

                if (!MuGame.IsMainThread)
                {
                    await MuGame.YieldToNextFrameAsync(
                        $"MapChange.{worldType.Name}.HeroPrewarm",
                        MainThreadDispatcher.WorkPriority.Critical);
                }

                _scene.Hero.PrepareRenderResourcesForFirstFrame();

                UpdateLoadProgress("Activating map...", 0.85f);
                bool activated = false;
                void ActivateWorld()
                {
                    if (activated)
                        return;
                    activated = true;
                    // Re-sample the destination terrain at the exact activation point. This
                    // also updates the camera target before the first visible gameplay frame.
                    _scene.Hero.SnapToTerrainHeight();
                    nextWorld.PrepareInitialVisibilitySnapshot();
                    nextWorld.Visible = true;
                    nextWorld.AudioSuppressed = false;
                    nextWorld.ApplyWorldAudio();
                    _scene.Hero.Hidden = false;
                    CharacterSpawnEffect.Start(_scene.Hero);
                }

                var activateTask = _scene.QueueWorldActivationAfterLoadingFrame(
                    ActivateWorld,
                    $"MapChange.{worldType.Name}.Activate",
                    cleanupLoadingUi: false);
                if (await Task.WhenAny(activateTask, Task.Delay(3000)) != activateTask)
                {
                    _logger?.LogWarning("GameScene.ChangeMap<{World}>: World activation timed out after 3s; activating directly.", worldType.Name);
                    if (!MuGame.IsMainThread)
                    {
                        await MuGame.YieldToNextFrameAsync(
                            $"MapChange.{worldType.Name}.ForceActivate",
                            MainThreadDispatcher.WorkPriority.Critical);
                    }
                    _scene.ClearPendingWorldActivation();
                    ActivateWorld();
                }
                else
                {
                    await activateTask;
                }

                if (!MuGame.IsMainThread)
                {
                    await MuGame.YieldToNextFrameAsync(
                        $"MapChange.{worldType.Name}.Finalize",
                        MainThreadDispatcher.WorkPriority.Critical);
                }

                if (previousWorld != null)
                {
                    _scene.Controls.Remove(previousWorld);
                    previousWorld.Dispose();
                    previousWorld = null;
                    _logger?.LogDebug("GameScene.ChangeMap: Disposed previous world.");
                }

                _loadingScreen.Progress = 1f;
                mapChangeSucceeded = true;

                nextWorld.PrepareInitialVisibilitySnapshot();
                _scene.ScheduleMapNameUpdateNextFrame($"MapChange.{worldType.Name}.UpdateMapName");
                _ = _scene.RefreshMiniMapAsync();
                MuGame.ResetFramePerformanceWindow($"world {nextWorld.WorldIndex} ready");
                _logger?.LogDebug("GameScene.ChangeMap<{World}>: ChangeMap completed.", worldType.Name);
            }
            catch (Exception ex)
            {
                LastError = $"{worldType.Name}: {ex.GetType().Name}: {ex.Message}";
                _logger?.LogError(ex, "GameScene.ChangeMap<{World}> failed.", worldType.Name);
                try
                {
                    string logPath = System.IO.Path.Combine(AppContext.BaseDirectory, "map_change_error.log");
                    System.IO.File.AppendAllText(
                        logPath,
                        $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] ChangeMap<{worldType.Name}> failed: {ex}{Environment.NewLine}{Environment.NewLine}");
                }
                catch { }

                if (!MuGame.IsMainThread)
                {
                    await MuGame.YieldToNextFrameAsync(
                        $"MapChange.{worldType.Name}.Rollback",
                        MainThreadDispatcher.WorkPriority.Critical);
                }

                if (previousWorld != null)
                {
                    // The previous world is still alive, so a complete rollback is safe even
                    // when the replacement had already been published for one loading frame.
                    if (nextWorld != null && !ReferenceEquals(nextWorld, previousWorld))
                    {
                        nextWorld.Objects.Remove(_scene.Hero);
                        _scene.Controls.Remove(nextWorld);
                        nextWorld.Dispose();
                        nextWorld = null;
                    }

                    _scene.SetWorldInternal(previousWorld);
                    if (previousWorld is WalkableWorldControl previousWalkable)
                        previousWalkable.Walker = _scene.Hero;

                    _scene.Hero.World = previousWorld;
                    _scene.Hero.SnapToTerrainHeight();
                    if (!previousWorld.Objects.Contains(_scene.Hero))
                        previousWorld.Objects.Add(_scene.Hero);

                    previousWorld.Visible = true;
                    previousWorld.AudioSuppressed = false;
                    previousWorld.ApplyWorldAudio();
                    _chatLog?.AddMessage("System", $"切换地图失败 ({worldType.Name}): {ex.Message}", MessageType.Error);
                }
                else if (nextWorld != null)
                {
                    // The old world was already disposed. Keep the initialized replacement
                    // attached instead of leaving the scene without a valid WorldControl.
                    _scene.SetWorldInternal(nextWorld);
                    if (nextWorld.Status != GameControlStatus.Ready &&
                        nextWorld.Terrain?.Status != GameControlStatus.Error)
                    {
                        nextWorld.ForceReadyAfterTimeout();
                    }
                    nextWorld.Visible = true;
                }

                _scene.Hero.Hidden = false;
                throw;
            }
            finally
            {
                if (!MuGame.IsMainThread)
                {
                    await MuGame.YieldToNextFrameAsync(
                        $"MapChange.{worldType.Name}.Cleanup",
                        MainThreadDispatcher.WorkPriority.Critical);
                }

                DisposeLoadingScreen();
                if (_loadingView != null)
                    _loadingView.Visible = false;
                _scene.ClearPendingWorldActivation();
                _hud.Visible = true;
                _isChangingWorld = false;
                MuGame.EndFastLoading();

                if (mapChangeSucceeded)
                {
                    // Notify the server only after the loading overlay is gone and the first
                    // live world frame has been presented, so monsters never attack while loading.
                    _ = NotifyServerReadyAfterFirstFrameAsync(worldType.Name);
                }

                if (_queuedWorldType != null && _queuedWorldType != worldType)
                {
                    var queued = _queuedWorldType;
                    _queuedWorldType = null;
                    _ = ChangeMap(queued);
                }
                else
                {
                    _queuedWorldType = null;
                }
            }
        }

        private static async Task NotifyServerReadyAfterFirstFrameAsync(string worldName)
        {
            await MuGame.YieldToNextFrameAsync(
                $"MapChange.{worldName}.ClientReady",
                MainThreadDispatcher.WorkPriority.Critical);
            if (MuGame.Network != null)
                await MuGame.Network.SendClientReadyAfterMapChangeAsync();
        }

        public void UpdateMapName()
        {
            if (string.IsNullOrEmpty(_scene.World?.Name))
                return;

            if (_currentMapNameControl == null)
            {
                _currentMapNameControl = new MapNameControl();
                _scene.Controls.Add(_currentMapNameControl);
            }

            _currentMapNameControl.ShowMapName(_scene.World.MapId, _scene.World.Name);
            _currentMapNameControl.BringToFront();
            _chatLog?.BringToFront();
            _chatInput?.BringToFront();
            _mapListControl?.BringToFront();
            _debugPanel?.BringToFront();
            _cursor?.BringToFront();
        }
    }
}
