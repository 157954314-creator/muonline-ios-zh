using System;
using System.Collections.Generic;
using System.Globalization;
using Client.Main.Controllers;
using Client.Main.Graphics;
using Client.Main.Scenes;
using Microsoft.Xna.Framework;

namespace Client.Main.Controls.UI.Game.PauseMenu.Settings
{
    /// <summary>
    /// Categories and options of the settings window. To add an option, append a SettingToggle / SettingSlider /
    /// SettingChoice to the category builder; side effects that touch the engine belong in <see cref="SettingsActions"/>.
    /// </summary>
    internal static class SettingsCatalog
    {
        private static readonly int[] MsaaSampleChoices = { 0, 2, 4, 8 };
        private static readonly int[] MobileFpsCapChoices = { 30, 45, 60, 0 };
        private static readonly int[] GroundDropCapChoices = { 16, 24, 48, 80, 120, 0 };
        private static bool IsMobile => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

        /// <summary>Every option of every category, with its "Category/Label" key.</summary>
        public static IEnumerable<(string Key, SettingOption Option)> AllOptions()
        {
            foreach (var category in Create(() => { }))
            {
                if (category.Icon == "advanced")
                    continue;   // debug views: never restored
                foreach (var option in category.Build())
                    if (option is not SettingHeader && option.Persist)
                        yield return ($"{category.Name}/{option.Label}", option);
            }
        }

        public static List<SettingsCategory> Create(Action rebuild) => new()
        {
            new SettingsCategory { Name = "显示", Icon = "display", Subtitle = "分辨率、窗口模式与帧率", Build = () => BuildDisplay(rebuild) },
            new SettingsCategory { Name = "画质", Icon = "graphics", Subtitle = "整体画质、贴图与阴影", Build = BuildGraphics },
            new SettingsCategory { Name = "光照", Icon = "lighting", Subtitle = "太阳光、动态光源与材质着色器", Build = BuildLighting },
            new SettingsCategory { Name = "音频", Icon = "audio", Subtitle = "背景音乐与游戏音效", Build = BuildAudio },
            new SettingsCategory { Name = "界面", Icon = "interface", Subtitle = "界面风格、镜头与信息面板", Build = BuildInterface },
            new SettingsCategory { Name = "性能", Icon = "performance", Subtitle = "刷新率与低配硬件优化", Build = BuildPerformance },
            new SettingsCategory { Name = "高级", Icon = "advanced", Subtitle = "开发者与调试视图", Build = BuildAdvanced },
        };

        // --- Categories ---------------------------------------------------------------------------------

        private static List<SettingOption> BuildDisplay(Action rebuild)
        {
            var list = new List<SettingOption> { new SettingHeader { Label = "屏幕" } };

            var settings = MuGame.AppSettings?.Graphics;
            if (!IsMobile && settings != null)
            {
                var resolutions = SettingsActions.SupportedResolutions(settings.IsFullScreen);
                var labels = resolutions.ConvertAll(r => $"{r.X} x {r.Y}");
                list.Add(new SettingChoice
                {
                    Label = "分辨率",
                    Persist = false,
                    Description = "窗口或全屏分辨率，已支持 16:9 / 16:10 / 21:9 等全比例自适应满屏。",
                    Choices = labels,
                    GetIndex = () => resolutions.FindIndex(r => r.X == settings.Width && r.Y == settings.Height),
                    SetIndex = i => SettingsActions.SetResolution(resolutions[i].X, resolutions[i].Y)
                });
                list.Add(new SettingToggle
                {
                    Label = "全屏模式",
                    Persist = false,
                    Description = "以独占全屏而非窗口模式运行游戏。",
                    Get = () => settings.IsFullScreen,
                    Set = value =>
                    {
                        SettingsActions.SetFullscreen(value);
                        rebuild(); // fullscreen limits the resolution list to adapter modes
                    }
                });
            }

            float[] scales = IsMobile
                ? new[] { 0.5f, 0.6f, 0.75f, 0.85f, 1f }
                : new[] { 0.375f, 0.5f, 0.6f, 0.75f, 0.9f, 1f, 1.25f, 1.5f, 2f, 3f };
            list.Add(new SettingChoice
            {
                Label = "渲染比例",
                Description = IsMobile
                    ? "内部 3D 渲染分辨率（手机端建议 60%~85%，过高会增加发热与显存占用）。"
                    : "内部 3D 渲染分辨率。低于 100% 更流畅，高于 100% 超采样更锐利。",
                Choices = Array.ConvertAll(scales, s => (s * 100f).ToString("0.#", CultureInfo.InvariantCulture) + "%"),
                GetIndex = () => Array.FindIndex(scales, s => MathF.Abs(Constants.RENDER_SCALE - s) < 0.01f),
                SetIndex = i => SettingsActions.SetRenderScale(scales[i])
            });

            list.Add(new SettingSlider
            {
                Label = "游戏亮度",
                Description = "整体画面亮度调节（50%~180%，默认 100%），觉得地图太暗时可适当调高。",
                Min = 50f,
                Max = 180f,
                Step = 5f,
                Get = () => Constants.GAME_BRIGHTNESS * 100f,
                Set = v => Constants.GAME_BRIGHTNESS = MathHelper.Clamp(v, 50f, 180f) / 100f
            });

            if (IsMobile)
            {
                list.Add(new SettingHeader { Label = "帧率与省电" });
                list.Add(new SettingChoice
                {
                    Label = "帧率上限",
                    Description = "限制手机最高帧率：高刷屏建议 60 FPS（省电不降频），低配或易发热机型可选 30 / 45 FPS。",
                    Choices = new[] { "30 FPS (省电)", "45 FPS (均衡)", "60 FPS (流畅)", "不限 (跟随屏幕)" },
                    GetIndex = () =>
                    {
                        int idx = Array.IndexOf(MobileFpsCapChoices, Constants.MOBILE_TARGET_FPS);
                        return idx >= 0 ? idx : 2;
                    },
                    SetIndex = i => Constants.MOBILE_TARGET_FPS = MobileFpsCapChoices[Math.Clamp(i, 0, MobileFpsCapChoices.Length - 1)]
                });
            }
            else
            {
                list.Add(new SettingHeader { Label = "帧率" });
                list.Add(new SettingToggle
                {
                    Label = "垂直同步",
                    Description = "与显示器刷新率同步，消除画面撕裂。",
                    Get = () => !Constants.DISABLE_VSYNC,
                    Set = SettingsActions.SetVSync
                });
                list.Add(new SettingToggle
                {
                    Label = "无上限帧率",
                    Description = "尽可能以最高帧率渲染（将关闭垂直同步）。",
                    Get = () => Constants.UNLIMITED_FPS,
                    Set = SettingsActions.SetUnlimitedFps
                });
            }
            return list;
        }

