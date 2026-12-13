using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Hud;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Core.Utilities.ItemTooltip;
using static Client.Main.Core.Utilities.ItemTooltip.SourceConstants;
using Client.Main.Models;
using Client.Main.Networking;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MUnique.OpenMU.Network.Packets;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Client.Main.Helpers;

namespace Client.Main.Controls.UI.Game.Character
{
    public partial class CharacterInfoWindowControl : UIControl, IUiTexturePreloadable
    {
        private static int WINDOW_WIDTH => UiThemeManager.CurrentId == UiThemeId.Season6
            ? UiThemeManager.Current.Metrics.CharacterWindowSize.X : OrnateWidth;
        private static int WINDOW_HEIGHT => UiThemeManager.CurrentId == UiThemeId.Season6
            ? UiThemeManager.Current.Metrics.CharacterWindowSize.Y : OrnateHeight;
        private const int STAT_BOX_WIDTH = 170;
        private const int BTN_STAT_COUNT = 5;

        private static bool IsSeason6 => UiThemeManager.CurrentId == UiThemeId.Season6;

        private static readonly float[] s_classicStatRowY =
        {
            140f,
            200f,
            270f,
            340f,
            410f
        };

        private static readonly float[] s_season6StatRowY =
        {
            330f,
            388f,
            446f,
            504f,
            562f
        };

        private static float[] s_statRowY => IsSeason6 ? s_season6StatRowY : s_classicStatRowY;

        private static readonly string[] s_statShortNames = Localization.Loc.IsChinese
            ? new[] { "力量", "敏捷", "体力", "智力", "统率" }
            : new[] { "STR", "AGI", "STA", "ENE", "CMD" };

        private static readonly string[] s_additionalPreloadTextures =
        {
            "Interface/newui_chainfo_btn_level.tga",
            "Interface/newui_exit_00.tga",
            "Interface/newui_chainfo_btn_quest.tga",
            "Interface/newui_chainfo_btn_pet.tga",
            "Interface/newui_chainfo_btn_master.tga"
        };

        private static readonly string[] s_season6PreloadTextures =
        {
            "Interface/Imprint/imprint_panel.OZP",
            "Interface/Inventory/inv_rect.OZP",
            "Interface/Imprint/imprint_close.OZP"
        };

        private enum TextAlignment
        {
            Left,
            Center,
            Right
        }

        private sealed class CharacterInfoTextEntry
        {
            public CharacterInfoTextEntry(Vector2 basePosition, float fontScale, Color color, TextAlignment alignment)
            {
                BasePosition = basePosition;
                FontScale = fontScale;
                Color = color;
                Alignment = alignment;
            }

            public Vector2 BasePosition { get; set; }
            public string Text { get; set; } = string.Empty;
            public Color Color { get; set; }
            public float FontScale { get; set; }
            public TextAlignment Alignment { get; set; }
            public bool Visible { get; set; } = true;
        }

        private sealed class CharacterInfoButton
        {
            public CharacterInfoButton(Rectangle baseBounds, Texture2D texture, Rectangle? normalRect, Rectangle? hoverRect, Rectangle? pressedRect, Action onClick)
            {
                BaseBounds = baseBounds;
                Texture = texture;
                NormalRect = normalRect;
                HoverRect = hoverRect;
                PressedRect = pressedRect;
                FrameSize = normalRect?.Size ?? baseBounds.Size;
                OnClick = onClick;
            }

            public Rectangle BaseBounds { get; set; }
            public Texture2D Texture { get; }
            public Rectangle? NormalRect { get; }
            public Rectangle? HoverRect { get; }
            public Rectangle? PressedRect { get; }
            public Point FrameSize { get; }
            public Action OnClick { get; }
            public bool Visible { get; set; } = true;
            public bool Enabled { get; set; } = true;
        }

        private Texture2D _buttonExitTexture;
        private Texture2D _buttonQuestTexture;
        private Texture2D _buttonPetTexture;
        private Texture2D _buttonMasterTexture;
        private Texture2D _statIncreaseButtonTexture;
        private Texture2D _s6Panel;
        private Texture2D _s6Rect;
        private Texture2D _s6DarkCard;
        private Texture2D _s6Close;
        private UiThemeId _loadedTheme = (UiThemeId)(-1);
        private Task _season6AssetsTask;
        private Task _modernAssetsTask;
        private SpriteFont _font;
        private RenderTarget2D _staticSurface;
        private bool _staticSurfaceDirty = true;

        private readonly List<CharacterInfoTextEntry> _texts = new();
        private readonly List<CharacterInfoButton> _buttons = new();

        private CharacterInfoTextEntry _nameText;
        private CharacterInfoTextEntry _classText;
        private CharacterInfoTextEntry _levelText;
        private CharacterInfoTextEntry _expText;
        private CharacterInfoTextEntry _fruitProbText;
        private CharacterInfoTextEntry _fruitStatsText;
        private CharacterInfoTextEntry _statPointsText;
        private readonly CharacterInfoTextEntry[] _statValueTexts = new CharacterInfoTextEntry[BTN_STAT_COUNT];
        private CharacterInfoTextEntry _strDetail1Text;
        private CharacterInfoTextEntry _strDetail2Text;
        private CharacterInfoTextEntry _agiDetail1Text;
        private CharacterInfoTextEntry _agiDetail2Text;
        private CharacterInfoTextEntry _agiDetail3Text;
        private CharacterInfoTextEntry _vitDetail1Text;
        private CharacterInfoTextEntry _vitDetail2Text;
        private CharacterInfoTextEntry _eneDetail1Text;
        private CharacterInfoTextEntry _eneDetail2Text;
        private CharacterInfoTextEntry _eneDetail3Text;
        private CharacterInfoTextEntry _pvmInfo1Text;
        private CharacterInfoTextEntry _pvmInfo2Text;

        private readonly CharacterInfoButton[] _statButtons = new CharacterInfoButton[BTN_STAT_COUNT];
        private CharacterInfoButton _exitButton;
        private CharacterInfoButton _questButton;
        private CharacterInfoButton _petButton;
        private CharacterInfoButton _masterButton;

        private int _hoveredButtonIndex = -1;
        private int _pressedButtonIndex = -1;
        private int _s6HoveredStep = -1;
        private int _statBatchInFlight;
        private bool _closeHovered;
        private bool _wasVisible;

        private CharacterState _characterState;
        private CharacterState _subscribedCharacterState;
        private NetworkManager _networkManager;
        private readonly ILogger<CharacterInfoWindowControl> _logger;

        private CharacterInfoSnapshot _cachedSnapshot;
        private bool _hasCachedSnapshot;
        private bool _lastIsDarkLordFamily;
        private EquipmentCombatBonuses _cachedEquipmentBonuses;
        private bool _equipmentBonusesDirty = true;
        private ushort _equipmentBonusesLevel = ushort.MaxValue;
        private CharacterClassNumber _equipmentBonusesClass;

        public CharacterInfoWindowControl()
        {
            _logger = MuGame.AppLoggerFactory.CreateLogger<CharacterInfoWindowControl>();
            ControlSize = new Point(WINDOW_WIDTH, WINDOW_HEIGHT);
            ViewSize = ControlSize;
            AutoViewSize = false;
            // Match InventoryControl vertical S6 panel scale (304x644 * 0.96 = 292x618) so C+I align side-by-side above the bottom HUD bar.
            Scale = 0.96f;
            Interactive = true;
            Visible = false;

            _networkManager = MuGame.Network;
            if (_networkManager == null)
            {
                _logger.LogWarning("NetworkManager is null in CharacterInfoWindowControl constructor. Stat increase functionality may not work.");
            }
            else
            {
                EnsureCharacterStateSubscribed(_networkManager.GetCharacterState());
            }
        }

        private void EnsureCharacterStateSubscribed(CharacterState state)
        {
            if (state == null || ReferenceEquals(_subscribedCharacterState, state))
                return;

            if (_subscribedCharacterState != null)
            {
                _subscribedCharacterState.AttackSpeedsChanged -= OnAttackSpeedsChanged;
                _subscribedCharacterState.InventoryChanged -= OnInventoryChanged;
                _subscribedCharacterState.ActiveBuffsChanged -= OnActiveBuffsChanged;
            }

            _subscribedCharacterState = state;
            _subscribedCharacterState.AttackSpeedsChanged += OnAttackSpeedsChanged;
            _subscribedCharacterState.InventoryChanged += OnInventoryChanged;
            _subscribedCharacterState.ActiveBuffsChanged += OnActiveBuffsChanged;
            _equipmentBonusesDirty = true;
        }

        public IEnumerable<string> GetPreloadTexturePaths()
            => IsSeason6 ? s_season6PreloadTextures : s_additionalPreloadTextures;

        public override async Task Load()
        {
            await base.Load();

            if (IsSeason6)
            {
                await EnsureSeason6AssetsAsync();
                _font = GraphicsManager.Instance.Font;
                InitializeLayout();
                InvalidateStaticSurface();
                UpdateDisplayData();
                _loadedTheme = UiThemeManager.CurrentId;
                return;
            }

            var tl = TextureLoader.Instance;

            _buttonExitTexture = await tl.PrepareAndGetTexture("Interface/newui_exit_00.tga");
            _buttonQuestTexture = await tl.PrepareAndGetTexture("Interface/newui_chainfo_btn_quest.tga");
            _buttonPetTexture = await tl.PrepareAndGetTexture("Interface/newui_chainfo_btn_pet.tga");
            _buttonMasterTexture = await tl.PrepareAndGetTexture("Interface/newui_chainfo_btn_master.tga");
            _statIncreaseButtonTexture = await tl.PrepareAndGetTexture("Interface/newui_chainfo_btn_level.tga");
            await S6ClassicFrame.EnsureLoadedAsync();

            InitializeLayout();
            InvalidateStaticSurface();
            UpdateDisplayData();
            _loadedTheme = UiThemeManager.CurrentId;
        }

        public Task EnsureSeason6AssetsAsync()
        {
            if (!IsSeason6)
                return Task.CompletedTask;
            return _season6AssetsTask ??= LoadSeason6AssetsAsync();
        }

        private async Task LoadSeason6AssetsAsync()
        {
            async Task<Texture2D> Load(string path, string fallback = null)
            {
                try { return await UiThemeManager.LoadThemeTextureAsync(path, fallback); }
                catch { return null; }
            }

            _s6Panel = await Load("Interface/Imprint/imprint_panel.OZP", "Interface/GFx/NpcShop_I3.ozd");
            _s6Rect = await Load("Interface/Inventory/inv_rect.OZP");
            _s6DarkCard = await Load("Interface/Imprint/imprint_dark_card.OZP");
            _s6Close = await Load("Interface/Imprint/imprint_close.OZP", "Interface/newui_exit_00.tga");
            InvalidateStaticSurface();
        }

        private Task EnsureModernAssetsAsync()
        {
            if (_buttonExitTexture != null || _modernAssetsTask != null)
                return _modernAssetsTask ?? Task.CompletedTask;

            return _modernAssetsTask = LoadModernAssetsAsync();
        }

        private async Task LoadModernAssetsAsync()
        {
            var tl = TextureLoader.Instance;
            try
            {
                _buttonExitTexture = await tl.PrepareAndGetTexture("Interface/newui_exit_00.tga");
                _buttonQuestTexture = await tl.PrepareAndGetTexture("Interface/newui_chainfo_btn_quest.tga");
                _buttonPetTexture = await tl.PrepareAndGetTexture("Interface/newui_chainfo_btn_pet.tga");
                _buttonMasterTexture = await tl.PrepareAndGetTexture("Interface/newui_chainfo_btn_master.tga");
                _statIncreaseButtonTexture = await tl.PrepareAndGetTexture("Interface/newui_chainfo_btn_level.tga");
            }
            catch
            {
                // The procedural Modern fallback remains usable when an original asset is absent.
            }

            InitializeLayout();
            InvalidateStaticSurface();
        }

