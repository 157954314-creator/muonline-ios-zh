using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Skills;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI.Game.Hud
{
    /// <summary>
    /// Unified 3-column Master Skill Tree window (Season 6 3rd-class / Lv.400 Mastery).
    /// Supports both the official mastery artwork and a dark-obsidian brushed-gold fallback
    /// when artwork textures are not bundled on mobile, with full Chinese localization and
    /// touch-friendly tap-to-inspect + confirm-to-learn UX.
    /// </summary>
    public sealed class MasteryTreeControl : UIControl
    {
        public static MasteryTreeControl Instance { get; private set; }

        private const string BgPath = "Interface/Mastery/mastery_bg.OZP";
        private const string SlotPath = "Interface/Imprint/imprint_slot.OZP";
        private const string GlowPath = "Interface/SkillWin/hole_glow.OZP";
        private const string ClosePath = "Interface/Imprint/imprint_close.OZP";
        private const string CloseHoverPath = "Interface/Imprint/imprint_close_hover.OZP";

        private static readonly Color ObsidianBg = new(11, 15, 24);
        private static readonly Color HeaderTop = new(28, 34, 50);
        private static readonly Color HeaderBottom = new(14, 18, 28);
        private static readonly Color ColumnBg = new(16, 21, 33);
        private static readonly Color GoldBorder = new(192, 154, 80);
        private static readonly Color GoldAccent = new(242, 204, 108);
        private static readonly Color GoldText = new(252, 228, 158);
        private static readonly Color ColHdr0Top = new(78, 34, 34);
        private static readonly Color ColHdr1Top = new(32, 54, 88);
        private static readonly Color ColHdr2Top = new(34, 68, 52);

        private readonly CharacterState _state;

        private Texture2D _texBg, _texSlot, _texGlow, _texClose, _texCloseHover;
        private UiThemeId _loadedTheme = (UiThemeId)(-1);

        private float _scale = 1f;
        private int _ox, _oy;

        private sealed class Node
        {
            public ServerMasterSkills.Entry Entry;
            public int SubCol;
            public Rectangle Rect;
        }

        private readonly List<Node> _nodes = new();
        private byte _builtClass = 0xFF;
        private ushort _hoverSkill;
        private ushort _selectedSkill;
        private Rectangle _closeRect;
        private Rectangle _learnBtnRect;
        private bool _closeHover;
        private bool _learnBtnHover;

        private bool _dragging;
        private Point _dragLast;
        private int _userOX, _userOY;

        private static bool IsMobile => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

        public MasteryTreeControl(CharacterState state)
        {
            _state = state;
            Instance = this;
            Interactive = false;
            AutoViewSize = false;
            ControlSize = new Point(UiScaler.VirtualSize.X, UiScaler.VirtualSize.Y);
            ViewSize = ControlSize;
            X = 0;
            Y = 0;
            Visible = false;
        }

        public override async Task Load()
        {
            await base.Load();
            if (_loadedTheme == UiThemeManager.CurrentId)
                return;

            async Task<Texture2D> L(string p)
            {
                try { return await UiThemeManager.LoadThemeTextureAsync(p); }
                catch { return null; }
            }

            _texBg = await L(BgPath);
            _texSlot = await L(SlotPath);
            _texGlow = await L(GlowPath);
            _texClose = await L(ClosePath);
            _texCloseHover = await L(CloseHoverPath);

            foreach (var path in SkillIconAtlas.TexturePaths)
            {
                await L(path);
                await L(SkillIconRenderer.DisabledVariant(path));
            }
            _loadedTheme = UiThemeManager.CurrentId;
        }

        public void Toggle()
        {
            if (Visible)
                Close();
            else
                Open();
        }

        public void Open()
        {
            ControlSize = new Point(UiScaler.VirtualSize.X, UiScaler.VirtualSize.Y);
            ViewSize = ControlSize;
            Visible = true;
            Interactive = true;
            _selectedSkill = 0;
            _hoverSkill = 0;
            _learnBtnRect = Rectangle.Empty;
            if (_loadedTheme != UiThemeManager.CurrentId)
                _ = Load();
            BringToFront();
            SoundController.Instance?.PlayBuffer("Sound/iCreateWindow.wav");
        }

        public void Close()
        {
            Visible = false;
            Interactive = false;
            _dragging = false;
            _hoverSkill = 0;
            _selectedSkill = 0;
            _learnBtnRect = Rectangle.Empty;
        }

        private void EnsureTree()
        {
            byte masterClass = ServerMasterSkills.ToMasterClass((byte)_state.Class);
            if (masterClass == _builtClass) return;
            _builtClass = masterClass;
            _nodes.Clear();

            var byNumber = new Dictionary<ushort, Node>();
            var occupied = new HashSet<(byte Root, byte Rank, int Sub)>();

            foreach (var e in ServerMasterSkills.All.OrderBy(e => e.Number))
            {
                if (Array.IndexOf(e.Classes, masterClass) < 0) continue;

                int sub = 0;
                if (e.Required != 0 && byNumber.TryGetValue(e.Required, out var parent)
                    && parent.Entry.Root == e.Root)
                {
                    sub = e.Rank > parent.Entry.Rank ? parent.SubCol : parent.SubCol + 1;
                }
                while (occupied.Contains((e.Root, e.Rank, sub)))
                    sub++;
                sub = Math.Min(sub, MasteryLayout.SubCols - 1);
                while (occupied.Contains((e.Root, e.Rank, sub)))
                    sub++;

                occupied.Add((e.Root, e.Rank, sub));
                var node = new Node { Entry = e, SubCol = sub };
                _nodes.Add(node);
                byNumber[e.Number] = node;
            }
        }

        private void ComputeScale()
        {
            int scrW = UiScaler.VirtualSize.X, scrH = UiScaler.VirtualSize.Y;
            if (ControlSize.X != scrW || ControlSize.Y != scrH)
            {
                ControlSize = new Point(scrW, scrH);
                ViewSize = ControlSize;
            }

            float padH = IsMobile ? 16f : 24f;
            float maxScaleH = MathF.Max(0.45f, (scrH - padH) / MasteryLayout.ArtH);
            float maxScaleW = MathF.Max(0.45f, (scrW - 24f) / MasteryLayout.ArtW);
            _scale = MathF.Min(maxScaleH, maxScaleW);

            int panelW = (int)(MasteryLayout.ArtW * _scale);
            int panelH = (int)(MasteryLayout.ArtH * _scale);
            _ox = Math.Clamp((scrW - panelW) / 2 + _userOX, 0, Math.Max(0, scrW - panelW));
            _oy = Math.Clamp((scrH - panelH) / 2 + _userOY, 0, Math.Max(0, scrH - panelH));
            _userOX = _ox - (scrW - panelW) / 2;
            _userOY = _oy - (scrH - panelH) / 2;
        }

        private Rectangle R(float x, float y, float w, float h) =>
            new((int)(_ox + x * _scale), (int)(_oy + y * _scale),
                (int)(w * _scale), (int)(h * _scale));

        private static float ColX(byte root) => root switch
        {
            0 => MasteryLayout.Col1X,
            1 => MasteryLayout.Col2X,
            _ => MasteryLayout.Col3X,
        };

        private Vector2 NodeCenterArt(Node n)
        {
            float colX = ColX(n.Entry.Root);
            float usable = MasteryLayout.ColW - MasteryLayout.SubColPad * 2f;
            float subW = usable / MasteryLayout.SubCols;
            float cx = colX + MasteryLayout.SubColPad + subW * (n.SubCol + 0.5f);
            float cy = MasteryLayout.FirstRowCY + (n.Entry.Rank - 1) * MasteryLayout.RowH;
            return new Vector2(cx, cy);
        }

        private Rectangle NodeRect(Node n)
        {
            var c = NodeCenterArt(n);
            float half = MasteryLayout.NodeSize / 2f;
            return R(c.X - half, c.Y - half, MasteryLayout.NodeSize, MasteryLayout.NodeSize);
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (!Visible) return;

            if (MuGame.Instance.Keyboard.IsKeyDown(Keys.Escape) &&
                MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Escape))
            {
                Close();
                Scene?.ConsumeKeyboardEscape();
                return;
            }

            EnsureTree();
            ComputeScale();

            var mouse = MuGame.Instance.UiMouseState;
            var prev = MuGame.Instance.PrevUiMouseState;
            var p = mouse.Position;
            bool down = mouse.LeftButton == ButtonState.Pressed;
            bool click = down && prev.LeftButton == ButtonState.Released;

            _closeRect = R(MasteryLayout.CloseX - 6, MasteryLayout.CloseY - 6,
                           MasteryLayout.CloseSize + 12, MasteryLayout.CloseSize + 12);
            _closeHover = _closeRect.Contains(p);
            _learnBtnHover = !_learnBtnRect.IsEmpty && _learnBtnRect.Contains(p);

            var titleRect = R(0, 0, MasteryLayout.ArtW, MasteryLayout.DragBarH);
            if (_dragging)
            {
                if (!down) _dragging = false;
                else
                {
                    _userOX += p.X - _dragLast.X;
                    _userOY += p.Y - _dragLast.Y;
                    _dragLast = p;
                    ComputeScale();
                    Scene?.SetMouseInputConsumed();
                    return;
                }
            }
            else if (!IsMobile && click && titleRect.Contains(p) && !_closeHover)
            {
                _dragging = true;
                _dragLast = p;
                Scene?.SetMouseInputConsumed();
                return;
            }

            _hoverSkill = 0;
            foreach (var n in _nodes)
            {
                n.Rect = NodeRect(n);
                if (n.Rect.Contains(p))
                    _hoverSkill = n.Entry.Number;
            }

            if (!click) return;

            if (_closeHover)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                Close();
                Scene?.SetMouseInputConsumed();
                return;
            }

            // Clicking the inline "学习 (+1)" button inside the tooltip card
            if (_learnBtnHover && _selectedSkill != 0)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                TryLearn(_selectedSkill);
                Scene?.SetMouseInputConsumed();
                return;
            }

            var panelRect = R(0, 0, MasteryLayout.ArtW, MasteryLayout.ArtH);
            if (!panelRect.Contains(p))
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                Close();
                Scene?.SetMouseInputConsumed();
                return;
            }

            Scene?.SetMouseInputConsumed();

            if (_hoverSkill != 0)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                if (IsMobile)
                {
                    // On mobile: first tap inspects the skill tooltip; tapping the same selected node again learns +1
                    if (_selectedSkill == _hoverSkill)
                        TryLearn(_hoverSkill);
                    else
                        _selectedSkill = _hoverSkill;
                }
                else
                {
                    _selectedSkill = _hoverSkill;
                    TryLearn(_hoverSkill);
                }
            }
            else
            {
                _selectedSkill = 0;
            }
        }

        private void TryLearn(ushort skillId)
        {
            bool zh = Localization.Loc.IsChinese;

            if (_state.MasterLevel == 0 && _state.MasterLevelUpPoints == 0)
            {
                AddChat(zh ? "需要角色达到 400 级并完成三转后，才可获得并分配大师技能点。" : "Complete the 3rd class quest at Lv.400 to unlock master skill points.");
                return;
            }

            if (_state.MasterLevelUpPoints == 0)
            {
                AddChat(zh ? "当前没有可用的大师技能点。" : "No master points available.");
                return;
            }

            var node = _nodes.FirstOrDefault(n => n.Entry.Number == skillId);
            if (node == null) return;

            int level = GetLevel(skillId);
            if (level >= node.Entry.MaxLevel)
            {
                AddChat(zh ? "该大师技能已达到最高等级。" : "This skill is already at maximum level.");
                return;
            }

            if (node.Entry.Required != 0 && GetLevel(node.Entry.Required) < 10)
            {
                string reqName = GetSkillDisplayName(node.Entry.Required);
                AddChat(zh ? $"需要先将前置技能「{reqName}」提升至 10 级。" : $"Requires {reqName} at level 10.");
                return;
            }

            var svc = MuGame.Network?.GetCharacterService();
            if (svc == null) return;
            _ = svc.SendAddMasterSkillPointRequestAsync(skillId);
        }

        private static string GetSkillDisplayName(ushort skillId, string fallback = null)
        {
            string raw = fallback;
            if (string.IsNullOrWhiteSpace(raw))
            {
                var found = ServerMasterSkills.All.FirstOrDefault(e => e.Number == skillId);
                raw = !string.IsNullOrWhiteSpace(found.Name)
                    ? found.Name
                    : SkillDatabase.GetSkillName(skillId);
            }
            return Localization.Loc.SkillName(skillId, raw ?? $"Skill #{skillId}");
        }

        private static void AddChat(string msg)
        {
            var scene = MuGame.Instance?.ActiveScene as Scenes.GameScene;
            scene?.ChatLog?.AddMessage(Localization.Loc.IsChinese ? "系统" : "System", msg, Models.MessageType.System);
        }

        private int GetLevel(ushort skillId) =>
            _state.GetSkills()?.FirstOrDefault(s => s.SkillId == skillId)?.SkillLevel ?? 0;

        public override void Draw(GameTime gameTime)
        {
            if (!Visible) return;
            var sb = GraphicsManager.Instance?.Sprite;
            var pixel = GraphicsManager.Instance?.Pixel;
            if (sb == null || pixel == null) return;

            EnsureTree();
            ComputeScale();

            sb.End();
            sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp,
                     null, null, null, UiScaler.SpriteTransform);

            // Soft full-screen obsidian dim backdrop
            sb.Draw(pixel, new Rectangle(0, 0, UiScaler.VirtualSize.X, UiScaler.VirtualSize.Y), Color.Black * 0.52f);

            var panel = R(0, 0, MasteryLayout.ArtW, MasteryLayout.ArtH);
            if (_texBg != null && !_texBg.IsDisposed)
            {
                sb.Draw(_texBg, panel, Color.White);
            }
            else
            {
                DrawObsidianGoldPanel(sb, pixel, panel);
            }

            DrawHeader(sb, pixel);
            DrawLinks(sb, pixel);
            DrawNodes(sb, pixel);
            DrawClose(sb, pixel);
            DrawTooltip(sb, pixel);

            sb.End();
            sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp,
                     null, null, null, UiScaler.SpriteTransform);

            base.Draw(gameTime);
        }

        private void DrawObsidianGoldPanel(SpriteBatch sb, Texture2D pixel, Rectangle panel)
        {
            // Outer drop shadow + obsidian base + brushed gold frame
            sb.Draw(pixel, new Rectangle(panel.X + 4, panel.Y + 5, panel.Width, panel.Height), Color.Black * 0.62f);
            sb.Draw(pixel, panel, ObsidianBg * 0.96f);

            // Top title bar
            var headerRect = R(4, 4, MasteryLayout.ArtW - 8, 96);
            UiDrawHelper.DrawVerticalGradient(sb, headerRect, HeaderTop * 0.98f, HeaderBottom * 0.98f, maxSteps: 14);
            sb.Draw(pixel, new Rectangle(headerRect.X, headerRect.Bottom, headerRect.Width, 1), GoldBorder * 0.72f);

            // Three vertical column frames with distinct tinted header strips
            Color[] colTops = { ColHdr0Top, ColHdr1Top, ColHdr2Top };
            for (byte c = 0; c < 3; c++)
            {
                float cx = ColX(c);
                var colBody = R(cx, 112, MasteryLayout.ColW, MasteryLayout.ColBottom - 112);
                sb.Draw(pixel, colBody, ColumnBg * 0.88f);

                var colHdr = R(cx + 1, 113, MasteryLayout.ColW - 2, 38);
                UiDrawHelper.DrawVerticalGradient(sb, colHdr, colTops[c] * 0.92f, new Color(14, 18, 28) * 0.95f, maxSteps: 10);
                sb.Draw(pixel, new Rectangle(colHdr.X, colHdr.Bottom, colHdr.Width, 1), GoldBorder * 0.45f);
                UiDrawHelper.DrawBorder(sb, colBody, new Color(76, 86, 112) * 0.75f, 1);
            }

            UiDrawHelper.DrawBorder(sb, panel, GoldBorder * 0.92f, 2);
            UiDrawHelper.DrawCornerAccents(sb, panel, GoldAccent, size: 12, thickness: 2);
        }

        private void DrawHeader(SpriteBatch sb, Texture2D pixel)
        {
            bool zh = Localization.Loc.IsChinese;

            string cls = CharacterClassDatabase.GetClassName(_state.Class);
            string titleText = zh ? $"{cls} · 大师技能树" : $"{cls} · Mastery";
            var titleRect = R(40, 22, 420, 62);
            float titleFont = OrnateDraw.FitSize(titleText, Math.Clamp(18f * _scale, 12f, 18f), titleRect.Width, 11f);
            OrnateDraw.TextLeft(sb, titleText, titleRect, titleFont, GoldText, 1f, bold: true);

            float expPct = _state.MasterExperienceForNextLevel > 0
                ? MathHelper.Clamp((float)(_state.MasterExperience / (double)_state.MasterExperienceForNextLevel) * 100f, 0f, 100f)
                : 0f;

            string lvlTxt = zh ? $"大师等级 {_state.MasterLevel}" : $"Master Lv.{_state.MasterLevel}";
            string ptsTxt = zh ? $"可用点数 {_state.MasterLevelUpPoints}" : $"Points {_state.MasterLevelUpPoints}";
            string expTxt = zh ? $"经验 {expPct:0.0}%" : $"EXP {expPct:0.0}%";

            float pillFont = Math.Clamp(14f * _scale, 10f, 14f);
            DrawHeaderStatPill(sb, pixel, R(470, 32, 142, 42), lvlTxt, pillFont, Color.White);
            DrawHeaderStatPill(sb, pixel, R(622, 32, 148, 42), ptsTxt, pillFont,
                _state.MasterLevelUpPoints > 0 ? GoldAccent : new Color(186, 194, 210));
            DrawHeaderStatPill(sb, pixel, R(780, 32, 142, 42), expTxt, pillFont, new Color(168, 224, 255));

            string col0 = zh ? "通用天赋" : MasteryLayout.ColTitleLeft;
            string col1 = zh ? "专精一" : MasteryLayout.ColTitleMiddle;
            string col2 = zh ? "专精二" : MasteryLayout.ColTitleRight;
            float colFont = Math.Clamp(16f * _scale, 11.5f, 16f);

            OrnateDraw.TextCentered(sb, col0, R(MasteryLayout.Col1X, 114, MasteryLayout.ColW, 36), colFont, GoldText, 1f, bold: true);
            OrnateDraw.TextCentered(sb, col1, R(MasteryLayout.Col2X, 114, MasteryLayout.ColW, 36), colFont, GoldText, 1f, bold: true);
            OrnateDraw.TextCentered(sb, col2, R(MasteryLayout.Col3X, 114, MasteryLayout.ColW, 36), colFont, GoldText, 1f, bold: true);
        }

        private static void DrawHeaderStatPill(SpriteBatch sb, Texture2D pixel, Rectangle rect, string text, float fontSize, Color textColor)
        {
            sb.Draw(pixel, rect, new Color(10, 14, 22, 220));
            UiDrawHelper.DrawBorder(sb, rect, new Color(148, 120, 66, 185), 1);
            float fitted = OrnateDraw.FitSize(text, fontSize, Math.Max(20, rect.Width - 10), 9.5f);
            OrnateDraw.TextCentered(sb, text, rect, fitted, textColor, 1f, bold: true);
        }

        private void DrawLinks(SpriteBatch sb, Texture2D pixel)
        {
            var gold = GoldAccent * 0.85f;
            float half = MasteryLayout.NodeSize / 2f;

            foreach (var n in _nodes)
            {
                if (n.Entry.Required == 0) continue;
                var parent = _nodes.FirstOrDefault(x => x.Entry.Number == n.Entry.Required);
                if (parent == null || parent.Entry.Root != n.Entry.Root) continue;

                bool activeLink = GetLevel(parent.Entry.Number) >= 10;
                Color linkCol = activeLink ? gold : new Color(96, 104, 124, 180);

                var a = NodeCenterArt(parent);
                var b = NodeCenterArt(n);

                if (n.SubCol == parent.SubCol)
                {
                    var r = R(a.X - MasteryLayout.LinkWidth / 2f, a.Y + half,
                              MasteryLayout.LinkWidth, (b.Y - half) - (a.Y + half));
                    if (r.Height > 0) sb.Draw(pixel, r, linkCol);
                }
                else if (n.Entry.Rank == parent.Entry.Rank)
                {
                    float x0 = Math.Min(a.X, b.X) + half, x1 = Math.Max(a.X, b.X) - half;
                    var r = R(x0, a.Y - MasteryLayout.LinkWidth / 2f, x1 - x0, MasteryLayout.LinkWidth);
                    if (r.Width > 0) sb.Draw(pixel, r, linkCol);
                }
                else
                {
                    var rv = R(a.X - MasteryLayout.LinkWidth / 2f, a.Y + half,
                               MasteryLayout.LinkWidth, (b.Y - a.Y) - half);
                    if (rv.Height > 0) sb.Draw(pixel, rv, linkCol);
                    float hx0 = Math.Min(a.X, b.X - half), hx1 = Math.Max(a.X, b.X - half);
                    if (b.X < a.X) { hx0 = b.X + half; hx1 = a.X; }
                    var rh = R(hx0, b.Y - MasteryLayout.LinkWidth / 2f, hx1 - hx0, MasteryLayout.LinkWidth);
                    if (rh.Width > 0) sb.Draw(pixel, rh, linkCol);
                }
            }
        }

        private void DrawNodes(SpriteBatch sb, Texture2D pixel)
        {
            ushort activeSkill = _hoverSkill != 0 ? _hoverSkill : _selectedSkill;

            foreach (var n in _nodes)
            {
                var r = n.Rect = NodeRect(n);
                int level = GetLevel(n.Entry.Number);
                bool learned = level > 0;
                bool unlocked = n.Entry.Required == 0 || GetLevel(n.Entry.Required) >= 10;

                if (_texSlot != null && !_texSlot.IsDisposed)
                {
                    sb.Draw(_texSlot, r, Color.White);
                }
                else
                {
                    // Sleek dark-slate socket with gold/iron rim
                    sb.Draw(pixel, r, learned ? new Color(28, 24, 14, 242) : new Color(18, 22, 34, 236));
                    Color rim = learned ? GoldAccent : (unlocked ? new Color(118, 128, 152) : new Color(64, 70, 86));
                    UiDrawHelper.DrawBorder(sb, r, rim, learned ? 2 : 1);
                }

                var iconRect = ShrinkToSquare(r, 0.88f);
                var cut = SkillIconRenderer.GetCircleIconTexture(n.Entry.Number, disabled: !learned);
                var tint = learned ? Color.White : (unlocked ? new Color(200, 206, 220) : new Color(108, 112, 124));
                if (cut != null)
                    sb.Draw(cut, iconRect, tint);
                else
                    SkillIconRenderer.DrawSkillCircle(sb, n.Entry.Number, iconRect, tint, 2f);

                if (_texGlow != null && !_texGlow.IsDisposed && learned)
                    sb.Draw(_texGlow, ShrinkToSquare(r, 0.90f), Color.White);

                if (n.Entry.Number == activeSkill)
                {
                    UiDrawHelper.DrawBorder(sb, new Rectangle(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), GoldAccent, 2);
                }

                // Level badge bottom-right
                string cnt = level.ToString();
                int badgeW = Math.Max(16, (int)(20 * _scale));
                int badgeH = Math.Max(13, (int)(16 * _scale));
                var badgeRect = new Rectangle(r.Right - badgeW + 2, r.Bottom - badgeH + 2, badgeW, badgeH);
                sb.Draw(pixel, badgeRect, new Color(8, 10, 16, 232));
                UiDrawHelper.DrawBorder(sb, badgeRect, learned ? GoldBorder : new Color(76, 84, 104), 1);
                OrnateDraw.TextCentered(sb, cnt, badgeRect, Math.Clamp(11.5f * _scale, 9f, 11.5f),
                    learned ? GoldAccent : new Color(164, 172, 188), 1f, bold: true);
            }
        }

        private void DrawClose(SpriteBatch sb, Texture2D pixel)
        {
            var tex = _closeHover && _texCloseHover != null ? _texCloseHover : _texClose;
            if (tex != null && !tex.IsDisposed)
            {
                sb.Draw(tex, _closeRect, Color.White);
                return;
            }

            Color bg = _closeHover ? new Color(118, 32, 38, 240) : new Color(46, 22, 28, 230);
            Color rim = _closeHover ? new Color(246, 126, 126) : GoldBorder;
            sb.Draw(pixel, _closeRect, bg);
            UiDrawHelper.DrawBorder(sb, _closeRect, rim, 1);
            OrnateDraw.TextCentered(sb, "×", _closeRect, Math.Clamp(18f * _scale, 13f, 18f), Color.White, 1f, bold: true);
        }

        private void DrawTooltip(SpriteBatch sb, Texture2D pixel)
        {
            _learnBtnRect = Rectangle.Empty;
            ushort targetSkill = _hoverSkill != 0 ? _hoverSkill : _selectedSkill;
            if (targetSkill == 0) return;

            var node = _nodes.FirstOrDefault(n => n.Entry.Number == targetSkill);
            if (node == null) return;

            bool zh = Localization.Loc.IsChinese;
            int level = GetLevel(node.Entry.Number);
            bool prereqOk = node.Entry.Required == 0 || GetLevel(node.Entry.Required) >= 10;
            bool canLearn = _state.MasterLevelUpPoints > 0 && level < node.Entry.MaxLevel && prereqOk;

            string skillName = GetSkillDisplayName(node.Entry.Number, node.Entry.Name);
            var lines = new List<(string Text, Color Color, bool Bold)>
            {
                (skillName, GoldText, true),
                (zh ? $"当前等级：{level} / {node.Entry.MaxLevel}" : $"Level: {level} / {node.Entry.MaxLevel}", Color.White, false),
            };

            if (node.Entry.Replaced != 0)
            {
                string baseName = SkillDatabase.GetSkillName(node.Entry.Replaced);
                lines.Add((zh ? $"强化原技能：{baseName}" : $"Upgrades: {baseName}", new Color(156, 214, 255), false));
            }

            if (node.Entry.Required != 0)
            {
                string reqName = GetSkillDisplayName(node.Entry.Required);
                lines.Add((zh ? $"前置要求：{reqName} Lv.10" : $"Requires: {reqName} Lv.10",
                    prereqOk ? new Color(102, 224, 150) : new Color(255, 114, 114), false));
            }

            if (level >= node.Entry.MaxLevel)
            {
                lines.Add((zh ? "已满级" : "Max Level Reached", new Color(102, 224, 150), true));
            }
            else if (_state.MasterLevel == 0 && _state.MasterLevelUpPoints == 0)
            {
                lines.Add((zh ? "需 400 级完成三转后解锁加点" : "Unlocks after 3rd Quest (Lv.400)", new Color(238, 188, 92), false));
            }
            else if (!canLearn && _state.MasterLevelUpPoints == 0)
            {
                lines.Add((zh ? "暂无可用大师点数" : "No master points available", new Color(168, 176, 192), false));
            }
            else if (canLearn && !IsMobile)
            {
                lines.Add((zh ? "点击节点学习 (+1)" : "Click node to learn (+1)", GoldAccent, false));
            }

            float titleSize = 14f;
            float bodySize = 12f;
            const int lineGap = 4;
            const int pad = 12;

            float maxW = 160f;
            int totH = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                float sz = i == 0 ? titleSize : bodySize;
                Vector2 m = OrnateDraw.Measure(lines[i].Text, sz);
                maxW = MathF.Max(maxW, m.X);
                totH += (int)MathF.Ceiling(m.Y) + lineGap;
            }

            bool showLearnButton = canLearn && _selectedSkill == node.Entry.Number;
            const int learnBtnH = 30;
            if (showLearnButton)
                totH += learnBtnH + 8;

            var nodeRect = node.Rect;
            int boxW = (int)MathF.Ceiling(maxW) + pad * 2;
            int boxH = totH + pad * 2 - lineGap;
            int boxX = nodeRect.Right + 10;
            int boxY = nodeRect.Y - 6;
            if (boxX + boxW > UiScaler.VirtualSize.X - 8)
                boxX = nodeRect.X - boxW - 10;
            boxX = Math.Clamp(boxX, 8, Math.Max(8, UiScaler.VirtualSize.X - boxW - 8));
            boxY = Math.Clamp(boxY, 8, Math.Max(8, UiScaler.VirtualSize.Y - boxH - 8));

            var box = new Rectangle(boxX, boxY, boxW, boxH);
            sb.Draw(pixel, new Rectangle(box.X + 3, box.Y + 3, box.Width, box.Height), Color.Black * 0.62f);
            sb.Draw(pixel, box, new Color(10, 14, 22, 246));
            UiDrawHelper.DrawBorder(sb, box, GoldBorder * 0.92f, 1);
            UiDrawHelper.DrawCornerAccents(sb, box, GoldAccent, size: 6, thickness: 1);

            int y = box.Y + pad;
            for (int i = 0; i < lines.Count; i++)
            {
                float sz = i == 0 ? titleSize : bodySize;
                var (text, color, bold) = lines[i];
                int lineH = (int)MathF.Ceiling(OrnateDraw.Measure(text, sz).Y);
                OrnateDraw.TextLeft(sb, text, new Rectangle(box.X + pad, y, box.Width - pad * 2, lineH), sz, color, 1f, bold: bold);
                y += lineH + lineGap;
            }

            if (showLearnButton)
            {
                y += 4;
                _learnBtnRect = new Rectangle(box.X + pad, y, box.Width - pad * 2, learnBtnH);
                Color top = _learnBtnHover ? new Color(216, 166, 68) : new Color(172, 126, 44);
                Color bot = _learnBtnHover ? new Color(148, 102, 28) : new Color(106, 72, 20);
                UiDrawHelper.DrawVerticalGradient(sb, _learnBtnRect, top, bot, maxSteps: 8);
                UiDrawHelper.DrawBorder(sb, _learnBtnRect, GoldAccent, 1);
                OrnateDraw.TextCentered(sb, zh ? "学习 (+1)" : "Learn (+1)", _learnBtnRect, 12.5f, Color.White, 1f, bold: true);
            }
        }

        private static Rectangle ShrinkToSquare(Rectangle r, float f)
        {
            int side = (int)(Math.Min(r.Width, r.Height) * f);
            return new Rectangle(r.X + (r.Width - side) / 2, r.Y + (r.Height - side) / 2, side, side);
        }
    }
}