        private static List<SettingOption> BuildGraphics()
        {
            GraphicsQualityPreset[] presets = { GraphicsQualityPreset.Auto, GraphicsQualityPreset.Low, GraphicsQualityPreset.Medium, GraphicsQualityPreset.High, GraphicsQualityPreset.Ultra };
            Constants.ShadowQuality[] shadows =
            {
                Constants.ShadowQuality.Off, Constants.ShadowQuality.Low, Constants.ShadowQuality.Medium,
                Constants.ShadowQuality.High, Constants.ShadowQuality.Ultra
            };

            var list = new List<SettingOption>
            {
                new SettingHeader { Label = "画面质量" },
                new SettingChoice
                {
                    Label = "画质预设",
                    Persist = false,
                    Description = IsMobile
                        ? $"自动按手机内存/芯片匹配三档（当前匹配：{GraphicsQualityManager.GetMobileAutoTierLabel()}）；也可手动切换低/中/高/极致。"
                        : "低(流畅) / 中(FXAA+调色+高度雾) / 高(+实时阴影+草丛) / 极致(MSAA 4x+SSAO+高阴影+锐化)。",
                    Choices = IsMobile
                        ? new[] { "自动", "低(流畅)", "中(均衡)", "高(高清)", "极致" }
                        : new[] { "自动", "低", "中", "高", "极致" },
                    GetIndex = () => Array.IndexOf(presets, GraphicsQualityManager.UserPreset),
                    SetIndex = i => SettingsActions.ApplyQualityPreset(presets[i])
                },
                new SettingToggle
                {
                    Label = "高清贴图",
                    Description = "启用全分辨率 Mipmap 与 8x 各向异性过滤，显著消除地面与盔甲锯齿闪烁。",
                    Get = () => Constants.HIGH_QUALITY_TEXTURES,
                    Set = v => Constants.HIGH_QUALITY_TEXTURES = v
                }
            };

            // Remastered live texture reload, MSAA FBOs, Bloom/SSAO, and HalfSingle shadow maps can freeze or
            // OOM mobile OpenGL ES drivers; expose them on desktop only so mobile players never hang.
            if (!IsMobile)
            {
                list.Add(new SettingToggle
                {
                    Label = "重制贴图",
                    Persist = false,
                    Description = "为建筑、墙面、地面和水体启用高精重制贴图；关闭则显示原版贴图。",
                    Get = () => Constants.REMASTERED_TEXTURES,
                    Set = SettingsActions.SetRemasteredTextures
                });
            }

            list.Add(new SettingToggle
            {
                Label = "抗锯齿 (FXAA)",
                Description = "使用快速后处理滤镜平滑锯齿边缘。",
                Get = () => GraphicsManager.Instance.IsFXAAEnabled,
                Set = v => GraphicsManager.Instance.IsFXAAEnabled = v
            });

            if (!IsMobile)
            {
                list.Add(new SettingChoice
                {
                    Label = "多重采样抗锯齿 (MSAA)",
                    Description = "硬件级模型与地形边缘平滑，比 FXAA 更锐利；4x 性价比最佳，8x 显卡开销较高。",
                    Choices = new[] { "关闭", "2x", "4x", "8x" },
                    GetIndex = () => Array.IndexOf(MsaaSampleChoices, Constants.MSAA_SAMPLES),
                    SetIndex = i => Constants.MSAA_SAMPLES = MsaaSampleChoices[Math.Clamp(i, 0, MsaaSampleChoices.Length - 1)]
                });
            }

            list.Add(new SettingToggle
            {
                Label = "地表草丛",
                Description = "在地形上绘制草丛细节。",
                Get = () => Constants.DRAW_GRASS,
                Set = SettingsActions.SetGrass
            });

            if (!IsMobile)
            {
                list.Add(new SettingToggle
                {
                    Label = "草丛阴影",
                    Description = "角色与建筑阴影同时投射到草叶上，而不仅在地面。",
                    Get = () => GroundShadowMask.Enabled,
                    Set = v => GroundShadowMask.Enabled = v,
                    IsAvailable = () => Constants.DRAW_GRASS
                });
            }

            list.Add(new SettingToggle
            {
                Label = "地表防重复纹理",
                Description = "打散地面贴图的重复平铺感。",
                Get = () => Constants.TERRAIN_ANTI_TILING,
                Set = v => Constants.TERRAIN_ANTI_TILING = v
            });
            list.Add(new SettingToggle
            {
                Label = "武器拖尾特效",
                Description = "挥动武器时显示流光拖尾。",
                Get = () => Constants.ENABLE_WEAPON_TRAIL,
                Set = v => Constants.ENABLE_WEAPON_TRAIL = v
            });
            list.Add(new SettingToggle
            {
                Label = "菜单场景特效",
                Description = "登录和选角界面的辉光、水波、薄雾、萤火与星光特效。",
                Get = () => Constants.ENABLE_MENU_SCENE_EFFECTS,
                Set = v => Constants.ENABLE_MENU_SCENE_EFFECTS = v
            });

            if (!IsMobile)
            {
                list.Add(new SettingToggle
                {
                    Label = "场景泛光 (Bloom)",
                    Description = "为火焰、魔法与灯火添加柔和泛光及轻度调色暗角。",
                    Get = () => Constants.ENABLE_WORLD_BLOOM,
                    Set = v => Constants.ENABLE_WORLD_BLOOM = v
                });
                list.Add(new SettingSlider
                {
                    Label = "泛光强度",
                    Description = "独立调节场景泛光亮度（默认 55%，需开启场景泛光）。",
                    Min = 0f,
                    Max = 150f,
                    Step = 5f,
                    Get = () => Constants.WORLD_BLOOM_INTENSITY * 100f,
                    Set = v => Constants.WORLD_BLOOM_INTENSITY = v / 100f,
                    IsAvailable = () => Constants.ENABLE_WORLD_BLOOM
                });
                list.Add(new SettingSlider
                {
                    Label = "画面锐化",
                    Description = "原生后处理细节锐化，让装备纹理与地面更通透（默认 25%，需开启场景泛光）。",
                    Min = 0f,
                    Max = 100f,
                    Step = 5f,
                    Get = () => Constants.WORLD_SHARPEN_STRENGTH * 100f,
                    Set = v => Constants.WORLD_SHARPEN_STRENGTH = v / 100f,
                    IsAvailable = () => Constants.ENABLE_WORLD_BLOOM
                });
                list.Add(new SettingToggle
                {
                    Label = "地图氛围调色",
                    Description = "按地图呈现专属色调（勇者大陆暖调、冰风谷冷调、亚特兰蒂斯青调等，需开启泛光）。",
                    Get = () => Constants.ENABLE_MAP_COLOR_GRADE,
                    Set = v => Constants.ENABLE_MAP_COLOR_GRADE = v
                });
                list.Add(new SettingToggle
                {
                    Label = "环境光遮蔽 (SSAO)",
                    Description = "加深模型接缝与着地处暗部立体感（需开启泛光）。",
                    Get = () => Constants.ENABLE_SSAO,
                    Set = v => Constants.ENABLE_SSAO = v
                });
                list.Add(new SettingSlider
                {
                    Label = "SSAO 强度",
                    Description = "控制环境光遮蔽的暗化程度，默认 100%，0% 将跳过计算。",
                    Min = 0f,
                    Max = 200f,
                    Step = 10f,
                    Get = () => Constants.SSAO_STRENGTH * 100f,
                    Set = v => Constants.SSAO_STRENGTH = v / 100f
                });
            }

            list.Add(new SettingToggle
            {
                Label = "高度雾效",
                Description = "在支持雾效的地图山谷与地牢中渲染低空薄雾。",
                Get = () => Constants.ENABLE_HEIGHT_FOG,
                Set = v => Constants.ENABLE_HEIGHT_FOG = v
            });
            list.Add(new SettingSlider
            {
                Label = "角色轮廓光",
                Description = "为角色和怪物边缘添加柔和轮廓光，使其在背景中更醒目。",
                Min = 0f,
                Max = 100f,
                Step = 5f,
                Get = () => Constants.RIM_LIGHT_STRENGTH * 100f,
                Set = v => Constants.RIM_LIGHT_STRENGTH = v / 100f
            });

            if (!IsMobile)
            {
                list.Add(new SettingHeader { Label = "阴影" });
                list.Add(new SettingChoice
                {
                    Label = "阴影质量",
                    Description = "阴影贴图精度与距离：低 512px、中/高 1024px、极高 2048px。",
                    Choices = new[] { "关闭", "低", "中", "高", "极高" },
                    GetIndex = () => Array.IndexOf(shadows, Constants.GetCurrentShadowQuality()),
                    SetIndex = i =>
                    {
                        Constants.ApplyShadowQualityPreset(shadows[i]);
                        SettingsActions.OnShadowSettingChanged();
                    }
                });
                list.Add(new SettingToggle
                {
                    Label = "实时阴影贴图",
                    Description = "启用太阳投射的实时阴影。若阴影原为关闭将自动切至中等。",
                    Get = () => Constants.ENABLE_SHADOW_MAPPING,
                    Set = v =>
                    {
                        Constants.ENABLE_SHADOW_MAPPING = v;
                        if (v && Constants.GetCurrentShadowQuality() == Constants.ShadowQuality.Off)
                            Constants.ApplyShadowQualityPreset(Constants.ShadowQuality.Medium);
                        SettingsActions.OnShadowSettingChanged();
                    }
                });
                list.Add(new SettingToggle
                {
                    Label = "怪物完整模型阴影",
                    Persist = false,
                    Description = "始终为怪物渲染完整模型阴影而非简易圆形脚底影。",
                    Get = () => MuGame.AppSettings?.Graphics?.ForceMonsterMeshShadows == true,
                    Set = v =>
                    {
                        var graphics = MuGame.AppSettings?.Graphics;
                        if (graphics == null)
                            return;
                        graphics.ForceMonsterMeshShadows = v;
                        MuGame.PersistMonsterShadowMode(v);
                        SettingsActions.OnShadowSettingChanged();
                    }
                });
            }

            return list;
        }