        private void InitializeLayout()
        {
            _texts.Clear();
            _buttons.Clear();

            float statBoxLeft = GetStatBoxLeft();
            float statValueLeft = statBoxLeft + 70f;
            float statValueYoffset = -2f;
            float statDetailYOffset = 15f;

            _nameText = CreateText(new Vector2(WINDOW_WIDTH / 2f, IsSeason6 ? 58f : 7f), 13f, ModernHudTheme.TextWhite, TextAlignment.Center);
            _classText = CreateText(new Vector2(WINDOW_WIDTH / 2f, IsSeason6 ? 73f : 25f), 11f, ModernHudTheme.TextGold, TextAlignment.Center);
            _levelText = CreateText(new Vector2(IsSeason6 ? 32f : 26f, IsSeason6 ? 141f : 61f), 11f, ModernHudTheme.TextWhite);
            _expText = CreateText(new Vector2(IsSeason6 ? 32f : 26f, IsSeason6 ? 160f : 79f), 10f, ModernHudTheme.TextGray);
            _fruitProbText = CreateText(new Vector2(IsSeason6 ? 32f : 26f, IsSeason6 ? 179f : 97f), 10f, ModernHudTheme.SecondaryBright);
            _fruitStatsText = CreateText(new Vector2(IsSeason6 ? 32f : 26f, IsSeason6 ? 256f : 115f), 10f, ModernHudTheme.SecondaryBright);
            _statPointsText = CreateText(new Vector2(IsSeason6 ? 32f : 158f, IsSeason6 ? 246f : 61f), 11f, ModernHudTheme.Warning);

            for (int i = 0; i < BTN_STAT_COUNT; i++)
            {
                float rowY = s_statRowY[i];
                _statValueTexts[i] = CreateText(new Vector2(statValueLeft, rowY + statValueYoffset), 11f, ModernHudTheme.TextGold, TextAlignment.Left);
            }

            _strDetail1Text = CreateText(new Vector2(25f, s_statRowY[0] + statDetailYOffset), 10f, ModernHudTheme.TextGray);
            _strDetail2Text = CreateText(new Vector2(25f, s_statRowY[0] + statDetailYOffset + 16f), 10f, ModernHudTheme.TextGray);

            _agiDetail1Text = CreateText(new Vector2(25f, s_statRowY[1] + statDetailYOffset), 10f, ModernHudTheme.TextGray);
            _agiDetail2Text = CreateText(new Vector2(25f, s_statRowY[1] + statDetailYOffset + 16f), 10f, ModernHudTheme.TextGray);
            _agiDetail3Text = CreateText(new Vector2(25f, s_statRowY[1] + statDetailYOffset + 32f), 10f, ModernHudTheme.TextGray);

            _vitDetail1Text = CreateText(new Vector2(25f, s_statRowY[2] + statDetailYOffset), 10f, ModernHudTheme.TextGray);
            _vitDetail2Text = CreateText(new Vector2(25f, s_statRowY[2] + statDetailYOffset + 16f), 10f, ModernHudTheme.TextGray);

            _eneDetail1Text = CreateText(new Vector2(25f, s_statRowY[3] + statDetailYOffset), 10f, ModernHudTheme.TextGray);
            _eneDetail2Text = CreateText(new Vector2(25f, s_statRowY[3] + statDetailYOffset + 16f), 10f, ModernHudTheme.TextGray);
            _eneDetail3Text = CreateText(new Vector2(25f, s_statRowY[3] + statDetailYOffset + 32f), 10f, ModernHudTheme.TextGray);

            _pvmInfo1Text = CreateText(new Vector2(25f, s_statRowY[4] + 18f), 10f, ModernHudTheme.Warning);
            _pvmInfo2Text = CreateText(new Vector2(25f, s_statRowY[4] + 35f), 10f, ModernHudTheme.Warning);

            // Stat increase buttons
            for (int i = 0; i < BTN_STAT_COUNT; i++)
            {
                int statIndex = i;
                var bounds = IsSeason6
                    ? new Rectangle(WINDOW_WIDTH - 80, (int)(s_statRowY[i] - 8f), 54, 28)
                    : new Rectangle(WINDOW_WIDTH - 70, (int)(s_statRowY[i] - 2f), 16, 15);

                Rectangle? normal = null;
                Rectangle? hover = null;
                Rectangle? pressed = null;
                if (!IsSeason6 && _statIncreaseButtonTexture != null)
                {
                    int frameCount = DetermineFrameCount(_statIncreaseButtonTexture);
                    int frameHeight = Math.Max(1, _statIncreaseButtonTexture.Height / frameCount);
                    normal = new Rectangle(0, 0, _statIncreaseButtonTexture.Width, frameHeight);
                    if (frameCount > 1)
                    {
                        hover = new Rectangle(0, frameHeight, _statIncreaseButtonTexture.Width, frameHeight);
                    }
                    if (frameCount > 2)
                    {
                        pressed = new Rectangle(0, frameHeight * 2, _statIncreaseButtonTexture.Width, frameHeight);
                    }
                    else
                    {
                        pressed = hover;
                    }
                    bounds.Width = _statIncreaseButtonTexture.Width;
                    bounds.Height = frameHeight;
                }

                _statButtons[i] = CreateButton(bounds, IsSeason6 ? null : _statIncreaseButtonTexture, normal, hover, pressed, () => OnStatButtonClicked(statIndex, _statAddStep));
            }

            // Bottom buttons
            _exitButton = CreateButton(CreateBottomBounds(20, _buttonExitTexture), _buttonExitTexture, CreateButtonFrames(_buttonExitTexture, out var exitHover, out var exitPressed), exitHover, exitPressed, () =>
            {
                Visible = false;
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
            });

            _questButton = CreateButton(CreateBottomBounds(70, _buttonQuestTexture), _buttonQuestTexture, CreateButtonFrames(_buttonQuestTexture, out var questHover, out var questPressed), questHover, questPressed, () =>
            {
                _logger.LogInformation("Quest button clicked.");
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
            });

            _petButton = CreateButton(CreateBottomBounds(120, _buttonPetTexture), _buttonPetTexture, CreateButtonFrames(_buttonPetTexture, out var petHover, out var petPressed), petHover, petPressed, () =>
            {
                _logger.LogInformation("Pet button clicked.");
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
            });

            _masterButton = CreateButton(CreateBottomBounds(170, _buttonMasterTexture), _buttonMasterTexture, CreateButtonFrames(_buttonMasterTexture, out var masterHover, out var masterPressed), masterHover, masterPressed, () =>
            {
                _logger.LogInformation("Master Level button clicked.");
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
            });
        }

        private CharacterInfoTextEntry CreateText(Vector2 basePosition, float fontSize, Color color, TextAlignment alignment = TextAlignment.Left)
        {
            float fontScale = fontSize / Constants.BASE_FONT_SIZE;
            var entry = new CharacterInfoTextEntry(basePosition, fontScale, color, alignment);
            _texts.Add(entry);
            return entry;
        }

        private static Rectangle CreateBottomBounds(int xOffset, Texture2D texture)
        {
            if (texture == null)
            {
                return new Rectangle(xOffset, WINDOW_HEIGHT - 40, 36, 29);
            }

            int frameHeight = texture.Height / 2;
            if (frameHeight <= 0)
            {
                frameHeight = texture.Height;
            }

            return new Rectangle(xOffset, WINDOW_HEIGHT - frameHeight - 11, texture.Width, frameHeight);
        }

        private static Rectangle? CreateButtonFrames(Texture2D texture, out Rectangle? hover, out Rectangle? pressed)
        {
            hover = null;
            pressed = null;

            if (texture == null)
            {
                return null;
            }

            int frameCount = DetermineFrameCount(texture);
            int frameHeight = Math.Max(1, texture.Height / frameCount);

            if (frameHeight <= 0)
            {
                frameHeight = texture.Height;
            }

            var normal = new Rectangle(0, 0, texture.Width, frameHeight);

            if (texture.Height >= frameHeight * 2)
            {
                hover = new Rectangle(0, frameHeight, texture.Width, frameHeight);
            }

            if (texture.Height >= frameHeight * 3)
            {
                pressed = new Rectangle(0, frameHeight * 2, texture.Width, frameHeight);
            }
            else
            {
                pressed = hover;
            }

            return normal;
        }

        private static int DetermineFrameCount(Texture2D texture)
        {
            if (texture == null)
            {
                return 1;
            }

            if (texture.Height % 3 == 0)
            {
                return 3;
            }

            if (texture.Height % 2 == 0)
            {
                return 2;
            }

            return 1;
        }

        private CharacterInfoButton CreateButton(Rectangle baseBounds, Texture2D texture, Rectangle? normalRect, Rectangle? hoverRect, Rectangle? pressedRect, Action onClick)
        {
            if (normalRect.HasValue)
            {
                baseBounds.Width = normalRect.Value.Width;
                baseBounds.Height = normalRect.Value.Height;
            }

            var button = new CharacterInfoButton(baseBounds, texture, normalRect, hoverRect, pressedRect, onClick);
            _buttons.Add(button);
            return button;
        }

        private static float GetStatBoxLeft()
        {
            float value = (WINDOW_WIDTH - STAT_BOX_WIDTH) / 2f - 40f;
            return value < 10f ? 15f : value;
        }

        private void InvalidateStaticSurface()
        {
            _staticSurfaceDirty = true;
        }

        private void EnsureStaticSurface()
        {
            if (!_staticSurfaceDirty && _staticSurface != null && !_staticSurface.IsDisposed)
            {
                return;
            }

            var graphicsDevice = GraphicsManager.Instance.GraphicsDevice;
            if (graphicsDevice == null)
            {
                return;
            }

            Client.Main.Graphics.UiRenderTargetPool.Return(_staticSurface);
            _staticSurface = Client.Main.Graphics.UiRenderTargetPool.Rent(graphicsDevice, WINDOW_WIDTH, WINDOW_HEIGHT);

            var previousTargets = graphicsDevice.GetRenderTargets();
            graphicsDevice.SetRenderTarget(_staticSurface);
            graphicsDevice.Clear(Color.Transparent);

            var spriteBatch = GraphicsManager.Instance.Sprite;
            using (new SpriteBatchScope(spriteBatch, SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp))
            {
                DrawStaticElements(spriteBatch);
            }

            graphicsDevice.SetRenderTargets(previousTargets);
            _staticSurfaceDirty = false;
        }

        private void DrawStaticElements(SpriteBatch spriteBatch)
        {
            Texture2D pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null)
            {
                return;
            }

            if (IsSeason6)
            {
                DrawSeason6StaticElements(spriteBatch);
                return;
            }

            Rectangle window = new(0, 0, WINDOW_WIDTH, WINDOW_HEIGHT);
            spriteBatch.Draw(pixel, window, ModernHudTheme.BorderOuter);
            UiDrawHelper.DrawVerticalGradient(
                spriteBatch,
                new Rectangle(2, 2, WINDOW_WIDTH - 4, WINDOW_HEIGHT - 4),
                ModernHudTheme.BgDark,
                ModernHudTheme.BgDarkest);
            UiDrawHelper.DrawCornerAccents(spriteBatch, window, ModernHudTheme.Accent * 0.4f);

            DrawModernPanel(spriteBatch, new Rectangle(8, 6, WINDOW_WIDTH - 16, 40), ModernHudTheme.BgMid, true);
            spriteBatch.Draw(pixel, new Rectangle(20, 8, WINDOW_WIDTH - 40, 2), ModernHudTheme.Accent * 0.8f);
            UiDrawHelper.DrawHorizontalGradient(spriteBatch, new Rectangle(20, 47, 120, 1), Color.Transparent, ModernHudTheme.BorderInner);
            UiDrawHelper.DrawHorizontalGradient(spriteBatch, new Rectangle(140, 47, 120, 1), ModernHudTheme.BorderInner, Color.Transparent);

            DrawModernPanel(spriteBatch, new Rectangle(14, 53, WINDOW_WIDTH - 28, 78), ModernHudTheme.BgMid);
            spriteBatch.Draw(pixel, new Rectangle(18, 58, 2, 68), ModernHudTheme.Secondary * 0.65f);

