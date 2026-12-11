using System;
using System.Reflection;
using Client.Main.Configuration;
using Client.Main.Controllers;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Graphics
{
    public enum GraphicsQualityPreset
    {
        Auto,
        Low,
        Medium,
        High,
        Ultra
    }

    public readonly struct GraphicsAdapterInfo
    {
        public string Description { get; }
        public string DeviceName { get; }
        public int? VendorId { get; }
        public int? DeviceId { get; }
        public bool IsIntegrated { get; }
        public bool IsDiscrete { get; }
        public bool IsSoftware { get; }

        public GraphicsAdapterInfo(
            string description,
            string deviceName,
            int? vendorId,
            int? deviceId,
            bool isIntegrated,
            bool isDiscrete,
            bool isSoftware)
        {
            Description = description ?? string.Empty;
            DeviceName = deviceName ?? string.Empty;
            VendorId = vendorId;
            DeviceId = deviceId;
            IsIntegrated = isIntegrated;
            IsDiscrete = isDiscrete;
            IsSoftware = isSoftware;
        }

        public override string ToString()
        {
            string vendor = VendorId.HasValue ? $"0x{VendorId.Value:X4}" : "unknown";
            return $"{Description} ({DeviceName}) Vendor={vendor}, Integrated={IsIntegrated}, Discrete={IsDiscrete}, Software={IsSoftware}";
        }
    }

    public readonly struct MobileDeviceHardwareInfo
    {
        public long TotalRamMb { get; }
        public int CpuCores { get; }
        public string Model { get; }
        public string Hardware { get; }
        public string SocModel { get; }
        public int ScreenWidth { get; }
        public int ScreenHeight { get; }

        public MobileDeviceHardwareInfo(
            long totalRamMb,
            int cpuCores,
            string model,
            string hardware,
            string socModel,
            int screenWidth,
            int screenHeight)
        {
            TotalRamMb = totalRamMb;
            CpuCores = cpuCores;
            Model = model ?? string.Empty;
            Hardware = hardware ?? string.Empty;
            SocModel = socModel ?? string.Empty;
            ScreenWidth = screenWidth;
            ScreenHeight = screenHeight;
        }

        public bool IsPopulated => TotalRamMb > 0 || CpuCores > 0 || !string.IsNullOrEmpty(Model);

        public override string ToString()
            => $"{Model} (RAM={TotalRamMb}MB, Cores={CpuCores}, HW={Hardware}, SoC={SocModel}, Screen={ScreenWidth}x{ScreenHeight})";
    }

    public static class GraphicsQualityManager
    {
        private static bool _enableLowGpuModels;

        public static GraphicsQualityPreset UserPreset { get; private set; } = GraphicsQualityPreset.Auto;
        public static GraphicsQualityPreset ActivePreset { get; private set; } = GraphicsQualityPreset.High;
        public static GraphicsAdapterInfo LastAdapterInfo { get; private set; } = new GraphicsAdapterInfo(string.Empty, string.Empty, null, null, false, false, false);
        public static MobileDeviceHardwareInfo MobileHardware { get; private set; }
        public static GraphicsQualityPreset AutoResolvedMobilePreset { get; private set; } = GraphicsQualityPreset.Medium;

        public static void SetMobileDeviceHardwareInfo(MobileDeviceHardwareInfo info)
        {
            MobileHardware = info;
            AutoResolvedMobilePreset = ClassifyMobileHardware(info);
        }

        public static string GetMobileAutoTierLabel() => AutoResolvedMobilePreset switch
        {
            GraphicsQualityPreset.Low => "低(流畅省电)",
            GraphicsQualityPreset.High => "高(高清旗舰)",
            _ => "中(均衡流畅)"
        };

        public static GraphicsQualityPreset ParsePreset(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return GraphicsQualityPreset.Auto;

            if (Enum.TryParse(value, true, out GraphicsQualityPreset preset))
                return preset;

            return GraphicsQualityPreset.Auto;
        }

        public static void ApplyFromSettings(GraphicsSettings settings, GraphicsAdapter adapter, ILogger logger)
        {
            _enableLowGpuModels = settings?.EnableLowGpuModels == true;
            var preset = ParsePreset(settings?.QualityPreset);
            ApplyPreset(preset, adapter, logger);
            if ((OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()) && preset == GraphicsQualityPreset.Auto)
            {
                // Auto-select sensible default FPS cap per hardware tier (user-saved cap overrides in SettingsPersistence.Restore).
                Constants.MOBILE_TARGET_FPS = ActivePreset == GraphicsQualityPreset.Low ? 30 : 60;
            }
        }

        public static void ApplyPreset(GraphicsQualityPreset preset, GraphicsAdapter adapter, ILogger logger)
        {
            UserPreset = preset;
            var resolved = ResolvePreset(preset, adapter);
            ActivePreset = resolved;
            ApplyProfile(resolved, adapter);

            if (logger != null)
            {
                if (preset == GraphicsQualityPreset.Auto)
                {
                    if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS())
                    {
                        logger.LogInformation("Graphics preset: {UserPreset} -> {ResolvedPreset}. MobileHW: {MobileHW}",
                            preset, resolved, MobileHardware.IsPopulated ? MobileHardware.ToString() : "unreported");
                    }
                    else
                    {
                        logger.LogInformation("Graphics preset: {UserPreset} -> {ResolvedPreset}. Adapter: {Adapter}",
                            preset, resolved, LastAdapterInfo.ToString());
                    }
                }
                else
                {
                    logger.LogInformation("Graphics preset: {UserPreset} applied.", preset);
                }
            }
        }

        private static GraphicsQualityPreset ResolvePreset(GraphicsQualityPreset preset, GraphicsAdapter adapter)
        {
            if (preset != GraphicsQualityPreset.Auto)
                return preset;

            if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS())
            {
                AutoResolvedMobilePreset = ClassifyMobileHardware(MobileHardware);
                return AutoResolvedMobilePreset;
            }

            LastAdapterInfo = GetAdapterInfo(adapter);

            if (LastAdapterInfo.IsSoftware || LastAdapterInfo.IsIntegrated)
                return GraphicsQualityPreset.Medium;

            if (LastAdapterInfo.IsDiscrete)
                return GraphicsQualityPreset.High;

            // Unknown adapters default to Medium for safety.
            return GraphicsQualityPreset.Medium;
        }

        private static GraphicsQualityPreset ClassifyMobileHardware(MobileDeviceHardwareInfo hw)
        {
            long ramMb = hw.TotalRamMb;
            int cores = hw.CpuCores > 0 ? hw.CpuCores : Environment.ProcessorCount;
            string chip = $"{hw.SocModel} {hw.Hardware} {hw.Model}".ToLowerInvariant();

            if (!hw.IsPopulated && ramMb <= 0)
            {
                // Best-effort fallback if host activity didn't populate hardware info.
                return cores <= 4 ? GraphicsQualityPreset.Low : GraphicsQualityPreset.Medium;
            }

            // Tier 1 (Low): <= 4.5 GB RAM, <= 4 cores, or known entry-level SoC.
            if ((ramMb > 0 && ramMb <= 4608) || cores <= 4 || IsBudgetMobileChip(chip))
                return GraphicsQualityPreset.Low;

            // Tier 3 (High): >= 9 GB RAM + >= 8 cores AND flagship SoC (or >= 11 GB RAM + >= 8 cores).
            if (cores >= 8 && ramMb >= 9216 && (IsFlagshipMobileChip(chip) || ramMb >= 11264))
                return GraphicsQualityPreset.High;

            // Tier 2 (Medium): mainstream 6-8 GB mid-range phones.
            return GraphicsQualityPreset.Medium;
        }

        private static bool IsBudgetMobileChip(string chip)
        {
            if (string.IsNullOrEmpty(chip))
                return false;
            return chip.Contains("mt673") || chip.Contains("mt675") || chip.Contains("mt676") ||
                   chip.Contains("helio g") || chip.Contains("helio p") || chip.Contains("helio a") ||
                   chip.Contains("sdm4") || chip.Contains("sm4") || chip.Contains("sm61") ||
                   chip.Contains("sdm66") || chip.Contains("sc98") || chip.Contains("t606") ||
                   chip.Contains("t610") || chip.Contains("t612") || chip.Contains("t616") ||
                   chip.Contains("exynos 7") || chip.Contains("exynos 850") ||
                   chip.Contains("kirin 65") || chip.Contains("kirin 710");
        }

        private static bool IsFlagshipMobileChip(string chip)
        {
            if (string.IsNullOrEmpty(chip))
                return false;
            return chip.Contains("sm8") || chip.Contains("sdm8") ||
                   chip.Contains("kalama") || chip.Contains("pineapple") || chip.Contains("sun") ||
                   chip.Contains("taro") || chip.Contains("lahaina") || chip.Contains("kona") ||
                   chip.Contains("mt698") || chip.Contains("mt699") || chip.Contains("mt689") ||
                   chip.Contains("dimensity 9") || chip.Contains("dimensity 83") || chip.Contains("dimensity 84") ||
                   chip.Contains("kirin 900") || chip.Contains("kirin 901") || chip.Contains("kirin 902") ||
                   chip.Contains("tensor") || chip.Contains("exynos 22") || chip.Contains("exynos 24") || chip.Contains("exynos 25");
        }

        private static bool CanEnableLowGpuModels(GraphicsAdapter adapter)
        {
#if WINDOWS_DX && !NATIVE_BACKEND
            if (!_enableLowGpuModels || MuGame.Instance?.GraphicsDevice?.GraphicsProfile != GraphicsProfile.HiDef)
                return false;
            adapter ??= MuGame.Instance.GraphicsDevice.Adapter;
            return adapter != null && !GetAdapterInfo(adapter).IsSoftware;
#else
            return false;
#endif
        }

        private static void ApplyProfile(GraphicsQualityPreset preset, GraphicsAdapter adapter)
        {
            switch (preset)
            {
                case GraphicsQualityPreset.Low:
                    Constants.RENDER_SCALE = 0.75f;
                    Constants.MSAA_SAMPLES = 0;
                    GraphicsManager.Instance.IsFXAAEnabled = false;
                    Constants.ENABLE_DYNAMIC_LIGHTS = false;
                    Constants.ENABLE_DYNAMIC_LIGHTING_SHADER = CanEnableLowGpuModels(adapter);
                    Constants.ENABLE_TERRAIN_GPU_LIGHTING = false;
                    Constants.OPTIMIZE_FOR_INTEGRATED_GPU = true;
                    Constants.HIGH_QUALITY_TEXTURES = false;
                    Constants.DRAW_GRASS = false;
                    GroundShadowMask.Enabled = false;
                    // Keep ItemMaterial enabled even on Low preset so +3..+15 upgrade colours and luster remain visible
                    Constants.ENABLE_ITEM_MATERIAL_SHADER = true;
                    Constants.ENABLE_MONSTER_MATERIAL_SHADER = false;
                    Constants.ENABLE_WEAPON_TRAIL = false;
                    Constants.ENABLE_WORLD_BLOOM = false;
                    Constants.ENABLE_MAP_COLOR_GRADE = false;
                    Constants.ENABLE_HEIGHT_FOG = false;
                    Constants.WORLD_BLOOM_INTENSITY = 0.45f;
                    Constants.WORLD_SHARPEN_STRENGTH = 0f;
                    Constants.ENABLE_SSAO = false;
                    Constants.ApplyShadowQualityPreset(Constants.ShadowQuality.Off);
                    break;

                case GraphicsQualityPreset.Medium:
                    Constants.RENDER_SCALE = 0.95f;
                    Constants.MSAA_SAMPLES = 0;
                    GraphicsManager.Instance.IsFXAAEnabled = true;
                    Constants.ENABLE_DYNAMIC_LIGHTS = true;
                    Constants.ENABLE_DYNAMIC_LIGHTING_SHADER = true;
                    Constants.ENABLE_TERRAIN_GPU_LIGHTING = false;
                    Constants.OPTIMIZE_FOR_INTEGRATED_GPU = true;
                    Constants.HIGH_QUALITY_TEXTURES = true;
                    Constants.DRAW_GRASS = false;
                    GroundShadowMask.Enabled = false;
                    Constants.ENABLE_ITEM_MATERIAL_SHADER = true;
                    Constants.ENABLE_MONSTER_MATERIAL_SHADER = true;
                    Constants.ENABLE_WEAPON_TRAIL = true;
                    Constants.ENABLE_WORLD_BLOOM = true;
                    Constants.ENABLE_MAP_COLOR_GRADE = true;
                    Constants.ENABLE_HEIGHT_FOG = true;
                    Constants.WORLD_BLOOM_INTENSITY = 0.50f;
                    Constants.WORLD_SHARPEN_STRENGTH = 0.25f;
                    Constants.ENABLE_SSAO = false;
                    Constants.ApplyShadowQualityPreset(Constants.ShadowQuality.Off);
                    break;

                case GraphicsQualityPreset.Ultra:
                    Constants.RENDER_SCALE = 1.0f;
                    Constants.MSAA_SAMPLES = 4;
                    GraphicsManager.Instance.IsFXAAEnabled = false;
                    Constants.ENABLE_DYNAMIC_LIGHTS = true;
                    Constants.ENABLE_DYNAMIC_LIGHTING_SHADER = true;
                    Constants.ENABLE_TERRAIN_GPU_LIGHTING = true;
                    Constants.OPTIMIZE_FOR_INTEGRATED_GPU = false;
                    Constants.HIGH_QUALITY_TEXTURES = true;
                    Constants.DRAW_GRASS = true;
                    GroundShadowMask.Enabled = true;
                    Constants.ENABLE_ITEM_MATERIAL_SHADER = true;
                    Constants.ENABLE_MONSTER_MATERIAL_SHADER = true;
                    Constants.ENABLE_WEAPON_TRAIL = true;
                    Constants.ENABLE_WORLD_BLOOM = true;
                    Constants.ENABLE_MAP_COLOR_GRADE = true;
                    Constants.ENABLE_HEIGHT_FOG = true;
                    Constants.WORLD_BLOOM_INTENSITY = 0.60f;
                    Constants.WORLD_SHARPEN_STRENGTH = 0.35f;
                    Constants.ENABLE_SSAO = true;
                    Constants.SSAO_STRENGTH = 1.0f;
                    Constants.RIM_LIGHT_STRENGTH = 0.6f;
                    Constants.ApplyShadowQualityPreset(Constants.ShadowQuality.High);
                    break;

                case GraphicsQualityPreset.High:
                default:
                    Constants.RENDER_SCALE = 1.0f;
                    Constants.MSAA_SAMPLES = 0;
                    GraphicsManager.Instance.IsFXAAEnabled = true;
                    Constants.ENABLE_DYNAMIC_LIGHTS = true;
                    Constants.ENABLE_DYNAMIC_LIGHTING_SHADER = true;
                    Constants.ENABLE_TERRAIN_GPU_LIGHTING = true;
                    Constants.OPTIMIZE_FOR_INTEGRATED_GPU = false;
                    Constants.HIGH_QUALITY_TEXTURES = true;
                    Constants.DRAW_GRASS = true;
                    GroundShadowMask.Enabled = true;
                    Constants.ENABLE_ITEM_MATERIAL_SHADER = true;
                    Constants.ENABLE_MONSTER_MATERIAL_SHADER = true;
                    Constants.ENABLE_WEAPON_TRAIL = true;
                    Constants.ENABLE_WORLD_BLOOM = true;
                    Constants.ENABLE_MAP_COLOR_GRADE = true;
                    Constants.ENABLE_HEIGHT_FOG = true;
                    Constants.WORLD_BLOOM_INTENSITY = 0.55f;
                    Constants.WORLD_SHARPEN_STRENGTH = 0.30f;
                    Constants.ENABLE_SSAO = false;
                    Constants.RIM_LIGHT_STRENGTH = 0.5f;
                    Constants.ApplyShadowQualityPreset(Constants.ShadowQuality.Medium);
                    break;
            }

            // Keep terrain GPU lighting consistent with shader usage.
            if (!Constants.ENABLE_DYNAMIC_LIGHTING_SHADER)
            {
                Constants.ENABLE_TERRAIN_GPU_LIGHTING = false;
            }

            // On mobile OpenGL ES, strictly guard against desktop-only multi-sampler/MSAA/shadow passes
            // while unlocking safe crispness: mipmaps + 8x anisotropic filtering (Medium+), higher render
            // scales (0.65 / 0.85 / 0.95 / 1.00), single-pass FXAA (High/Ultra), and wider view distance.
            if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS())
            {
                Constants.RENDER_SCALE = preset switch
                {
                    GraphicsQualityPreset.Low => 0.65f,
                    GraphicsQualityPreset.Medium => 0.80f,
                    GraphicsQualityPreset.High => 0.92f,
                    _ => 1.0f
                };
                Constants.HIGH_QUALITY_TEXTURES = preset != GraphicsQualityPreset.Low;
                Constants.DRAW_GRASS = preset is GraphicsQualityPreset.High or GraphicsQualityPreset.Ultra;
                GraphicsManager.Instance.IsFXAAEnabled = preset is GraphicsQualityPreset.High or GraphicsQualityPreset.Ultra;
                Constants.ENABLE_DYNAMIC_LIGHTS = preset != GraphicsQualityPreset.Low;
                Constants.ENABLE_WEAPON_TRAIL = preset != GraphicsQualityPreset.Low;
                Constants.ANIMATION_UPDATE_FPS = preset switch
                {
                    GraphicsQualityPreset.Low => 18,
                    GraphicsQualityPreset.Medium => 24,
                    GraphicsQualityPreset.High => 30,
                    _ => 35
                };
                Constants.DYNAMIC_LIGHT_UPDATE_FPS = preset switch
                {
                    GraphicsQualityPreset.Low => 15,
                    GraphicsQualityPreset.Medium => 20,
                    GraphicsQualityPreset.High => 24,
                    _ => 28
                };
                Constants.MAX_GROUND_DROPS_RENDERED = preset switch
                {
                    GraphicsQualityPreset.Low => 24,
                    GraphicsQualityPreset.Medium => 48,
                    GraphicsQualityPreset.High => 80,
                    _ => 120
                };
                Constants.OPTIMIZE_FOR_INTEGRATED_GPU = true;
                Constants.ENABLE_FAST_MATERIAL_SHADERS = true;
                Constants.ENABLE_TERRAIN_GPU_LIGHTING = false;
                Constants.MSAA_SAMPLES = 0;
                Constants.ENABLE_SSAO = false;
                Constants.ENABLE_WORLD_BLOOM = false;
                Constants.ENABLE_SHADOW_MAPPING = false;
                GroundShadowMask.Enabled = false;
                Constants.DYNAMIC_LIGHT_VERTEX_DISTANCE = preset switch
                {
                    GraphicsQualityPreset.Low => 900f,
                    GraphicsQualityPreset.Medium => 1200f,
                    GraphicsQualityPreset.High => 1450f,
                    _ => 1800f
                };
                Constants.DISTANCE_FOG_START = preset switch
                {
                    GraphicsQualityPreset.Low => 2000f,
                    GraphicsQualityPreset.Medium => 2200f,
                    GraphicsQualityPreset.High => 2350f,
                    _ => 2550f
                };
                Constants.DISTANCE_FOG_END = preset switch
                {
                    GraphicsQualityPreset.Low => 2750f,
                    GraphicsQualityPreset.Medium => 2950f,
                    GraphicsQualityPreset.High => 3150f,
                    _ => 3350f
                };
            }
        }

        private static GraphicsAdapterInfo GetAdapterInfo(GraphicsAdapter adapter)
        {
            string description = adapter?.Description ?? string.Empty;
            string deviceName = TryGetAdapterString(adapter, "DeviceName");

            int? vendorId = TryGetAdapterInt(adapter, "VendorId");
            int? deviceId = TryGetAdapterInt(adapter, "DeviceId");

            string name = $"{description} {deviceName}".ToLowerInvariant();

            bool isSoftware = name.Contains("microsoft basic render") ||
                              name.Contains("swiftshader") ||
                              vendorId == 0x1414;

            bool isIntel = vendorId == 0x8086 || name.Contains("intel");
            bool isNvidia = vendorId == 0x10DE || name.Contains("nvidia") || name.Contains("geforce");
            bool isAmd = vendorId == 0x1002 || vendorId == 0x1022 || name.Contains("amd") || name.Contains("radeon");

            bool isAmdIntegrated = isAmd &&
                                   (name.Contains("apu") ||
                                    name.Contains("ryzen") ||
                                    name.Contains("athlon") ||
                                    name.Contains("radeon(tm) graphics") ||
                                    name.Contains("vega") ||
                                    name.Contains("embedded"));

            bool isIntegrated = isIntel ||
                                isAmdIntegrated ||
                                name.Contains("uhd") ||
                                name.Contains("iris") ||
                                name.Contains("xe graphics") ||
                                name.Contains("integrated");

            bool isDiscrete = isNvidia || (isAmd && !isAmdIntegrated);

            return new GraphicsAdapterInfo(description, deviceName, vendorId, deviceId, isIntegrated, isDiscrete, isSoftware);
        }

        private static int? TryGetAdapterInt(GraphicsAdapter adapter, string propertyName)
        {
            if (adapter == null)
                return null;

            try
            {
                var prop = adapter.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
                if (prop == null || prop.PropertyType != typeof(int))
                    return null;

                return (int)prop.GetValue(adapter);
            }
            catch
            {
                return null;
            }
        }

        private static string TryGetAdapterString(GraphicsAdapter adapter, string propertyName)
        {
            if (adapter == null)
                return string.Empty;

            try
            {
                var prop = adapter.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
                if (prop == null || prop.PropertyType != typeof(string))
                    return string.Empty;

                return (string)prop.GetValue(adapter) ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }
    }
}