        private static List<SettingOption> BuildLighting() => new()
        {
            new SettingHeader { Label = "太阳光" },
            new SettingToggle
            {
                Label = "太阳光照",
                Description = "对世界启用方向性太阳光照。",
                Get = () => Constants.SUN_ENABLED,
                Set = v => Constants.SUN_ENABLED = v
            },
            new SettingToggle
            {
                Label = "昼夜循环",
                Description = "跟随现实时间自动移动太阳角度。",
                Get = () => Constants.ENABLE_DAY_NIGHT_CYCLE,
                Set = v =>
                {
                    Constants.ENABLE_DAY_NIGHT_CYCLE = v;
                    if (!v)
                        SunCycleManager.ResetToDefault();
                }
            },
            new SettingChoice
            {
                Label = "日照方向",
                Description = "太阳光照射而来的方向。",
                Choices = new[] { "西", "东" },
                GetIndex = () => Constants.SUN_DIRECTION.X >= 0f ? 1 : 0,
                SetIndex = i =>
                {
                    var dir = Constants.SUN_DIRECTION;
                    if (dir.LengthSquared() < 0.0001f)
                        dir = new Vector3(1f, 0f, -0.6f);
                    dir.X = Math.Abs(dir.X) * (i == 1 ? 1f : -1f);
                    Constants.SUN_DIRECTION = dir;
                }
            },
            new SettingSlider
            {
                Label = "阳光强度",
                Description = "调整太阳光照亮度。",
                Get = () => Constants.SUN_STRENGTH * 100f,
                Set = v => Constants.SUN_STRENGTH = MathHelper.Clamp(v, 0f, 200f) / 100f,
                Max = 200f,
                Step = 5f
            },
            new SettingSlider
            {
                Label = "阴影暗度",
                Description = "调整太阳未照到区域的暗部程度。",
                Get = () => Constants.SUN_SHADOW_STRENGTH * 100f,
                Set = v => Constants.SUN_SHADOW_STRENGTH = MathHelper.Clamp(v, 0f, 100f) / 100f,
                Step = 5f
            },
            new SettingHeader { Label = "光源与材质" },
            new SettingToggle
            {
                Label = "动态光源",
                Description = "火把、技能与特效照亮周围环境。",
                Get = () => Constants.ENABLE_DYNAMIC_LIGHTS,
                Set = v => Constants.ENABLE_DYNAMIC_LIGHTS = v
            },
            new SettingToggle
            {
                Label = "GPU 光照着色器",
                Description = "在 GPU 上逐像素计算动态光照（地形 GPU 光照的前置项）。",
                Get = () => Constants.ENABLE_DYNAMIC_LIGHTING_SHADER,
                Set = v =>
                {
                    Constants.ENABLE_DYNAMIC_LIGHTING_SHADER = v;
                    if (!v)
                        Constants.ENABLE_TERRAIN_GPU_LIGHTING = false;
                }
            },
            new SettingToggle
            {
                Label = "地形 GPU 光照",
                Description = "使用 GPU 着色器照亮地形（需先开启 GPU 光照着色器）。",
                Get = () => Constants.ENABLE_TERRAIN_GPU_LIGHTING,
                Set = v => Constants.ENABLE_TERRAIN_GPU_LIGHTING = v,
                IsAvailable = () => !IsMobile && Constants.ENABLE_DYNAMIC_LIGHTING_SHADER
            },
            new SettingToggle
            {
                Label = "装备流光材质",
                Description = "卓越与强化装备的金属光泽和流光效果。",
                Get = () => Constants.ENABLE_ITEM_MATERIAL_SHADER,
                Set = v => Constants.ENABLE_ITEM_MATERIAL_SHADER = v
            },
            new SettingToggle
            {
                Label = "怪物材质着色",
                Description = "为怪物启用材质光影效果。",
                Get = () => Constants.ENABLE_MONSTER_MATERIAL_SHADER,
                Set = v => Constants.ENABLE_MONSTER_MATERIAL_SHADER = v
            },
        };