            for (int i = 0; i < BTN_STAT_COUNT; i++)
            {
                int rowTop = (int)s_statRowY[i] - 5;
                int rowBottom = i + 1 < BTN_STAT_COUNT ? (int)s_statRowY[i + 1] - 8 : 466;
                Rectangle row = new(14, rowTop, WINDOW_WIDTH - 28, Math.Max(48, rowBottom - rowTop));
                DrawModernPanel(spriteBatch, row, ModernHudTheme.SlotBg);
                spriteBatch.Draw(pixel, new Rectangle(row.X + 4, row.Y + 5, 2, row.Height - 10), ModernHudTheme.AccentDim * 0.8f);
                spriteBatch.Draw(pixel, new Rectangle(row.X + 10, (int)s_statRowY[i] + 13, row.Width - 20, 1), ModernHudTheme.BorderInner * 0.35f);
            }

            DrawModernPanel(spriteBatch, new Rectangle(14, 472, WINDOW_WIDTH - 28, 38), ModernHudTheme.BgMid);

            SpriteFont font = GraphicsManager.Instance.Font;
            if (font == null)
            {
                return;
            }

            float labelScale = 10f / Constants.BASE_FONT_SIZE;
            for (int i = 0; i < BTN_STAT_COUNT; i++)
            {
                string label = i == BTN_STAT_COUNT - 1 && !_lastIsDarkLordFamily
                    ? "COMBAT"
                    : s_statShortNames[i];
                Vector2 position = new(23f, s_statRowY[i] - 1f);
                spriteBatch.DrawString(font, label, position + Vector2.One, Color.Black * 0.6f,
                    0f, Vector2.Zero, labelScale, SpriteEffects.None, 0f);
                spriteBatch.DrawString(font, label, position, ModernHudTheme.TextGold,
                    0f, Vector2.Zero, labelScale, SpriteEffects.None, 0f);
            }
        }

        private void DrawSeason6StaticElements(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            var window = new Rectangle(0, 0, WINDOW_WIDTH, WINDOW_HEIGHT);
            if (IsUsableTexture(_s6Panel))
                spriteBatch.Draw(_s6Panel, window, Color.White);
            else
            {
                spriteBatch.Draw(pixel, window, ModernHudTheme.BorderOuter);
                UiDrawHelper.DrawVerticalGradient(spriteBatch, new Rectangle(2, 2, WINDOW_WIDTH - 4, WINDOW_HEIGHT - 4),
                    ModernHudTheme.BgDark, ModernHudTheme.BgDarkest);
            }

            if (IsUsableTexture(_s6Rect))
            {
                DrawNineSlice(spriteBatch, _s6Rect,
                    new Rectangle(CharacterLayout.CardX, CharacterLayout.HeaderY, CharacterLayout.CardW, CharacterLayout.HeaderH));
                DrawNineSlice(spriteBatch, _s6Rect,
                    new Rectangle(CharacterLayout.CardX, CharacterLayout.PointsY, CharacterLayout.CardW, CharacterLayout.PointsH));
                DrawNineSlice(spriteBatch, _s6Rect,
                    new Rectangle(CharacterLayout.CardX, CharacterLayout.StatsY, CharacterLayout.CardW, CharacterLayout.StatsH));
            }
            else
            {
                DrawCharacterCard(spriteBatch, new Rectangle(CharacterLayout.CardX, CharacterLayout.HeaderY, CharacterLayout.CardW, CharacterLayout.HeaderH));
                DrawCharacterCard(spriteBatch, new Rectangle(CharacterLayout.CardX, CharacterLayout.PointsY, CharacterLayout.CardW, CharacterLayout.PointsH));
                DrawCharacterCard(spriteBatch, new Rectangle(CharacterLayout.CardX, CharacterLayout.StatsY, CharacterLayout.CardW, CharacterLayout.StatsH));
            }

            if (IsUsableTexture(_s6DarkCard))
                spriteBatch.Draw(_s6DarkCard, new Rectangle(CharacterLayout.CardX + 4, CharacterLayout.StatsY + 4,
                    CharacterLayout.CardW - 8, CharacterLayout.StatsH - 8), Color.White);
        }

        private void DrawCharacterCard(SpriteBatch spriteBatch, Rectangle rect)
        {
            UiDrawHelper.DrawPanel(spriteBatch, rect, ModernHudTheme.BgMid,
                ModernHudTheme.BorderInner, ModernHudTheme.BorderOuter,
                ModernHudTheme.BorderHighlight * 0.25f);
        }

        private static bool IsUsableTexture(Texture2D texture)
            => texture != null && !texture.IsDisposed;

