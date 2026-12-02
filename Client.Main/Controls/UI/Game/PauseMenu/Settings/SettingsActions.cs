using System;
using System.Collections.Generic;
using Client.Main.Controllers;
using Client.Main.Graphics;
using Client.Main.Scenes;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Game.PauseMenu.Settings
{
    /// <summary>Engine side effects of the settings window (graphics device, audio, persisted settings).</summary>
    internal static class SettingsActions
    {
        private static readonly ILogger Logger = MuGame.AppLoggerFactory?.CreateLogger("Settings");

        public static List<Point> SupportedResolutions(bool fullscreen)
        {
            var adapter = GraphicsManager.Instance?.GraphicsDevice?.Adapter ?? GraphicsAdapter.DefaultAdapter;
            var current = adapter.CurrentDisplayMode;
            var result = new List<Point>();

            // Support 16:9, 16:10, 21:9, 4:3, and the monitor's own native resolution for full-screen adaptation.
            var candidates = new List<Point>
            {
                new(1280, 720),
                new(1280, 800),
                new(1440, 900),
                new(1600, 900),
                new(1680, 1050),
                new(1920, 1080),
                new(1920, 1200),
                new(2560, 1080),
                new(2560, 1440),
                new(2560, 1600),
                new(3440, 1440),
                new(3840, 2160)
            };

            var native = new Point(current.Width, current.Height);
            if (native.X >= 800 && native.Y >= 600 && !candidates.Contains(native))
                candidates.Add(native);

            candidates.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));

            foreach (var candidate in candidates)
            {
                bool supported;
                if (!fullscreen)
                {
                    supported = candidate.X <= current.Width && candidate.Y <= current.Height;
                }
                else
                {
                    supported = false;
                    foreach (var mode in adapter.SupportedDisplayModes)
                    {
                        if (mode.Width == candidate.X && mode.Height == candidate.Y)
                        {
                            supported = true;
                            break;
                        }
                    }
                }

                if (supported && !result.Contains(candidate))
                    result.Add(candidate);
            }

            if (result.Count == 0 && native.X > 0 && native.Y > 0)
                result.Add(native);

            return result;
        }

        public static void SetResolution(int width, int height)
        {
            var settings = MuGame.AppSettings?.Graphics;
            if (settings == null)
                return;

            settings.Width = width;
            settings.Height = height;
            MuGame.ScheduleOnMainThread(() =>
            {
                MuGame.Instance.ApplyGraphicsConfiguration(settings);
                GraphicsManager.Instance.UpdateRenderScale();
            });
            MuGame.PersistDisplaySettings(width, height, settings.IsFullScreen);
        }

        public static void SetFullscreen(bool enabled)
        {
            var settings = MuGame.AppSettings?.Graphics;
            if (settings == null)
                return;

            settings.IsFullScreen = enabled;
            MuGame.ScheduleOnMainThread(() =>
            {
                MuGame.Instance.ApplyGraphicsConfiguration(settings);
                GraphicsManager.Instance.UpdateRenderScale();
            });
            MuGame.PersistDisplaySettings(settings.Width, settings.Height, enabled);
        }

        public static void SetRenderScale(float scale)
        {
            float clamped = MathHelper.Clamp(scale, 0.3f, 3.0f);
            if (Math.Abs(Constants.RENDER_SCALE - clamped) < 0.0001f)
                return;

            Constants.RENDER_SCALE = clamped;
            GraphicsManager.Instance.UpdateRenderScale();
        }

        public static void ApplyQualityPreset(GraphicsQualityPreset preset)
        {
            // Reapplying the same preset needlessly resets the graphics device and can present a black frame.
            if (GraphicsQualityManager.UserPreset == preset)
                return;

            MuGame.ScheduleOnMainThread(() =>
            {
                var adapter = GraphicsManager.Instance?.GraphicsDevice?.Adapter ?? GraphicsAdapter.DefaultAdapter;
                GraphicsQualityManager.ApplyPreset(preset, adapter, Logger);
                if (Constants.DRAW_GRASS)
                    (MuGame.Instance?.ActiveScene as BaseScene)?.World?.Terrain?.ReloadGrassIfNeeded();
                OnShadowSettingChanged();
                MuGame.Instance?.ApplyGraphicsOptions();
                GraphicsManager.Instance?.UpdateRenderScale();
                SettingsPersistence.Save();
            });

            if (MuGame.AppSettings?.Graphics != null)
                MuGame.AppSettings.Graphics.QualityPreset = preset.ToString();
            MuGame.PersistGraphicsPreset(preset);
        }

        /// <summary>
        /// Switches the remastered world textures at once: the affected textures are loaded again, the terrain and
        /// every model take the new ones, and the old GPU textures are released a frame later.
        /// </summary>
        public static void SetRemasteredTextures(bool enabled)
        {
            if (Constants.REMASTERED_TEXTURES == enabled)
                return;
            Constants.REMASTERED_TEXTURES = enabled;
            if (MuGame.AppSettings?.Graphics is { } graphics)
                graphics.RemasteredTextures = enabled;
            MuGame.PersistRemasteredTextures(enabled);

            _ = System.Threading.Tasks.Task.Run(async () =>
            {
                var replaced = await Client.Main.Content.TextureLoader.Instance.ReloadRemasteredAsync();
                MuGame.ScheduleOnMainThread(() =>
                {
                    var world = (MuGame.Instance?.ActiveScene as BaseScene)?.World;
                    if (world != null)
                    {
                        world.Terrain?.RefreshTextures();
                        foreach (var obj in world.Objects.GetSnapshotArray())
                            (obj as Client.Main.Objects.ModelObject)?.RefreshTextures();
                    }

                    // Released only after everything has switched to the new textures.
                    MuGame.ScheduleOnMainThread(() =>
                    {
                        foreach (var texture in replaced)
                            texture?.Dispose();
                    });
                });
            });
        }

        public static void SetVSync(bool enabled)
        {
            Constants.DISABLE_VSYNC = !enabled;
            if (enabled)
                Constants.UNLIMITED_FPS = false;
            MuGame.ScheduleOnMainThread(() => MuGame.Instance?.ApplyGraphicsOptions());
        }

        public static void SetUnlimitedFps(bool enabled)
        {
            Constants.UNLIMITED_FPS = enabled;
            if (enabled)
                Constants.DISABLE_VSYNC = true;
            MuGame.ScheduleOnMainThread(() => MuGame.Instance?.ApplyGraphicsOptions());
        }

        public static void SetGrass(bool enabled)
        {
            Constants.DRAW_GRASS = enabled;
            if (enabled)
                (MuGame.Instance?.ActiveScene as BaseScene)?.World?.Terrain?.ReloadGrassIfNeeded();
        }

        public static void OnShadowSettingChanged()
        {
            // Force the shadow map renderer to recreate render targets with the new settings.
            GraphicsManager.Instance?.ShadowMapRenderer?.EnsureRenderTarget();
        }

        public static void ApplyBackgroundMusicSetting(bool enabled)
        {
            if (!enabled)
            {
                SoundController.Instance.StopBackgroundMusic();
                return;
            }

            var music = (MuGame.Instance?.ActiveScene as BaseScene)?.World?.BackgroundMusicPath;
            if (!string.IsNullOrEmpty(music))
            {
                SoundController.Instance.PlayBackgroundMusic(music);
                SoundController.Instance.ApplyBackgroundMusicVolume();
            }
        }

        public static void ApplyDebugPanelSetting()
        {
            if (MuGame.Instance?.ActiveScene is BaseScene scene && scene.DebugPanel != null)
            {
                scene.DebugPanel.Visible = Constants.SHOW_DEBUG_PANEL;
                if (Constants.SHOW_DEBUG_PANEL)
                    scene.DebugPanel.BringToFront();
            }
        }

        public static void ResetAllSettings(Action rebuild)
        {
            bool wasRemastered = Constants.REMASTERED_TEXTURES;
            Constants.ResetToDefaults();
            Helpers.OverheadNameplateRenderer.ShowMonsterOverheadBars = false;
            Objects.DroppedItemObject.ShowGroundItemNames = false;
            UiThemeManager.SetTheme(UiThemeId.Modern);

            if (MuGame.AppSettings?.Graphics is { } graphics)
            {
                if (!(OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()))
                {
                    graphics.Width = 1280;
                    graphics.Height = 720;
                    graphics.IsFullScreen = false;
                    MuGame.PersistDisplaySettings(1280, 720, false);
                }

                graphics.ForceMonsterMeshShadows = false;
                MuGame.PersistMonsterShadowMode(false);
                graphics.DynamicLightUpdateFps = Constants.DEFAULT_DYNAMIC_LIGHT_UPDATE_FPS;
                graphics.AnimationUpdateFps = Constants.DEFAULT_ANIMATION_UPDATE_FPS;
                MuGame.PersistGraphicsPerformanceCaps(Constants.DEFAULT_DYNAMIC_LIGHT_UPDATE_FPS, Constants.DEFAULT_ANIMATION_UPDATE_FPS);
                graphics.QualityPreset = GraphicsQualityPreset.Auto.ToString();
                MuGame.PersistGraphicsPreset(GraphicsQualityPreset.Auto);
                graphics.RemasteredTextures = true;
                MuGame.PersistRemasteredTextures(true);
            }

            if (!wasRemastered)
            {
                Constants.REMASTERED_TEXTURES = false;
                SetRemasteredTextures(true);
            }

            DynamicBufferPool.SetEnabled(Constants.ENABLE_DYNAMIC_BUFFER_POOL);
            ApplyBackgroundMusicSetting(Constants.BACKGROUND_MUSIC);
            SoundController.Instance.ApplyBackgroundMusicVolume();
            SoundController.Instance.ApplySoundEffectsVolume();
            ApplyDebugPanelSetting();

            MuGame.ScheduleOnMainThread(() =>
            {
                var adapter = GraphicsManager.Instance?.GraphicsDevice?.Adapter ?? GraphicsAdapter.DefaultAdapter;
                GraphicsQualityManager.ApplyPreset(GraphicsQualityPreset.Auto, adapter, Logger);
                SettingsPersistence.SanitizeMobileGraphicsSettings();

                if (MuGame.AppSettings?.Graphics is { } g && !(OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()))
                    MuGame.Instance?.ApplyGraphicsConfiguration(g);

                if (Constants.DRAW_GRASS)
                    (MuGame.Instance?.ActiveScene as BaseScene)?.World?.Terrain?.ReloadGrassIfNeeded();

                OnShadowSettingChanged();
                MuGame.Instance?.ApplyGraphicsOptions();
                GraphicsManager.Instance?.UpdateRenderScale();
                SettingsPersistence.Save();
                rebuild?.Invoke();
            });
        }
    }
}