        private static List<SettingOption> BuildAudio() => new()
        {
            new SettingHeader { Label = "音乐" },
            new SettingToggle
            {
                Label = "背景音乐",
                Description = "播放当前地图的背景音乐。",
                Get = () => Constants.BACKGROUND_MUSIC,
                Set = v =>
                {
                    Constants.BACKGROUND_MUSIC = v;
                    SettingsActions.ApplyBackgroundMusicSetting(v);
                }
            },
            new SettingSlider
            {
                Label = "音乐音量",
                Description = "调节背景音乐的音量大小。",
                Get = () => Constants.BACKGROUND_MUSIC_VOLUME,
                Set = v =>
                {
                    Constants.BACKGROUND_MUSIC_VOLUME = v;
                    if (Constants.BACKGROUND_MUSIC)
                        SoundController.Instance.ApplyBackgroundMusicVolume();
                },
                Step = 5f,
                IsAvailable = () => Constants.BACKGROUND_MUSIC
            },
            new SettingHeader { Label = "音效" },
            new SettingToggle
            {
                Label = "游戏音效",
                Description = "战斗、技能、环境与界面交互音效。",
                Get = () => Constants.SOUND_EFFECTS,
                Set = v =>
                {
                    Constants.SOUND_EFFECTS = v;
                    SoundController.Instance.ApplySoundEffectsVolume();
                }
            },
            new SettingSlider
            {
                Label = "音效音量",
                Description = "调节所有游戏音效的音量大小。",
                Get = () => Constants.SOUND_EFFECTS_VOLUME,
                Set = v =>
                {
                    Constants.SOUND_EFFECTS_VOLUME = v;
                    SoundController.Instance.ApplySoundEffectsVolume();
                },
                Step = 5f,
                IsAvailable = () => Constants.SOUND_EFFECTS
            },
        };