        private static void DrawNineSlice(SpriteBatch spriteBatch, Texture2D texture, Rectangle destination, int margin = 8)
        {
            if (!IsUsableTexture(texture) || destination.Width <= margin * 2 || destination.Height <= margin * 2)
            {
                if (IsUsableTexture(texture)) spriteBatch.Draw(texture, destination, Color.White);
                return;
            }

            int sw = texture.Width - margin * 2;
            int sh = texture.Height - margin * 2;
            int dw = destination.Width - margin * 2;
            int dh = destination.Height - margin * 2;
            spriteBatch.Draw(texture, new Rectangle(destination.X, destination.Y, margin, margin), new Rectangle(0, 0, margin, margin), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.Right - margin, destination.Y, margin, margin), new Rectangle(texture.Width - margin, 0, margin, margin), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.X, destination.Bottom - margin, margin, margin), new Rectangle(0, texture.Height - margin, margin, margin), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.Right - margin, destination.Bottom - margin, margin, margin), new Rectangle(texture.Width - margin, texture.Height - margin, margin, margin), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.X + margin, destination.Y, dw, margin), new Rectangle(margin, 0, sw, margin), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.X + margin, destination.Bottom - margin, dw, margin), new Rectangle(margin, texture.Height - margin, sw, margin), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.X, destination.Y + margin, margin, dh), new Rectangle(0, margin, margin, sh), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.Right - margin, destination.Y + margin, margin, dh), new Rectangle(texture.Width - margin, margin, margin, sh), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.X + margin, destination.Y + margin, dw, dh), new Rectangle(margin, margin, sw, sh), Color.White);
        }

        private static void DrawModernPanel(SpriteBatch spriteBatch, Rectangle rectangle, Color background, bool glow = false)
        {
            UiDrawHelper.DrawPanel(
                spriteBatch,
                rectangle,
                background,
                ModernHudTheme.BorderInner,
                ModernHudTheme.BorderOuter,
                ModernHudTheme.BorderHighlight * 0.3f,
                glow,
                glow ? ModernHudTheme.Accent * 0.12f : null);
        }

        public override void Update(GameTime gameTime)
        {
            if (!Visible)
            {
                _wasVisible = false;
                return;
            }

            if (!_wasVisible)
            {
                _wasVisible = true;
                _pressedButtonIndex = -1;
                _hoveredButtonIndex = -1;
                _ornatePressedPlus = -1;
                _ornateHoldElapsed = 0f;
                _ornateHoldRepeatTimer = 0f;
                _hasCachedSnapshot = false;
                _equipmentBonusesDirty = true;
                if (!IsSeason6)
                {
                    _ = S6ClassicFrame.EnsureLoadedAsync();
                    DockForS6Layout();
                }
                BringToFront();
            }

            if (MuGame.Instance.Keyboard.IsKeyDown(Keys.Escape) &&
                MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Escape))
            {
                HideWindow();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                return;
            }

            base.Update(gameTime);

            UpdateDisplayData();
            HandleButtonInput(gameTime);
            UpdateDisplayData();
        }

        private Rectangle GetSeason6StepRect(int stepIndex, float controlScale)
        {
            const int stepWidth = 68;
            const int stepHeight = 26;
            const int gap = 6;
            int totalW = StatAddSteps.Length * stepWidth + (StatAddSteps.Length - 1) * gap;
            int startX = CharacterLayout.CardX + (CharacterLayout.CardW - totalW) / 2;
            int baseX = startX + stepIndex * (stepWidth + gap);
            int baseY = CharacterLayout.PointsY + CharacterLayout.PointsH - stepHeight - 6;
            return new Rectangle(
                DisplayRectangle.X + (int)MathF.Round(baseX * controlScale),
                DisplayRectangle.Y + (int)MathF.Round(baseY * controlScale),
                Math.Max(1, (int)MathF.Round(stepWidth * controlScale)),
                Math.Max(1, (int)MathF.Round(stepHeight * controlScale)));
        }

        private void HandleButtonInput(GameTime gameTime)
        {
            if (!IsSeason6)
            {
                HandleOrnateInput(gameTime);
                return;
            }

            var mouseState = MuGame.Instance.UiMouseState;
            var prevMouseState = MuGame.Instance.PrevUiMouseState;
            var mousePosition = PointerForHitTest(mouseState.Position);

            bool leftPressed = mouseState.LeftButton == ButtonState.Pressed;
            bool leftJustPressed = leftPressed && prevMouseState.LeftButton == ButtonState.Released;
            bool leftJustReleased = mouseState.LeftButton == ButtonState.Released && prevMouseState.LeftButton == ButtonState.Pressed;
            if (leftJustPressed && DisplayRectangle.Contains(mousePosition))
            {
                BringToFront();
            }
            float controlScale = Scale;
            _closeHovered = GetHeaderCloseRectangle(controlScale).Contains(mousePosition);

            if (leftJustReleased && _closeHovered)
            {
                HideWindow();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                return;
            }

            // Season 6 batch step selector (+1 / +10 / +50 / +100)
            _s6HoveredStep = -1;
            if (_characterState?.LevelUpPoints > 0)
            {
                for (int s = 0; s < StatAddSteps.Length; s++)
                {
                    if (GetSeason6StepRect(s, controlScale).Contains(mousePosition))
                    {
                        _s6HoveredStep = s;
                        if (leftJustPressed)
                        {
                            _statAddStep = StatAddSteps[s];
                            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                            return;
                        }
                        break;
                    }
                }
            }

            _hoveredButtonIndex = -1;

            for (int i = 0; i < _buttons.Count; i++)
            {
                var button = _buttons[i];
                if (!button.Visible)
                {
                    continue;
                }

                Rectangle destRect = GetButtonRectangle(button, controlScale);
                bool hovered = InflateHitRect(destRect, 4).Contains(mousePosition);

                if (hovered)
                {
                    _hoveredButtonIndex = i;
                    if (leftJustPressed)
                    {
                        _pressedButtonIndex = i;
                    }

                    if (leftJustReleased && _pressedButtonIndex == i && button.Enabled)
                    {
                        button.OnClick?.Invoke();
                    }
                }
            }

            if (!leftPressed)
            {
                _pressedButtonIndex = -1;
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible)
            {
                return;
            }

            var font = GraphicsManager.Instance.Font;
            if (font == null)
            {
                return;
            }

            if (IsSeason6)
                EnsureStaticSurface();

            var spriteBatch = GraphicsManager.Instance.Sprite;
            SpriteBatchScope? scope = null;
            if (!SpriteBatchScope.BatchIsBegun)
            {
                scope = new SpriteBatchScope(spriteBatch, SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, transform: UiScaler.SpriteTransform);
            }

            try
            {
                if (!IsSeason6)
                {
                    using (UiScaler.PushLocalScale(DisplayRectangle.Location.ToVector2(), Scale))
                    using (new SpriteBatchScope(spriteBatch, SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp,
                               transform: UiScaler.SpriteTransform))
                    {
                        DrawOrnate(spriteBatch);
                    }
                    return;
                }

                if (_staticSurface != null && !_staticSurface.IsDisposed)
                {
                    spriteBatch.Draw(_staticSurface, DisplayRectangle, Color.White * Alpha);
                }

                DrawTexts(spriteBatch, font);
                DrawButtons(spriteBatch);
                DrawHeaderCloseButton(spriteBatch);
            }
            finally
            {
                scope?.Dispose();
            }
        }

        private void DrawTexts(SpriteBatch spriteBatch, SpriteFont font)
        {
            float controlScale = Scale;
            Vector2 basePosition = DisplayRectangle.Location.ToVector2();

            foreach (var entry in _texts)
            {
                if (!entry.Visible || string.IsNullOrEmpty(entry.Text))
                {
                    continue;
                }

                float textScale = entry.FontScale * controlScale;
                Vector2 pos = basePosition + entry.BasePosition * controlScale;
                Vector2 size = font.MeasureString(entry.Text) * textScale;

                switch (entry.Alignment)
                {
                    case TextAlignment.Center:
                        pos.X -= size.X * 0.5f;
                        break;
                    case TextAlignment.Right:
                        pos.X -= size.X;
                        break;
                }

                spriteBatch.DrawString(font, entry.Text, pos + Vector2.One * controlScale, Color.Black * (0.65f * Alpha),
                    0f, Vector2.Zero, textScale, SpriteEffects.None, 0f);
                spriteBatch.DrawString(font, entry.Text, pos, entry.Color * Alpha,
                    0f, Vector2.Zero, textScale, SpriteEffects.None, 0f);
            }
        }

        private void DrawButtons(SpriteBatch spriteBatch)
        {
            float controlScale = Scale;
            if (IsSeason6)
            {
                if (_characterState?.LevelUpPoints > 0)
                {
                    for (int s = 0; s < StatAddSteps.Length; s++)
                    {
                        Rectangle stepRect = GetSeason6StepRect(s, controlScale);
                        bool selected = _statAddStep == StatAddSteps[s];
                        bool hovered = _s6HoveredStep == s;
                        UiDrawHelper.DrawPanel(spriteBatch, stepRect,
                            selected ? ModernHudTheme.AccentDim : (hovered ? ModernHudTheme.BgLighter : ModernHudTheme.BgDark),
                            selected ? ModernHudTheme.Accent : (hovered ? ModernHudTheme.BorderHighlight : ModernHudTheme.BorderInner),
                            ModernHudTheme.BorderOuter);
                        if (GraphicsManager.Instance.Font != null)
                        {
                            string stepLabel = $"+{StatAddSteps[s]}";
                            float scale = 0.36f * controlScale;
                            Vector2 size = GraphicsManager.Instance.Font.MeasureString(stepLabel) * scale;
                            Vector2 pos = new(stepRect.Center.X - size.X / 2f, stepRect.Center.Y - size.Y / 2f);
                            spriteBatch.DrawString(GraphicsManager.Instance.Font, stepLabel, pos,
                                selected ? ModernHudTheme.TextWhite : ModernHudTheme.TextGold,
                                0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                        }
                    }
                }

                string plusLabel = $"+{_statAddStep}";
                for (int i = 0; i < BTN_STAT_COUNT; i++)
                {
                    var button = _buttons[i];
                    if (!button.Visible)
                        continue;

                    Rectangle rect = GetButtonRectangle(button, controlScale);
                    bool highlighted = (_hoveredButtonIndex == i || _pressedButtonIndex == i) && button.Enabled;
                    UiDrawHelper.DrawPanel(spriteBatch, rect,
                        highlighted ? ModernHudTheme.AccentDim : ModernHudTheme.BgLight,
                        highlighted ? ModernHudTheme.Accent : ModernHudTheme.BorderInner,
                        ModernHudTheme.BorderOuter);
                    if (GraphicsManager.Instance.Font != null)
                    {
                        float scale = 0.38f * controlScale;
                        Vector2 size = GraphicsManager.Instance.Font.MeasureString(plusLabel) * scale;
                        Vector2 pos = new(rect.Center.X - size.X / 2f, rect.Center.Y - size.Y / 2f);
                        spriteBatch.DrawString(GraphicsManager.Instance.Font, plusLabel, pos,
                            highlighted ? ModernHudTheme.TextWhite : ModernHudTheme.TextGold,
                            0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                    }
                }

                return;
            }

            for (int i = 0; i < _buttons.Count; i++)
            {
                var button = _buttons[i];
                if (!button.Visible)
                {
                    continue;
                }

                Rectangle destRect = GetButtonRectangle(button, controlScale);
                Rectangle panelRect = new(destRect.X - 2, destRect.Y - 2, destRect.Width + 4, destRect.Height + 4);
                bool highlighted = (_hoveredButtonIndex == i || _pressedButtonIndex == i) && button.Enabled;
                UiDrawHelper.DrawVerticalGradient(
                    spriteBatch,
                    panelRect,
                    highlighted ? ModernHudTheme.BgLighter : ModernHudTheme.BgLight,
                    ModernHudTheme.BgDarkest);
                UiDrawHelper.DrawBorder(
                    spriteBatch,
                    panelRect,
                    highlighted ? ModernHudTheme.Accent : ModernHudTheme.BorderInner);
                Rectangle? sourceRect = button.NormalRect;
                if (_pressedButtonIndex == i && button.Enabled && button.PressedRect.HasValue)
                {
                    sourceRect = button.PressedRect;
                }
                else if (_hoveredButtonIndex == i && button.Enabled && button.HoverRect.HasValue)
                {
                    sourceRect = button.HoverRect;
                }

                Color baseColor = button.Enabled ? Color.White : new Color(120, 120, 120);
                if (_pressedButtonIndex == i && button.Enabled)
                {
                    baseColor = new Color(200, 200, 180);
                }
                else if (_hoveredButtonIndex == i && button.Enabled)
                {
                    baseColor = new Color(240, 240, 200);
                }

                baseColor *= Alpha;

                if (button.Texture != null)
                {
                    spriteBatch.Draw(button.Texture, destRect, sourceRect, baseColor);
                }
                else if (_hoveredButtonIndex == i || _pressedButtonIndex == i)
                {
                    var overlayColor = _pressedButtonIndex == i
                        ? new Color(200, 200, 180, 200)
                        : new Color(240, 240, 200, 160);
                    spriteBatch.Draw(GraphicsManager.Instance.Pixel, destRect, overlayColor * Alpha);
                }
            }
        }

        private void DrawHeaderCloseButton(SpriteBatch spriteBatch)
        {
            if (IsSeason6 && IsUsableTexture(_s6Close))
            {
                spriteBatch.Draw(_s6Close, GetHeaderCloseRectangle(Scale), Color.White * Alpha);
                return;
            }

            Rectangle rectangle = GetHeaderCloseRectangle(Scale);
            Texture2D pixel = GraphicsManager.Instance.Pixel;
            SpriteFont font = GraphicsManager.Instance.Font;
            if (pixel == null || font == null)
            {
                return;
            }

            spriteBatch.Draw(pixel, rectangle, (_closeHovered ? ModernHudTheme.Danger : ModernHudTheme.BgLight) * Alpha);
            UiDrawHelper.DrawBorder(
                spriteBatch,
                rectangle,
                (_closeHovered ? ModernHudTheme.Danger : ModernHudTheme.BorderInner) * Alpha);

            const float baseScale = 0.38f;
            float textScale = baseScale * Scale;
            Vector2 size = font.MeasureString("X") * textScale;
            Vector2 position = new(
                rectangle.X + (rectangle.Width - size.X) / 2f,
                rectangle.Y + (rectangle.Height - size.Y) / 2f);
            spriteBatch.DrawString(font, "X", position + Vector2.One, Color.Black * (0.65f * Alpha),
                0f, Vector2.Zero, textScale, SpriteEffects.None, 0f);
            spriteBatch.DrawString(font, "X", position, ModernHudTheme.TextWhite * Alpha,
                0f, Vector2.Zero, textScale, SpriteEffects.None, 0f);
        }

        private Rectangle GetButtonRectangle(CharacterInfoButton button, float controlScale)
        {
            var baseRect = button.BaseBounds;
            int x = DisplayRectangle.X + (int)MathF.Round(baseRect.X * controlScale);
            int y = DisplayRectangle.Y + (int)MathF.Round(baseRect.Y * controlScale);
            int width = (int)MathF.Round(button.FrameSize.X * controlScale);
            int height = (int)MathF.Round(button.FrameSize.Y * controlScale);
            return new Rectangle(x, y, width, height);
        }

        private Rectangle GetHeaderCloseRectangle(float controlScale)
        {
            if (IsSeason6)
            {
                return new Rectangle(
                    DisplayRectangle.X + (int)MathF.Round(CharacterLayout.CloseX * controlScale),
                    DisplayRectangle.Y + (int)MathF.Round(CharacterLayout.CloseY * controlScale),
                    Math.Max(16, (int)MathF.Round(CharacterLayout.CloseW * controlScale)),
                    Math.Max(16, (int)MathF.Round(CharacterLayout.CloseH * controlScale)));
            }

            return new Rectangle(
                DisplayRectangle.X + (int)MathF.Round((WINDOW_WIDTH - 34) * controlScale),
                DisplayRectangle.Y + (int)MathF.Round(12f * controlScale),
                Math.Max(16, (int)MathF.Round(20f * controlScale)),
                Math.Max(16, (int)MathF.Round(20f * controlScale)));
        }

        private void OnAttackSpeedsChanged()
        {
            // Attack speeds changed - invalidate cached snapshot to force UI refresh
            _hasCachedSnapshot = false;
            _equipmentBonusesDirty = true;
        }

        private void OnInventoryChanged()
        {
            // Equipment changed (equip/unequip/repair) - recompute item defense/attack/magic bonuses immediately
            _equipmentBonusesDirty = true;
            _hasCachedSnapshot = false;
        }

        private void OnActiveBuffsChanged()
        {
            _hasCachedSnapshot = false;
        }

        private void UpdateDisplayData()
        {
            var currentNetwork = MuGame.Network;
            if (currentNetwork != null && !ReferenceEquals(_networkManager, currentNetwork))
            {
                _networkManager = currentNetwork;
                _characterState = _networkManager.GetCharacterState();
                _hasCachedSnapshot = false;
                _equipmentBonusesDirty = true;
            }

            if (_characterState == null)
            {
                _networkManager ??= MuGame.Network;
                _characterState = _networkManager?.GetCharacterState();
            }

            if (_characterState == null)
            {
                return;
            }

            EnsureCharacterStateSubscribed(_characterState);

            if (_equipmentBonusesDirty ||
                _equipmentBonusesLevel != _characterState.Level ||
                _equipmentBonusesClass != _characterState.Class)
            {
                _cachedEquipmentBonuses = ComputeEquipmentBonuses(_characterState);
                _equipmentBonusesLevel = _characterState.Level;
                _equipmentBonusesClass = _characterState.Class;
                _equipmentBonusesDirty = false;
            }

            var snapshot = CharacterInfoSnapshot.Create(_characterState, _cachedEquipmentBonuses);
            if (_hasCachedSnapshot && snapshot.Equals(_cachedSnapshot))
            {
                return;
            }

            ApplySnapshot(snapshot);
            _cachedSnapshot = snapshot;
            _hasCachedSnapshot = true;
        }

        private void ApplySnapshot(CharacterInfoSnapshot snapshot)
        {
            // Check if class family changed - need to redraw static surface
            bool isDarkLordFamily = snapshot.IsDarkLordFamily;
            if (isDarkLordFamily != _lastIsDarkLordFamily)
            {
                _lastIsDarkLordFamily = isDarkLordFamily;
                InvalidateStaticSurface();
            }

            _nameText.Text = snapshot.Name;
            _classText.Text = $"({CharacterClassDatabase.GetClassName(snapshot.Class)})";

            if (snapshot.MasterLevel > 0)
            {
                _levelText.Text = $"Master Lv. {snapshot.MasterLevel}";
                _expText.Text = "----------";
                if (snapshot.MasterLevelUpPoints > 0)
                {
                    _statPointsText.Visible = true;
                    _statPointsText.Text = $"Points: {snapshot.MasterLevelUpPoints}";
                }
                else
                {
                    _statPointsText.Visible = false;
                    _statPointsText.Text = string.Empty;
                }
            }
            else
            {
                _levelText.Text = $"Level: {snapshot.Level}";
                _expText.Text = $"Exp: {snapshot.Experience} / {snapshot.ExperienceForNextLevel}";
                _statPointsText.Visible = snapshot.LevelUpPoints > 0;
                _statPointsText.Text = snapshot.LevelUpPoints > 0 ? $"Points: {snapshot.LevelUpPoints}" : string.Empty;
            }

            ushort usedFruitPoints = snapshot.Level > 9 ? snapshot.UsedFruitPoints : (ushort)0;
            ushort maxFruitPoints = snapshot.Level > 9 ? snapshot.MaxFruitPoints : (ushort)0;
            ushort usedNegativeFruitPoints = snapshot.Level > 9 ? snapshot.UsedNegativeFruitPoints : (ushort)0;
            ushort maxNegativeFruitPoints = snapshot.Level > 9 ? snapshot.MaxNegativeFruitPoints : (ushort)0;
            int positiveProbability = GetFruitProbability(usedFruitPoints, maxFruitPoints);
            int negativeProbability = GetFruitProbability(usedNegativeFruitPoints, maxNegativeFruitPoints);
            _fruitProbText.Text = $"[+]{positiveProbability}% | [-]{negativeProbability}%";
            _fruitStatsText.Text =
                $"Create {usedFruitPoints}/{maxFruitPoints} | " +
                $"Decrease {-usedNegativeFruitPoints}/{-maxNegativeFruitPoints}";

            for (int i = 0; i < BTN_STAT_COUNT; i++)
            {
                ushort baseValue = snapshot.GetBaseStat(i);
                ushort addedValue = snapshot.GetAddedStat(i);
                ushort total = (ushort)(baseValue + addedValue);
                _statValueTexts[i].Text = addedValue > 0 ? $"{baseValue}+{addedValue}" : total.ToString();
                _statValueTexts[i].Color = addedValue > 0 ? ModernHudTheme.SecondaryBright : ModernHudTheme.TextGold;
            }

            if (snapshot.HasPhysicalDamage)
            {
                _strDetail1Text.Visible = true;
                _strDetail1Text.Text = snapshot.BuffDamageBonus > 0
                    ? $"Attack Damage: {snapshot.PhysicalMin}~{snapshot.PhysicalMax} (+{snapshot.BuffDamageBonus})"
                    : $"Attack Damage: {snapshot.PhysicalMin}~{snapshot.PhysicalMax}";
                _strDetail2Text.Visible = true;
                _strDetail2Text.Text = $"Attack Speed: +{snapshot.AttackSpeed}";
            }
            else
            {
                ushort totalStr = (ushort)(snapshot.BaseStrength + snapshot.AddedStrength);
                _strDetail1Text.Visible = true;
                _strDetail1Text.Text = $"Strength: {totalStr}";
                _strDetail2Text.Visible = false;
                _strDetail2Text.Text = string.Empty;
            }

            _agiDetail1Text.Visible = true;
            _agiDetail1Text.Text = snapshot.BuffDefenseBonus > 0
                ? $"Defense: {snapshot.Defense} (+{snapshot.BuffDefenseBonus})"
                : $"Defense: {snapshot.Defense}";
            _agiDetail2Text.Visible = true;
            _agiDetail2Text.Text = $"Attack Rate: {snapshot.PvPAttackRate}%";
            _agiDetail3Text.Visible = true;
            _agiDetail3Text.Text = $"Defense Rate: {snapshot.PvPDefenseRate}%";

            _vitDetail1Text.Visible = true;
            _vitDetail1Text.Text = $"HP: {snapshot.CurrentHealth}/{snapshot.MaxHealth}";
            _vitDetail2Text.Visible = true;
            _vitDetail2Text.Text = $"SD: {snapshot.CurrentShield}/{snapshot.MaxShield}";

            if (snapshot.HasMagicalDamage)
            {
                _eneDetail1Text.Visible = true;
                _eneDetail1Text.Text = $"Wizardry Damage: {snapshot.MagicalMin}~{snapshot.MagicalMax}";
                _eneDetail2Text.Visible = true;
                _eneDetail2Text.Text = $"Mana: {snapshot.CurrentMana}/{snapshot.MaxMana}";
                _eneDetail3Text.Visible = true;
                _eneDetail3Text.Text = $"AG: {snapshot.CurrentAbility}/{snapshot.MaxAbility}";
            }
            else
            {
                _eneDetail1Text.Visible = true;
                _eneDetail1Text.Text = $"Mana: {snapshot.CurrentMana}/{snapshot.MaxMana}";
                _eneDetail2Text.Visible = true;
                _eneDetail2Text.Text = $"AG: {snapshot.CurrentAbility}/{snapshot.MaxAbility}";
                _eneDetail3Text.Visible = false;
                _eneDetail3Text.Text = string.Empty;
            }

            _pvmInfo1Text.Visible = true;
            _pvmInfo1Text.Text = $"PvM Attack Success Rate: {snapshot.PvMAttackRate}%";
            _pvmInfo2Text.Visible = true;
            _pvmInfo2Text.Text = $"PvM Defense Success Rate: {snapshot.PvMDefenseRate}%";

            // Show/hide Leadership (CMD) stat value text based on character class
            _statValueTexts[4].Visible = isDarkLordFamily;

            bool hasLevelUpPoints = snapshot.LevelUpPoints > 0;
            for (int i = 0; i < BTN_STAT_COUNT - 1; i++)
            {
                if (_statButtons[i] != null)
                {
                    _statButtons[i].Visible = hasLevelUpPoints;
                    _statButtons[i].Enabled = hasLevelUpPoints;
                }
            }

            // Leadership button visible only for Dark Lord family with available points
            if (_statButtons[4] != null)
            {
                _statButtons[4].Visible = isDarkLordFamily && hasLevelUpPoints;
                _statButtons[4].Enabled = isDarkLordFamily && hasLevelUpPoints;
            }

            if (_masterButton != null)
            {
                bool masterActive = snapshot.MasterLevel > 0 && snapshot.CanBeMaster;
                _masterButton.Visible = masterActive;
                _masterButton.Enabled = masterActive;
            }

            BuildOrnate(snapshot);

            _exitButton.Visible = true;
            _exitButton.Enabled = true;
            _questButton.Visible = true;
            _questButton.Enabled = true;
            _petButton.Visible = true;
            _petButton.Enabled = true;
        }

        private void OnStatButtonClicked(int statIndex) => OnStatButtonClicked(statIndex, _statAddStep);

        private void OnStatButtonClicked(int statIndex, int count)
        {
            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");

            var network = MuGame.Network ?? _networkManager;
            if (network != null)
            {
                _networkManager = network;
                _characterState ??= network.GetCharacterState();
            }

            if ((uint)statIndex >= BTN_STAT_COUNT || _characterState == null || _characterState.LevelUpPoints == 0)
            {
                return;
            }

            if (_networkManager == null || !_networkManager.IsConnected || _networkManager.CurrentState < ClientConnectionState.InGame)
            {
                _logger.LogWarning("Cannot increase stat: Not connected to game server or invalid state.");
                MessageWindow.Show("无法分配属性点：未连接服务器或未进入游戏。");
                return;
            }

            CharacterStatAttribute attributeToSend = statIndex switch
            {
                0 => CharacterStatAttribute.Strength,
                1 => CharacterStatAttribute.Agility,
                2 => CharacterStatAttribute.Vitality,
                3 => CharacterStatAttribute.Energy,
                4 => CharacterStatAttribute.Leadership,
                _ => CharacterStatAttribute.Strength
            };

            if (attributeToSend == CharacterStatAttribute.Leadership &&
                !(_characterState.Class == CharacterClassNumber.DarkLord || _characterState.Class == CharacterClassNumber.LordEmperor))
            {
                _logger.LogInformation("Cannot add Leadership points for non-Dark Lord character.");
                MessageWindow.Show("只有圣导师职业可以增加统率属性。");
                return;
            }

            var service = _networkManager.GetCharacterService();
            if (service == null)
            {
                _logger.LogError("CharacterService is null. Cannot send stat increase request.");
                MessageWindow.Show("内部错误：无法增加属性点。");
                return;
            }

            int requested = Math.Clamp(count, 1, 100);
            int toSend = Math.Min(requested, _characterState.LevelUpPoints);
            if (toSend <= 0)
            {
                return;
            }

            if (toSend == 1)
            {
                if (Volatile.Read(ref _statBatchInFlight) != 0)
                    return;
                _ = service.SendIncreaseCharacterStatPointRequestAsync(attributeToSend);
                _logger.LogInformation("Sent request to add point to {Attribute}.", attributeToSend);
                return;
            }

            if (Interlocked.CompareExchange(ref _statBatchInFlight, 1, 0) != 0)
            {
                return;
            }

            var activeNetwork = _networkManager;
            var activeState = _characterState;
            _ = Task.Run(async () =>
            {
                try
                {
                    for (int i = 0; i < toSend; i++)
                    {
                        if (!Visible || activeNetwork == null || !activeNetwork.IsConnected ||
                            activeNetwork.CurrentState < ClientConnectionState.InGame ||
                            activeState == null || activeState.LevelUpPoints == 0)
                        {
                            break;
                        }

                        var sendTask = service.SendIncreaseCharacterStatPointRequestAsync(attributeToSend);
                        var completed = await Task.WhenAny(sendTask, Task.Delay(1500)).ConfigureAwait(false);
                        if (completed != sendTask)
                        {
                            _logger.LogWarning("Timed out sending batch stat increase for {Attribute}.", attributeToSend);
                            break;
                        }
                        await sendTask.ConfigureAwait(false);

                        if (i + 1 < toSend)
                            await Task.Delay(12).ConfigureAwait(false);
                    }

                    // Brief settle delay so server replies update LevelUpPoints before the next batch starts.
                    await Task.Delay(60).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Batch stat increase aborted for {Attribute}.", attributeToSend);
                }
                finally
                {
                    Interlocked.Exchange(ref _statBatchInFlight, 0);
                }
            });
            _logger.LogInformation("Started batch stat add ({Count}) for {Attribute}.", toSend, attributeToSend);
        }

        private CharacterInfoTextEntry CreateText(Vector2 basePosition, float fontSize, Color color)
            => CreateText(basePosition, fontSize, color, TextAlignment.Left);

        public void ShowWindow()
        {
            Visible = true;
            _wasVisible = true;
            _pressedButtonIndex = -1;
            _hoveredButtonIndex = -1;
            _ornatePressedPlus = -1;
            _ornateHoldElapsed = 0f;
            _ornateHoldRepeatTimer = 0f;
            _hasCachedSnapshot = false;
            _equipmentBonusesDirty = true;
            UpdateDisplayData();

            if (!IsSeason6)
            {
                _ = S6ClassicFrame.EnsureLoadedAsync();
                DockForS6Layout();
            }
            else if (IsSeason6 && (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()) && X <= 24)
            {
                Point screen = UiScaler.VirtualSize;
                int w = (int)MathF.Round(ViewSize.X * Scale);
                int h = (int)MathF.Round(ViewSize.Y * Scale);
                X = Math.Max(12, (screen.X - w) / 2);
                Y = Math.Clamp((screen.Y - h) / 2, 24, Math.Max(24, screen.Y - h - 12));
            }

            InvalidateStaticSurface();
            BringToFront();
            SoundController.Instance.PlayBuffer("Sound/iCreateWindow.wav");
            if (Scene != null)
            {
                Scene.FocusControl = this;
            }
        }

        public void HideWindow()
        {
            Visible = false;
            _wasVisible = false;
            _ornatePressedPlus = -1;
            _s6PressedBottomBtn = -1;
            if (Scene != null && Scene.FocusControl == this)
            {
                Scene.FocusControl = null;
            }

            // Authentic S6 behavior: when Character Info closes, snap open Inventory back to the far right edge.
            if (!IsSeason6 && InventoryControl.Instance is { Visible: true } inv)
            {
                inv.DockForS6Layout();
            }
        }

        public override void Dispose()
        {
            if (_subscribedCharacterState != null)
            {
                _subscribedCharacterState.AttackSpeedsChanged -= OnAttackSpeedsChanged;
                _subscribedCharacterState.InventoryChanged -= OnInventoryChanged;
                _subscribedCharacterState.ActiveBuffsChanged -= OnActiveBuffsChanged;
                _subscribedCharacterState = null;
            }

            base.Dispose();
            Client.Main.Graphics.UiRenderTargetPool.Return(_staticSurface);
            _staticSurface = null;
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            if (Visible && !IsSeason6)
                DockForS6Layout();
            InvalidateStaticSurface();
        }

        protected override void OnThemeChanged(UiThemeChangedEventArgs e)
        {
            base.OnThemeChanged(e);
            Scale = 0.96f;
            ControlSize = new Point(WINDOW_WIDTH, WINDOW_HEIGHT);
            ViewSize = ControlSize;
            InitializeLayout();
            for (int i = 0; i < _texts.Count; i++)
            {
                CharacterInfoTextEntry entry = _texts[i];
                if (entry.Color == e.Previous.Palette.TextWhite)
                    entry.Color = e.Current.Palette.TextWhite;
                else if (entry.Color == e.Previous.Palette.TextGold)
                    entry.Color = e.Current.Palette.TextGold;
                else if (entry.Color == e.Previous.Palette.TextGray)
                    entry.Color = e.Current.Palette.TextGray;
                else if (entry.Color == e.Previous.Palette.SecondaryBright)
                    entry.Color = e.Current.Palette.SecondaryBright;
                else if (entry.Color == e.Previous.Palette.Warning)
                    entry.Color = e.Current.Palette.Warning;
            }
            if (IsSeason6)
            {
                _season6AssetsTask = null;
                _ = EnsureSeason6AssetsAsync();
            }
            else
            {
                _s6Panel = null;
                _s6Rect = null;
                _s6DarkCard = null;
                _s6Close = null;
                _season6AssetsTask = null;
                _ = EnsureModernAssetsAsync();
            }
            InvalidateStaticSurface();
        }

        private readonly struct EquipmentCombatBonuses
        {
            public readonly int ItemDefense;
            public readonly int AdditionalDefense;
            public readonly int FullSetDefenseBonusPercent;
            public readonly int ShieldDefenseRate;
            public readonly int AdditionalDefenseRate;
            public readonly int DefenseRatePercent;
            public readonly bool HasFullArmorSet;
            public readonly int WeaponPhysicalMin;
            public readonly int WeaponPhysicalMax;
            public readonly int AdditionalPhysicalDamage;
            public readonly int PhysicalDamagePercent;
            public readonly int StaffMagicPowerPercent;
            public readonly int AdditionalMagicalDamage;
            public readonly int MagicalDamagePercent;
            public readonly int PassiveCharmDefense;
            public readonly int PassiveCharmPhysicalDamage;
            public readonly int PassiveCharmMagicalDamage;
            public readonly int PassiveCharmSpeed;
            public readonly int PassiveCharmMaxSd;
            public readonly int PassiveCharmMaxAg;
            public readonly int SpecialEquipDefense;
            public readonly int SpecialEquipPhysicalDamage;
            public readonly int SpecialEquipMagicalDamage;
            public readonly int SpecialEquipSpeed;
            public readonly string PassiveCharmSummaryText;

            public EquipmentCombatBonuses(
                int itemDefense,
                int additionalDefense,
                int fullSetDefenseBonusPercent,
                int shieldDefenseRate,
                int additionalDefenseRate,
                int defenseRatePercent,
                bool hasFullArmorSet,
                int weaponPhysicalMin,
                int weaponPhysicalMax,
                int additionalPhysicalDamage,
                int physicalDamagePercent,
                int staffMagicPowerPercent,
                int additionalMagicalDamage,
                int magicalDamagePercent,
                int passiveCharmDefense = 0,
                int passiveCharmPhysicalDamage = 0,
                int passiveCharmMagicalDamage = 0,
                int passiveCharmSpeed = 0,
                int passiveCharmMaxSd = 0,
                int passiveCharmMaxAg = 0,
                int specialEquipDefense = 0,
                int specialEquipPhysicalDamage = 0,
                int specialEquipMagicalDamage = 0,
                int specialEquipSpeed = 0,
                string passiveCharmSummaryText = "")
            {
                ItemDefense = itemDefense;
                AdditionalDefense = additionalDefense;
                FullSetDefenseBonusPercent = fullSetDefenseBonusPercent;
                ShieldDefenseRate = shieldDefenseRate;
                AdditionalDefenseRate = additionalDefenseRate;
                DefenseRatePercent = defenseRatePercent;
                HasFullArmorSet = hasFullArmorSet;
                WeaponPhysicalMin = weaponPhysicalMin;
                WeaponPhysicalMax = weaponPhysicalMax;
                AdditionalPhysicalDamage = additionalPhysicalDamage;
                PhysicalDamagePercent = physicalDamagePercent;
                StaffMagicPowerPercent = staffMagicPowerPercent;
                AdditionalMagicalDamage = additionalMagicalDamage;
                MagicalDamagePercent = magicalDamagePercent;
                PassiveCharmDefense = passiveCharmDefense;
                PassiveCharmPhysicalDamage = passiveCharmPhysicalDamage;
                PassiveCharmMagicalDamage = passiveCharmMagicalDamage;
                PassiveCharmSpeed = passiveCharmSpeed;
                PassiveCharmMaxSd = passiveCharmMaxSd;
                PassiveCharmMaxAg = passiveCharmMaxAg;
                SpecialEquipDefense = specialEquipDefense;
                SpecialEquipPhysicalDamage = specialEquipPhysicalDamage;
                SpecialEquipMagicalDamage = specialEquipMagicalDamage;
                SpecialEquipSpeed = specialEquipSpeed;
                PassiveCharmSummaryText = passiveCharmSummaryText ?? string.Empty;
            }
        }

        private static EquipmentCombatBonuses ComputeEquipmentBonuses(CharacterState state)
        {
            if (state == null)
                return default;

            IReadOnlyDictionary<byte, byte[]> items;
            try
            {
                items = state.GetInventoryItems();
            }
            catch
            {
                return default;
            }

            if (items == null || items.Count == 0)
                return default;

            // Ensure "+Level/20" excellent options resolve against the current character level.
            ItemTooltipHero.SetCurrent(ItemTooltipHero.From(state));

            int itemDefense = 0;
            int additionalDefense = 0;
            int shieldDefenseRate = 0;
            int additionalDefenseRate = 0;
            int defenseRatePercent = 0;
            int additionalPhysicalDamage = 0;
            int physicalDamagePercent = 0;
            int staffMagicPowerPercent = 0;
            int additionalMagicalDamage = 0;
            int magicalDamagePercent = 0;
            int specialEquipDefense = 0;
            int specialEquipPhysicalDamage = 0;
            int specialEquipMagicalDamage = 0;
            int specialEquipSpeed = 0;

            int physWeaponCount = 0;
            int physMinSum = 0;
            int physMaxSum = 0;

            // Track armor slots 2..6 (Helm, Armor, Pants, Gloves, Boots) for full-set bonus detection.
            Span<int> armorSetIds = stackalloc int[5];
            Span<int> armorLevels = stackalloc int[5];
            for (int i = 0; i < 5; i++)
            {
                armorSetIds[i] = -1;
                armorLevels[i] = -1;
            }

            for (byte slot = 0; slot < 12; slot++)
            {
                if (!items.TryGetValue(slot, out var data) || data == null || data.Length == 0)
                    continue;

                var def = ItemDatabase.GetItemDefinition(data);
                if (def == null)
                    continue;

                byte durability = ItemDatabase.GetItemDurability(data);
                var invItem = new InventoryItem(def, Point.Zero, data, durability);
                var ip = SourceItemTooltip.CreateSourceItem(invItem);
                if (ip == null)
                    continue;

                // Defense from armor, shields, wings/capes, and pets/rings with defense.
                if (ip.Defense > 0)
                {
                    itemDefense += ip.Defense;
                }

                // Shield PvM defense success rate (SuccessfulBlocking).
                if (def.Group == 6 && ip.SuccessfulBlocking > 0)
                {
                    shieldDefenseRate += ip.SuccessfulBlocking;
                }

                // Track armor set pieces (slots 2..6 correspond to groups 7..11; broken durability=0 items do not count).
                if (durability > 0 && slot >= 2 && slot <= 6 && def.Group >= 7 && def.Group <= 11)
                {
                    int armorIdx = slot - 2;
                    armorSetIds[armorIdx] = def.Id;
                    armorLevels[armorIdx] = ip.Level;
                }

                // Weapon physical damage & staff wizardry rise (slots 0..1).
                if (slot <= 1 && def.Group >= 0 && def.Group <= 5)
                {
                    bool isAmmo = def.Group == 4 && (def.Id == 7 || def.Id == 15);
                    if (!isAmmo)
                    {
                        if (ip.DamageMin > 0 || ip.DamageMax > 0)
                        {
                            physWeaponCount++;
                            physMinSum += ip.DamageMin;
                            physMaxSum += ip.DamageMax;
                        }

                        if (def.Group == 5 && ip.MagicPower > staffMagicPowerPercent)
                        {
                            staffMagicPowerPercent = ip.MagicPower;
                        }
                    }
                }

                // Special equipped pets, transformation rings, War Banner Ring, and X-Shop jewelry
                // matching live OpenMU ItemBasePowerUpDefinition stats so the C-panel reflects them immediately.
                if (durability > 0 && def.Group == 13)
                {
                    switch (def.Id)
                    {
                        case 20 when ip.Level == 0 || ip.Level == 3: // Wizard's Ring / War Banner Ring
                            physicalDamagePercent += 10;
                            magicalDamagePercent += 10;
                            specialEquipSpeed += 10;
                            break;
                        case 64 when slot == 8: // Demon (+40% phys/wiz dmg, +10 speed)
                            physicalDamagePercent += 40;
                            magicalDamagePercent += 40;
                            specialEquipSpeed += 10;
                            break;
                        case 76 when slot is 10 or 11: // Panda Transformation Ring (+30 base dmg)
                            additionalPhysicalDamage += 30;
                            additionalMagicalDamage += 30;
                            specialEquipPhysicalDamage += 30;
                            specialEquipMagicalDamage += 30;
                            break;
                        case 80 when slot == 8: // Pet Panda (+50 Final Defense)
                        case 106 when slot == 8: // Pet Unicorn (+50 Final Defense)
                            specialEquipDefense += 50;
                            break;
                        case 109 when slot is 10 or 11: // Sapphire Ring (+5% wiz dmg)
                            magicalDamagePercent += 5;
                            break;
                        case 110 when slot is 10 or 11: // Ruby Ring (+5 speed)
                        case 113 when slot == 9: // Ruby Necklace (+5 speed)
                            specialEquipSpeed += 5;
                            break;
                        case 111 when slot is 10 or 11: // Topaz Ring (+20 phys/wiz dmg)
                            additionalPhysicalDamage += 20;
                            additionalMagicalDamage += 20;
                            specialEquipPhysicalDamage += 20;
                            specialEquipMagicalDamage += 20;
                            break;
                        case 112 when slot is 10 or 11: // Amethyst Ring (+20 wiz dmg)
                            additionalMagicalDamage += 20;
                            specialEquipMagicalDamage += 20;
                            break;
                        case 114 when slot == 9: // Emerald Necklace (+25 Final Defense, +10% PvM Defense Rate)
                            specialEquipDefense += 25;
                            defenseRatePercent += 10;
                            break;
                        case 122 when slot is 10 or 11: // Skeleton Transformation Ring (+40 base dmg)
                            additionalPhysicalDamage += 40;
                            additionalMagicalDamage += 40;
                            specialEquipPhysicalDamage += 40;
                            specialEquipMagicalDamage += 40;
                            break;
                        case 123 when slot == 8: // Pet Skeleton (+20% phys/wiz dmg, +10 speed)
                            physicalDamagePercent += 20;
                            magicalDamagePercent += 20;
                            specialEquipSpeed += 10;
                            break;
                    }
                }

                // Aggregate Jewel of Life / Excellent / Wing special options computed by SourceItemAttributes.
                int specialCount = Math.Min(ip.SpecialNum, SourceItem.MAX_ITEM_SPECIAL);
                for (int k = 0; k < specialCount; k++)
                {
                    int special = ip.Special[k];
                    int value = ip.SpecialValue[k];
                    switch (special)
                    {
                        case AT_IMPROVE_DEFENSE:
                            additionalDefense += value;
                            break;
                        case AT_IMPROVE_BLOCKING:
                            additionalDefenseRate += value;
                            break;
                        case AT_IMPROVE_BLOCKING_PERCENT:
                            defenseRatePercent += 10;
                            break;
                        case AT_IMPROVE_DAMAGE:
                        case AT_IMPROVE_DAMAGE_LEVEL:
                            additionalPhysicalDamage += value;
                            break;
                        case AT_IMPROVE_DAMAGE_PERCENT:
                            physicalDamagePercent += value;
                            break;
                        case AT_IMPROVE_MAGIC:
                        case AT_IMPROVE_MAGIC_LEVEL:
                            additionalMagicalDamage += value;
                            break;
                        case AT_IMPROVE_MAGIC_PERCENT:
                            magicalDamagePercent += value;
                            break;
                    }
                }
            }

            // Passive inventory charms (slots 12..203) take effect automatically while in bag, deduplicated by item id.
            var charmSummary = PassiveCharmHelper.Analyze(state);
            additionalPhysicalDamage += charmSummary.PhysicalDamageBonus;
            additionalMagicalDamage += charmSummary.MagicalDamageBonus;
            int passiveCharmDefense = charmSummary.DefenseBonus;

            // Dual-wielding two 1-handed weapons grants 55% of each weapon's damage (110% average) in Season 6.
            int weaponPhysicalMin = physWeaponCount >= 2 ? physMinSum * 55 / 100 : physMinSum;
            int weaponPhysicalMax = physWeaponCount >= 2 ? physMaxSum * 55 / 100 : physMaxSum;

            // Check full armor set bonus (MG has no helm slot; RF has no gloves slot).
            // Per Season 6 NewUICharacterInfoWindow.cpp:1287-1303 & OpenMU ArmorInitializerBase.cs:90,
            // MG/RF only receive full-set bonuses on 4-piece class sets (not 4 pieces of a 5-piece DW/DK set).
            bool isMagicGladiator = state.Class is CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster;
            bool isRageFighter = state.Class is CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster;
            bool requireHelm = !isMagicGladiator;
            bool requireGloves = !isRageFighter;

            int commonSetId = -1;
            int minSetLevel = int.MaxValue;
            bool hasFullArmorSet = true;
            for (int i = 0; i < 5; i++)
            {
                if (i == 0 && !requireHelm) continue;
                if (i == 3 && !requireGloves) continue;

                int pieceId = armorSetIds[i];
                if (pieceId < 0)
                {
                    hasFullArmorSet = false;
                    break;
                }

                if (commonSetId < 0)
                    commonSetId = pieceId;
                else if (commonSetId != pieceId)
                {
                    hasFullArmorSet = false;
                    break;
                }

                if (armorLevels[i] < minSetLevel)
                    minSetLevel = armorLevels[i];
            }

            if (hasFullArmorSet && isMagicGladiator && commonSetId is not (15 or 20 or 23 or 32 or 37 or 47 or 48))
            {
                hasFullArmorSet = false;
            }
            else if (hasFullArmorSet && isRageFighter && commonSetId is not (59 or 60 or 61 or 73))
            {
                hasFullArmorSet = false;
            }

            int fullSetDefenseBonusPercent = hasFullArmorSet && minSetLevel >= 10
                ? (minSetLevel - 9) * 5
                : 0;

            return new EquipmentCombatBonuses(
                itemDefense,
                additionalDefense,
                fullSetDefenseBonusPercent,
                shieldDefenseRate,
                additionalDefenseRate,
                defenseRatePercent,
                hasFullArmorSet,
                weaponPhysicalMin,
                weaponPhysicalMax,
                additionalPhysicalDamage,
                physicalDamagePercent,
                staffMagicPowerPercent,
                additionalMagicalDamage,
                magicalDamagePercent,
                passiveCharmDefense,
                charmSummary.PhysicalDamageBonus,
                charmSummary.MagicalDamageBonus,
                charmSummary.SpeedBonus,
                charmSummary.MaxSdBonus,
                charmSummary.MaxAgBonus,
                specialEquipDefense,
                specialEquipPhysicalDamage,
                specialEquipMagicalDamage,
                specialEquipSpeed,
                charmSummary.CompactSummaryText);
        }

        private readonly struct CharacterInfoSnapshot : IEquatable<CharacterInfoSnapshot>
        {
            public CharacterInfoSnapshot(CharacterState state, in EquipmentCombatBonuses equip)
            {
                Name = state.Name ?? string.Empty;
                Class = state.Class;
                Level = state.Level;
                MasterLevel = state.MasterLevel;
                Experience = state.Experience;
                ExperienceForNextLevel = state.ExperienceForNextLevel;
                LevelUpPoints = state.LevelUpPoints;
                MasterLevelUpPoints = state.MasterLevelUpPoints;
                BaseStrength = state.Strength;
                AddedStrength = state.AddedStrength;
                BaseAgility = state.Agility;
                AddedAgility = state.AddedAgility;
                BaseVitality = state.Vitality;
                AddedVitality = state.AddedVitality;
                BaseEnergy = state.Energy;
                AddedEnergy = state.AddedEnergy;
                BaseLeadership = state.Leadership;
                AddedLeadership = state.AddedLeadership;
                CurrentHealth = state.CurrentHealth;
                MaxHealth = state.MaximumHealth;
                CurrentShield = state.CurrentShield;
                MaxShield = state.MaximumShield;
                CurrentMana = state.CurrentMana;
                MaxMana = state.MaximumMana;
                CurrentAbility = state.CurrentAbility;
                MaxAbility = state.MaximumAbility;
                UsedFruitPoints = state.UsedFruitPoints;
                MaxFruitPoints = state.MaxFruitPoints;
                UsedNegativeFruitPoints = state.UsedNegativeFruitPoints;
                MaxNegativeFruitPoints = state.MaxNegativeFruitPoints;

                var (buffDmg, buffDef, buffMagic, buffSpeed, buffMaxHp, buffMaxMp) = GetActiveBuffBonuses(state);
                BuffDamageBonus = buffDmg + equip.PassiveCharmPhysicalDamage + equip.SpecialEquipPhysicalDamage;
                BuffDefenseBonus = buffDef + equip.PassiveCharmDefense + equip.SpecialEquipDefense;
                BuffMagicBonus = buffMagic + equip.PassiveCharmMagicalDamage + equip.SpecialEquipMagicalDamage;
                BuffSpeedBonus = buffSpeed + equip.PassiveCharmSpeed + equip.SpecialEquipSpeed;
                BuffMaxHpBonus = buffMaxHp;
                BuffMaxMpBonus = buffMaxMp;
                CharmMaxSdBonus = equip.PassiveCharmMaxSd;
                CharmMaxAgBonus = equip.PassiveCharmMaxAg;
                PassiveCharmSummaryText = equip.PassiveCharmSummaryText;

                var phys = GetPhysicalDamage(state, equip);
                PhysicalMin = phys.min + buffDmg;
                PhysicalMax = phys.max + buffDmg;

                var magic = GetMagicalDamage(state, equip);
                MagicalMin = magic.min + buffMagic;
                MagicalMax = magic.max + buffMagic;

                // Use AttackSpeed & MagicSpeed directly from server-pushed CharacterState (includes weapons, rings, charms, scrolls)
                AttackSpeed = state.AttackSpeed;
                MagicSpeed = state.MagicSpeed;

                // Include both base stat formulas and all equipped armor/weapon/shield/wing/option bonuses.
                Defense = GetDefense(state, equip) + buffDef;
                PvPAttackRate = GetPvPAttackRate(state);
                PvPDefenseRate = GetPvPDefenseRate(state);
                PvMAttackRate = GetPvMAttackRate(state);
                PvMDefenseRate = GetPvMDefenseRate(state, equip);

                IsDarkLordFamily = state.Class == CharacterClassNumber.DarkLord || state.Class == CharacterClassNumber.LordEmperor;
                CanBeMaster = IsMasterClass(state.Class);
            }

            public static CharacterInfoSnapshot Create(CharacterState state, in EquipmentCombatBonuses equip) => new(state, equip);

            public readonly string Name;
            public readonly CharacterClassNumber Class;
            public readonly ushort Level;
            public readonly ushort MasterLevel;
            public readonly ulong Experience;
            public readonly ulong ExperienceForNextLevel;
            public readonly ushort LevelUpPoints;
            public readonly ushort MasterLevelUpPoints;
            public readonly ushort BaseStrength;
            public readonly ushort AddedStrength;
            public readonly ushort BaseAgility;
            public readonly ushort AddedAgility;
            public readonly ushort BaseVitality;
            public readonly ushort AddedVitality;
            public readonly ushort BaseEnergy;
            public readonly ushort AddedEnergy;
            public readonly ushort BaseLeadership;
            public readonly ushort AddedLeadership;
            public readonly uint CurrentHealth;
            public readonly uint MaxHealth;
            public readonly uint CurrentShield;
            public readonly uint MaxShield;
            public readonly uint CurrentMana;
            public readonly uint MaxMana;
            public readonly uint CurrentAbility;
            public readonly uint MaxAbility;
            public readonly ushort UsedFruitPoints;
            public readonly ushort MaxFruitPoints;
            public readonly ushort UsedNegativeFruitPoints;
            public readonly ushort MaxNegativeFruitPoints;
            public readonly int PhysicalMin;
            public readonly int PhysicalMax;
            public readonly int BuffDamageBonus;
            public readonly int MagicalMin;
            public readonly int MagicalMax;
            public readonly int BuffMagicBonus;
            public readonly int AttackSpeed;
            public readonly int MagicSpeed;
            public readonly int BuffSpeedBonus;
            public readonly int BuffMaxHpBonus;
            public readonly int BuffMaxMpBonus;
            public readonly int CharmMaxSdBonus;
            public readonly int CharmMaxAgBonus;
            public readonly string PassiveCharmSummaryText;
            public readonly int Defense;
            public readonly int BuffDefenseBonus;
            public readonly int PvPAttackRate;
            public readonly int PvPDefenseRate;
            public readonly int PvMAttackRate;
            public readonly int PvMDefenseRate;
            public readonly bool IsDarkLordFamily;
            public readonly bool CanBeMaster;

            public bool HasPhysicalDamage => PhysicalMin > 0 || PhysicalMax > 0;
            public bool HasMagicalDamage => MagicalMin > 0 || MagicalMax > 0;

            public ushort GetBaseStat(int index) => index switch
            {
                0 => BaseStrength,
                1 => BaseAgility,
                2 => BaseVitality,
                3 => BaseEnergy,
                4 => BaseLeadership,
                _ => 0
            };

            public ushort GetAddedStat(int index) => index switch
            {
                0 => AddedStrength,
                1 => AddedAgility,
                2 => AddedVitality,
                3 => AddedEnergy,
                4 => AddedLeadership,
                _ => 0
            };

            public bool Equals(CharacterInfoSnapshot other)
            {
                return string.Equals(Name, other.Name, StringComparison.Ordinal) &&
                       Class == other.Class &&
                       Level == other.Level &&
                       MasterLevel == other.MasterLevel &&
                       Experience == other.Experience &&
                       ExperienceForNextLevel == other.ExperienceForNextLevel &&
                       LevelUpPoints == other.LevelUpPoints &&
                       MasterLevelUpPoints == other.MasterLevelUpPoints &&
                       BaseStrength == other.BaseStrength &&
                       AddedStrength == other.AddedStrength &&
                       BaseAgility == other.BaseAgility &&
                       AddedAgility == other.AddedAgility &&
                       BaseVitality == other.BaseVitality &&
                       AddedVitality == other.AddedVitality &&
                       BaseEnergy == other.BaseEnergy &&
                       AddedEnergy == other.AddedEnergy &&
                       BaseLeadership == other.BaseLeadership &&
                       AddedLeadership == other.AddedLeadership &&
                       CurrentHealth == other.CurrentHealth &&
                       MaxHealth == other.MaxHealth &&
                       CurrentShield == other.CurrentShield &&
                       MaxShield == other.MaxShield &&
                       CurrentMana == other.CurrentMana &&
                       MaxMana == other.MaxMana &&
                       CurrentAbility == other.CurrentAbility &&
                       MaxAbility == other.MaxAbility &&
                       UsedFruitPoints == other.UsedFruitPoints &&
                       MaxFruitPoints == other.MaxFruitPoints &&
                       UsedNegativeFruitPoints == other.UsedNegativeFruitPoints &&
                       MaxNegativeFruitPoints == other.MaxNegativeFruitPoints &&
                       PhysicalMin == other.PhysicalMin &&
                       PhysicalMax == other.PhysicalMax &&
                       BuffDamageBonus == other.BuffDamageBonus &&
                       MagicalMin == other.MagicalMin &&
                       MagicalMax == other.MagicalMax &&
                       BuffMagicBonus == other.BuffMagicBonus &&
                       AttackSpeed == other.AttackSpeed &&
                       MagicSpeed == other.MagicSpeed &&
                       BuffSpeedBonus == other.BuffSpeedBonus &&
                       BuffMaxHpBonus == other.BuffMaxHpBonus &&
                       BuffMaxMpBonus == other.BuffMaxMpBonus &&
                       CharmMaxSdBonus == other.CharmMaxSdBonus &&
                       CharmMaxAgBonus == other.CharmMaxAgBonus &&
                       string.Equals(PassiveCharmSummaryText, other.PassiveCharmSummaryText, StringComparison.Ordinal) &&
                       Defense == other.Defense &&
                       BuffDefenseBonus == other.BuffDefenseBonus &&
                       PvPAttackRate == other.PvPAttackRate &&
                       PvPDefenseRate == other.PvPDefenseRate &&
                       PvMAttackRate == other.PvMAttackRate &&
                       PvMDefenseRate == other.PvMDefenseRate &&
                       IsDarkLordFamily == other.IsDarkLordFamily &&
                       CanBeMaster == other.CanBeMaster;
            }
        }

        private static bool IsMasterClass(CharacterClassNumber characterClass)
        {
            return characterClass is
                CharacterClassNumber.GrandMaster or
                CharacterClassNumber.BladeMaster or
                CharacterClassNumber.HighElf or
                CharacterClassNumber.LordEmperor or
                CharacterClassNumber.DuelMaster or
                CharacterClassNumber.DimensionMaster or
                CharacterClassNumber.FistMaster;
        }

        private static int GetFruitProbability(ushort usedPoints, ushort maxPoints)
        {
            if (usedPoints <= 10 || maxPoints == 0)
            {
                return 100;
            }

            int ratio = usedPoints * 100 / maxPoints;
            return ratio switch
            {
                <= 10 => 70,
                <= 30 => 60,
                <= 50 => 50,
                _ => 40
            };
        }

        private static (int min, int max) GetPhysicalDamage(CharacterState state, in EquipmentCombatBonuses equip)
        {
            if (state == null) return (0, 0);

            var str = state.TotalStrength;
            var agi = state.TotalAgility;
            var ene = state.TotalEnergy;

            var (baseMin, baseMax) = state.Class switch
            {
                CharacterClassNumber.DarkKnight or CharacterClassNumber.BladeKnight or CharacterClassNumber.BladeMaster =>
                    (str / 6, str / 4),
                CharacterClassNumber.FairyElf or CharacterClassNumber.MuseElf or CharacterClassNumber.HighElf =>
                    ((str + agi * 2) / 14, (str + agi * 2) / 8),
                CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster =>
                    ((str * 2 + ene) / 12, (str * 2 + ene) / 8),
                CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor =>
                    ((str * 2 + ene) / 14, (str * 2 + ene) / 10),
                CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster =>
                    (str / 6 + state.TotalVitality / 10, str / 4 + state.TotalVitality / 8),
                _ => (0, 0)
            };

            if (baseMin == 0 && baseMax == 0)
                return (0, 0);

            int min = baseMin + equip.WeaponPhysicalMin + equip.AdditionalPhysicalDamage;
            int max = baseMax + equip.WeaponPhysicalMax + equip.AdditionalPhysicalDamage;
            if (equip.PhysicalDamagePercent > 0)
            {
                min += min * equip.PhysicalDamagePercent / 100;
                max += max * equip.PhysicalDamagePercent / 100;
            }
            return (min, max);
        }

        private static (int min, int max) GetMagicalDamage(CharacterState state, in EquipmentCombatBonuses equip)
        {
            if (state == null) return (0, 0);

            var ene = state.TotalEnergy;

            var (baseMin, baseMax) = state.Class switch
            {
                CharacterClassNumber.DarkWizard or CharacterClassNumber.SoulMaster or CharacterClassNumber.GrandMaster =>
                    (ene / 9, ene / 4),
                CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster =>
                    (ene / 9, ene / 4),
                CharacterClassNumber.Summoner or CharacterClassNumber.BloodySummoner or CharacterClassNumber.DimensionMaster =>
                    (ene / 5, ene / 2),
                _ => (0, 0)
            };

            if (baseMin == 0 && baseMax == 0)
                return (0, 0);

            int min = baseMin + equip.AdditionalMagicalDamage;
            int max = baseMax + equip.AdditionalMagicalDamage;
            int totalMagicPct = equip.StaffMagicPowerPercent + equip.MagicalDamagePercent;
            if (totalMagicPct > 0)
            {
                min += min * totalMagicPct / 100;
                max += max * totalMagicPct / 100;
            }
            return (min, max);
        }

        private static (int damageBonus, int defenseBonus, int magicBonus, int speedBonus, int maxHpBonus, int maxMpBonus) GetActiveBuffBonuses(CharacterState state)
        {
            if (state == null || state.Id == 0)
                return (0, 0, 0, 0, 0, 0);

            int damageBonus = 0;
            int defenseBonus = 0;
            int magicBonus = 0;
            int speedBonus = 0;
            int maxHpBonus = 0;
            int maxMpBonus = 0;

            if (state.HasActiveBuff((byte)BuffEffectId.GreaterDamage, state.Id))
            {
                damageBonus += 3 + (state.TotalEnergy / 7);
            }

            if (state.HasActiveBuff((byte)BuffEffectId.GreaterDefense, state.Id))
            {
                defenseBonus += 2 + (state.TotalEnergy / 8);
            }

            if (state.HasActiveBuff((byte)BuffEffectId.ElfSoldier, state.Id))
            {
                damageBonus += 45 + (state.Level / 3);
                defenseBonus += 50 + (state.Level / 5);
            }

            // Cash-shop scroll buffs & Soul Potion
            if (state.HasActiveBuff(44, state.Id)) speedBonus += 15;   // Scroll of Quickness
            if (state.HasActiveBuff(11, state.Id)) speedBonus += 20;   // Potion of Soul
            if (state.HasActiveBuff(45, state.Id)) defenseBonus += 60; // Scroll of Defense
            if (state.HasActiveBuff(46, state.Id)) damageBonus += 30;  // Scroll of Wrath
            if (state.HasActiveBuff(47, state.Id)) magicBonus += 30;   // Scroll of Wizardry
            if (state.HasActiveBuff(48, state.Id)) maxHpBonus += 200;  // Scroll of Health
            if (state.HasActiveBuff(49, state.Id)) maxMpBonus += 300;  // Scroll of Mana

            return (damageBonus, defenseBonus, magicBonus, speedBonus, maxHpBonus, maxMpBonus);
        }

        private static int GetDefense(CharacterState state, in EquipmentCombatBonuses equip)
        {
            if (state == null) return 0;

            var agi = state.TotalAgility;

            int baseDefense = state.Class switch
            {
                CharacterClassNumber.DarkKnight or CharacterClassNumber.BladeKnight or CharacterClassNumber.BladeMaster =>
                    agi / 3,
                CharacterClassNumber.DarkWizard or CharacterClassNumber.SoulMaster or CharacterClassNumber.GrandMaster =>
                    agi / 4,
                CharacterClassNumber.FairyElf or CharacterClassNumber.MuseElf or CharacterClassNumber.HighElf =>
                    agi / 10,
                CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster =>
                    agi / 5,
                CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor =>
                    agi / 7,
                CharacterClassNumber.Summoner or CharacterClassNumber.BloodySummoner or CharacterClassNumber.DimensionMaster =>
                    agi / 3,
                CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster =>
                    agi / 8,
                _ => 0
            };

            int total = baseDefense + equip.ItemDefense + equip.AdditionalDefense;
            if (equip.FullSetDefenseBonusPercent > 0)
            {
                total += total * equip.FullSetDefenseBonusPercent / 100;
            }

            return total + equip.PassiveCharmDefense + equip.SpecialEquipDefense;
        }

        private static int GetPvPAttackRate(CharacterState state)
        {
            if (state == null) return 0;

            var lvl = state.Level;
            var agi = state.TotalAgility;

            return state.Class switch
            {
                CharacterClassNumber.DarkKnight or CharacterClassNumber.BladeKnight or CharacterClassNumber.BladeMaster =>
                    lvl * 3 + (int)(agi * 4.5f),
                CharacterClassNumber.DarkWizard or CharacterClassNumber.SoulMaster or CharacterClassNumber.GrandMaster =>
                    lvl * 3 + agi * 4,
                CharacterClassNumber.FairyElf or CharacterClassNumber.MuseElf or CharacterClassNumber.HighElf =>
                    (int)(lvl * 3 + agi * 0.6f),
                CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster or
                CharacterClassNumber.Summoner or CharacterClassNumber.BloodySummoner or CharacterClassNumber.DimensionMaster =>
                    (int)(lvl * 3 + agi * 3.5f),
                CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor =>
                    lvl * 3 + agi * 4,
                CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster =>
                    (int)(lvl * 2.6f + agi * 3.6f),
                _ => 0
            };
        }

        private static int GetPvPDefenseRate(CharacterState state)
        {
            if (state == null) return 0;

            var lvl = state.Level;
            var agi = state.TotalAgility;

            return state.Class switch
            {
                CharacterClassNumber.DarkKnight or CharacterClassNumber.BladeKnight or CharacterClassNumber.BladeMaster or
                CharacterClassNumber.Summoner or CharacterClassNumber.BloodySummoner or CharacterClassNumber.DimensionMaster =>
                    lvl * 2 + agi / 2,
                CharacterClassNumber.DarkWizard or CharacterClassNumber.SoulMaster or CharacterClassNumber.GrandMaster =>
                    lvl * 2 + agi / 4,
                CharacterClassNumber.FairyElf or CharacterClassNumber.MuseElf or CharacterClassNumber.HighElf =>
                    lvl * 2 + agi / 10,
                CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster =>
                    lvl * 2 + agi / 4,
                CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor =>
                    lvl * 2 + agi / 2,
                CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster =>
                    (int)(lvl * 1.5f + agi * 0.2f),
                _ => 0
            };
        }

        private static int GetPvMAttackRate(CharacterState state)
        {
            if (state == null) return 0;

            var lvl = state.Level;
            var agi = state.TotalAgility;
            var str = state.TotalStrength;
            var cmd = state.TotalLeadership;

            return state.Class switch
            {
                CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor =>
                    (int)((lvl * 2 + agi) * 2.5f + str / 6 + cmd / 10),
                CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster =>
                    lvl * 3 + (agi * 5) / 4 + str / 6,
                _ => (int)(lvl * 5 + agi * 1.5f + str / 4)
            };
        }

        private static int GetPvMDefenseRate(CharacterState state, in EquipmentCombatBonuses equip)
        {
            if (state == null) return 0;

            var agi = state.TotalAgility;

            int baseRate = state.Class switch
            {
                CharacterClassNumber.FairyElf or CharacterClassNumber.MuseElf or CharacterClassNumber.HighElf or
                CharacterClassNumber.Summoner or CharacterClassNumber.BloodySummoner or CharacterClassNumber.DimensionMaster =>
                    agi / 4,
                CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor =>
                    agi / 7,
                CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster =>
                    agi / 10,
                _ => agi / 3
            };

            int total = baseRate + equip.ShieldDefenseRate + equip.AdditionalDefenseRate;
            int bonusPct = (equip.HasFullArmorSet ? 10 : 0) + equip.DefenseRatePercent;
            if (bonusPct > 0)
            {
                total += total * bonusPct / 100;
            }
            return total + equip.PassiveCharmDefense + equip.SpecialEquipDefense;
        }
    }
}