        private static List<SettingOption> BuildInterface()
        {
            var list = new List<SettingOption>();
            if (IsMobile)
            {
                string[] skillModes = { "王者四键", "王者三键", "经典七键" };

                list.Add(new SettingHeader { Label = "手机操控自定义（参考王者荣耀）" });
                list.Add(new SettingButton
                {
                    Label = "可视化拖拽按键布局",
                    ButtonText = "进入自由拖拽",
                    Description = "进入全屏可视化布局界面，直接按住左下摇杆或右下技能区自由拖动位置、调整缩放与透明度。",
                    OnClick = () =>
                    {
                        if (MuGame.Instance?.ActiveScene is Scenes.GameScene gs)
                            gs.OpenMobileHudLayoutEditor();
                    }
                });
                list.Add(new SettingChoice
                {
                    Label = "右侧技能布局预设",
                    Description = "王者四键（普攻+补刀+锁敌+四技能扇形，推荐）、王者三键（更大按键）或经典七键。",
                    Choices = skillModes,
                    GetIndex = () => Math.Clamp(Constants.MOBILE_SKILL_LAYOUT_MODE, 0, skillModes.Length - 1),
                    SetIndex = i => Constants.MOBILE_SKILL_LAYOUT_MODE = Math.Clamp(i, 0, skillModes.Length - 1)
                });
                list.Add(new SettingSlider
                {
                    Label = "按键全局透明度",
                    Description = "调整手机端摇杆与右侧技能按钮的整体不透明度（40%~100%），减少遮挡视野。",
                    Min = 40f,
                    Max = 100f,
                    Step = 5f,
                    Suffix = "%",
                    Get = () => MathF.Round(Constants.MOBILE_CONTROLS_OPACITY * 100f),
                    Set = v => Constants.MOBILE_CONTROLS_OPACITY = MathHelper.Clamp(v, 40f, 100f) / 100f
                });
                list.Add(new SettingSlider
                {
                    Label = "背包与仓库大小",
                    Description = "调节背包/仓库/商店格子大小（80%~110% 为经典 8×8；120%~140% 为满屏高清 8×8；150%~300% 为满屏高清 8×4 分页超大格）。",
                    Min = 80f,
                    Max = 300f,
                    Step = 10f,
                    Suffix = "%",
                    Get = () => MathF.Round(Constants.MOBILE_PANEL_SCALE * 100f),
                    Set = v =>
                    {
                        Constants.MOBILE_PANEL_SCALE = MathHelper.Clamp(v, 80f, 300f) / 100f;
                        Inventory.InventoryControl.NotifyMobilePanelScaleChanged();
                    }
                });

                list.Add(new SettingHeader { Label = "右侧技能轮盘（手机端）" });
                list.Add(new SettingSlider
                {
                    Label = "技能轮盘大小",
                    Description = "调整右下角普攻与技能扇形区的整体尺寸大小（70%~150%）。",
                    Min = 70f,
                    Max = 150f,
                    Step = 5f,
                    Suffix = "%",
                    Get = () => MathF.Round(Constants.MOBILE_SKILL_SCALE * 100f),
                    Set = v => Constants.MOBILE_SKILL_SCALE = MathHelper.Clamp(v, 70f, 150f) / 100f
                });
                list.Add(new SettingSlider
                {
                    Label = "技能轮盘左右边距",
                    Description = "向左或向右平移右下角技能操作区位置。",
                    Min = -24f,
                    Max = 260f,
                    Step = 10f,
                    Suffix = "px",
                    Get = () => Constants.MOBILE_SKILL_OFFSET_X,
                    Set = v => Constants.MOBILE_SKILL_OFFSET_X = MathHelper.Clamp(v, -24f, 260f)
                });
                list.Add(new SettingSlider
                {
                    Label = "技能轮盘上下位置",
                    Description = "向上或向下调节右下角技能操作区的高度位置。",
                    Min = -80f,
                    Max = 240f,
                    Step = 10f,
                    Suffix = "px",
                    Get = () => Constants.MOBILE_SKILL_OFFSET_Y,
                    Set = v => Constants.MOBILE_SKILL_OFFSET_Y = MathHelper.Clamp(v, -80f, 240f)
                });

                list.Add(new SettingHeader { Label = "左侧移动摇杆（手机端）" });
                list.Add(new SettingSlider
                {
                    Label = "摇杆大小",
                    Description = "调整手机端左下角移动摇杆的尺寸大小（70%~160%），适应不同手型。",
                    Min = 70f,
                    Max = 160f,
                    Step = 5f,
                    Suffix = "%",
                    Get = () => MathF.Round(Constants.MOBILE_JOYSTICK_SCALE * 100f),
                    Set = v => Constants.MOBILE_JOYSTICK_SCALE = MathHelper.Clamp(v, 70f, 160f) / 100f
                });
                list.Add(new SettingSlider
                {
                    Label = "摇杆左右位置",
                    Description = "向右移动手机端左下角摇杆，方便大屏单手拇指操控。",
                    Min = -24f,
                    Max = 260f,
                    Step = 10f,
                    Suffix = "px",
                    Get = () => Constants.MOBILE_JOYSTICK_OFFSET_X,
                    Set = v => Constants.MOBILE_JOYSTICK_OFFSET_X = MathHelper.Clamp(v, -24f, 260f)
                });
                list.Add(new SettingSlider
                {
                    Label = "摇杆上下位置",
                    Description = "向上或向下微调手机端左下角摇杆的高度位置。",
                    Min = -80f,
                    Max = 240f,
                    Step = 10f,
                    Suffix = "px",
                    Get = () => Constants.MOBILE_JOYSTICK_OFFSET_Y,
                    Set = v => Constants.MOBILE_JOYSTICK_OFFSET_Y = MathHelper.Clamp(v, -80f, 240f)
                });
            }

            list.Add(new SettingHeader { Label = "布局" });
            list.Add(new SettingChoice
            {
                Label = "界面风格",
                Persist = false,
                Description = "现代为新版高清界面，经典为传统复古底栏与窗口风格。",
                Choices = new[] { "现代", "经典" },
                GetIndex = () => UiThemeManager.CurrentId == UiThemeId.Classic ? 1 : 0,
                SetIndex = i => UiThemeManager.SetTheme(i == 1 ? UiThemeId.Classic : UiThemeId.Modern)
            });
            list.Add(new SettingHeader { Label = "移动与镜头" });
            list.Add(new SettingSlider
            {
                Label = "镜头高低",
                Description = "调节镜头俯仰高低：调高偏俯视视野更开阔，调低偏平视更有临场感（默认 50%）。",
                Min = 0f,
                Max = 100f,
                Step = 5f,
                Suffix = "%",
                Get = () => MathF.Round(Constants.CAMERA_HEIGHT_PERCENT),
                Set = v => Constants.CAMERA_HEIGHT_PERCENT = MathHelper.Clamp(v, 0f, 100f)
            });
            list.Add(new SettingSlider
            {
                Label = "镜头远近",
                Description = "拉远或拉近镜头视距：手机与平板也可直接调节视野范围（默认 100%）。",
                Min = 50f,
                Max = 135f,
                Step = 5f,
                Suffix = "%",
                Get = () => MathF.Round(Constants.CAMERA_DISTANCE_PERCENT),
                Set = v => Constants.CAMERA_DISTANCE_PERCENT = MathHelper.Clamp(v, 50f, 135f)
            });
            list.Add(new SettingToggle
            {
                Label = "平滑移动",
                Description = "角色沿平滑曲线行走而不每格停顿；关闭则为经典逐格移动。",
                Get = () => Constants.SMOOTH_PATH_CORNERS,
                Set = v =>
                {
                    Constants.SMOOTH_PATH_CORNERS = v;
                    Constants.CONTINUOUS_PATH_WALK = v;
                }
            });
            list.Add(new SettingToggle
            {
                Label = "镜头高度平滑",
                Description = "镜头平滑跟随地形起伏，减少画面抖动。",
                Get = () => Constants.SMOOTH_CAMERA_HEIGHT,
                Set = v => Constants.SMOOTH_CAMERA_HEIGHT = v
            });
            list.Add(new SettingToggle
            {
                Label = "背包镜头拉近",
                Description = "在安全区打开背包时拉近镜头展示角色装备外观。",
                Get = () => Constants.INVENTORY_CAMERA_SHOWCASE,
                Set = v => Constants.INVENTORY_CAMERA_SHOWCASE = v
            });
            list.Add(new SettingHeader { Label = "信息" });
            list.Add(new SettingToggle
            {
                Label = "常驻怪物头顶血条",
                Persist = false,
                Description = "开启后未受伤的满血怪物也会常驻显示 S6 经典 8 段头顶血条（电脑端可按 F8 快捷切换）。",
                Get = () => Helpers.OverheadNameplateRenderer.ShowMonsterOverheadBars,
                Set = v => Helpers.OverheadNameplateRenderer.ShowMonsterOverheadBars = v
            });
            list.Add(new SettingToggle
            {
                Label = "性能统计面板",
                Description = "显示帧率与渲染性能统计信息面板。",
                Get = () => Constants.SHOW_DEBUG_PANEL,
                Set = v =>
                {
                    Constants.SHOW_DEBUG_PANEL = v;
                    SettingsActions.ApplyDebugPanelSetting();
                }
            });
            return list;
        }

        private static List<SettingOption> BuildPerformance()
        {
            var list = new List<SettingOption>();
            if (IsMobile)
            {
                list.Add(new SettingHeader { Label = "手机续航与流畅优化" });
                list.Add(new SettingToggle
                {
                    Label = "挂机省电模式",
                    Description = "开启奇迹助手且 25 秒无触控时自动降频至 15 FPS 并微暗屏省电，轻触屏幕瞬间恢复（不影响打怪与拾取）。",
                    Get = () => Constants.MOBILE_AFK_POWER_SAVE,
                    Set = v =>
                    {
                        Constants.MOBILE_AFK_POWER_SAVE = v;
                        if (!v)
                            Constants.IsAfkPowerSaveActive = false;
                    }
                });
            }

            list.Add(new SettingHeader { Label = "同屏渲染控制" });
            list.Add(new SettingChoice
            {
                Label = "地面掉落显示上限",
                Description = "密集刷怪时限制同屏 3D 掉落模型数（优先显示宝石/卓越与近处物品；隐藏模型不影响自动或点击拾取）。",
                Choices = new[] { "16 件", "24 件", "48 件", "80 件", "120 件", "不限" },
                GetIndex = () =>
                {
                    int idx = Array.IndexOf(GroundDropCapChoices, Constants.MAX_GROUND_DROPS_RENDERED);
                    return idx >= 0 ? idx : (IsMobile ? 2 : 5);
                },
                SetIndex = i => Constants.MAX_GROUND_DROPS_RENDERED = GroundDropCapChoices[Math.Clamp(i, 0, GroundDropCapChoices.Length - 1)]
            });

            list.Add(new SettingHeader { Label = "刷新率" });
            list.Add(PerformanceFpsSlider("动画刷新率", "角色与怪物骨骼动画的更新频率。",
                () => Constants.ANIMATION_UPDATE_FPS,
                (graphics, fps) =>
                {
                    Constants.ANIMATION_UPDATE_FPS = fps;
                    if (graphics != null)
                        graphics.AnimationUpdateFps = fps;
                }));
            list.Add(PerformanceFpsSlider("光照刷新率", "动态光源的重新计算频率。",
                () => Constants.DYNAMIC_LIGHT_UPDATE_FPS,
                (graphics, fps) =>
                {
                    Constants.DYNAMIC_LIGHT_UPDATE_FPS = fps;
                    if (graphics != null)
                        graphics.DynamicLightUpdateFps = fps;
                }));
            list.Add(new SettingHeader { Label = "硬件" });
            list.Add(new SettingToggle
            {
                Label = "核显性能优化",
                Description = "为笔记本与集成显卡启用更轻量的渲染路径。",
                Get = () => Constants.OPTIMIZE_FOR_INTEGRATED_GPU,
                Set = v => Constants.OPTIMIZE_FOR_INTEGRATED_GPU = v
            });
            list.Add(new SettingToggle
            {
                Label = "动态缓冲池",
                Description = "在帧间复用 GPU 缓冲区以减少卡顿。",
                Get = () => Constants.ENABLE_DYNAMIC_BUFFER_POOL,
                Set = DynamicBufferPool.SetEnabled
            });
            list.Add(new SettingToggle
            {
                Label = "物品材质动画",
                Description = "播放装备与宝石材质的动态流光效果。",
                Get = () => Constants.ENABLE_ITEM_MATERIAL_ANIMATION,
                Set = v => Constants.ENABLE_ITEM_MATERIAL_ANIMATION = v
            });
            list.Add(new SettingToggle
            {
                Label = "自动降画质保护",
                Description = "性能下降时允许自动切换至低画质渲染。",
                Get = () => Constants.ENABLE_LOW_QUALITY_SWITCH,
                Set = v => Constants.ENABLE_LOW_QUALITY_SWITCH = v
            });
            list.Add(new SettingToggle
            {
                Label = "登录界面低画质",
                Description = "以低画质渲染登录背景场景。",
                Get = () => Constants.ENABLE_LOW_QUALITY_IN_LOGIN_SCENE,
                Set = v => Constants.ENABLE_LOW_QUALITY_IN_LOGIN_SCENE = v
            });
            list.Add(new SettingHeader { Label = "问题反馈与日志" });
            list.Add(new SettingButton
            {
                Label = "上传诊断日志",
                Description = "遇到闪退、卡顿或异常时，点击一键上传运行日志与设备信息，获取日志编号发给管理员。",
                ButtonText = "一键上传",
                OnClick = () => Client.Main.Diagnostics.ClientLogUploader.UploadManualFromUi("settings")
            });
            return list;
        }

        private static List<SettingOption> BuildAdvanced() => new()
        {
            new SettingHeader { Label = "调试视图" },
            new SettingToggle
            {
                Label = "对象包围盒",
                Description = "描边显示场景中所有物体的包围盒。",
                Get = () => Constants.DRAW_BOUNDING_BOXES,
                Set = v => Constants.DRAW_BOUNDING_BOXES = v
            },
            new SettingToggle
            {
                Label = "可交互对象包围盒",
                Description = "仅描边显示可点击交互物体的包围盒。",
                Get = () => Constants.DRAW_BOUNDING_BOXES_INTERACTIVES,
                Set = v => Constants.DRAW_BOUNDING_BOXES_INTERACTIVES = v
            },
            new SettingToggle
            {
                Label = "光照影响范围",
                Description = "可视化显示动态光源的覆盖区域。",
                Get = () => Constants.DEBUG_LIGHTING_AREAS,
                Set = v => Constants.DEBUG_LIGHTING_AREAS = v
            },
        };

        private static SettingSlider PerformanceFpsSlider(string label, string description, Func<int> get,
            Action<Client.Main.Configuration.GraphicsSettings, int> set) => new()
        {
            Label = label,
            Description = description,
            Get = () => get(),
            Set = value =>
            {
                int fps = Constants.ClampPerformanceFps((int)value);
                var graphics = MuGame.AppSettings?.Graphics;
                set(graphics, fps);
                if (graphics != null)
                    MuGame.PersistGraphicsPerformanceCaps(graphics.DynamicLightUpdateFps, graphics.AnimationUpdateFps);
            },
            Min = Constants.MIN_PERFORMANCE_FPS_CAP,
            Max = Constants.MAX_PERFORMANCE_FPS_CAP,
            Step = 1f,
            Suffix = " FPS",
            ApplyOnRelease = true,
            Persist = false
        };
    }
}
