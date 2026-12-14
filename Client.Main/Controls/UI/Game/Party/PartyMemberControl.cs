using System;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Models;
using Client.Main.Scenes;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI.Game.Party
{
    /// <summary>
    /// Plan P1 dark-obsidian & brushed-gold tactical party member row card.
    /// Shows role accent bar (Gold=Leader, Jade=Self, SkyBlue=Teammate), leader crown,
    /// offline crescent emblem, 5-segment ruby/amber/crimson HP bar + %, map/coords,
    /// leader kick button, and tap-to-walk on same map.
    /// </summary>
    public class PartyMemberControl : UIControl
    {
        public const int RowHeight = 46;
        private const string OfflineMoonEmblemPath = "Hud/Dark/offline_moon_emblem";

        private static readonly Color CardBgNormal = new(16, 22, 34);
        private static readonly Color CardBgSelf = new(14, 30, 26);
        private static readonly Color CardBgHover = new(24, 33, 50);
        private static readonly Color CardBorderNormal = new(62, 74, 98);
        private static readonly Color CardBorderSelf = new(86, 178, 144);
        private static readonly Color AccentLeader = new(242, 198, 92);
        private static readonly Color AccentSelf = new(92, 212, 146);
        private static readonly Color AccentTeammate = new(96, 174, 236);
        private static readonly Color TextSub = new(156, 168, 190);
        private static readonly Color OfflineCyan = new(124, 236, 255);

        public PartyMemberInfo MemberInfo { get; private set; }
        public bool IsCurrentPlayer { get; private set; }
        public bool IsLeader => MemberInfo != null && MemberInfo.Index == 0;
        public bool IsOfflineLeveling { get; private set; }
        public bool CanKick { get; private set; }

        private Rectangle _kickRect;
        private bool _hoverRow;
        private bool _hoverKick;
        private bool _pressedRow;
        private bool _pressedKick;

        public PartyMemberControl(int width = 230)
        {
            AutoViewSize = false;
            Interactive = true;
            ViewSize = new Point(width, RowHeight);
            ControlSize = ViewSize;
            BackgroundColor = Color.Transparent;
            BorderColor = Color.Transparent;
            BorderThickness = 0;
        }

        public void SetRowWidth(int width)
        {
            if (ViewSize.X != width || ViewSize.Y != RowHeight)
            {
                ViewSize = new Point(width, RowHeight);
                ControlSize = ViewSize;
            }
        }

        public void UpdateData(PartyMemberInfo memberInfo, bool isCurrentPlayer, bool isOfflineLeveling, bool canKick)
        {
            MemberInfo = memberInfo;
            IsCurrentPlayer = isCurrentPlayer;
            IsOfflineLeveling = isOfflineLeveling;
            CanKick = canKick && !isCurrentPlayer;
        }

        public void UpdateOfflineState(bool isOfflineLeveling)
        {
            IsOfflineLeveling = isOfflineLeveling;
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);

            if (!Visible || Status != GameControlStatus.Ready || MemberInfo == null)
            {
                _hoverRow = _hoverKick = _pressedRow = _pressedKick = false;
                return;
            }

            Rectangle rect = DisplayRectangle;
            _kickRect = CanKick
                ? new Rectangle(rect.Right - 22, rect.Y + 4, 18, 18)
                : Rectangle.Empty;

            var mouse = MuGame.Instance.UiMouseState;
            var prev = MuGame.Instance.PrevUiMouseState;
            Point pos = mouse.Position;
            bool down = mouse.LeftButton == ButtonState.Pressed;
            bool prevDown = prev.LeftButton == ButtonState.Pressed;

            bool inside = rect.Contains(pos);
            bool inKick = CanKick && _kickRect.Contains(pos);

            _hoverRow = inside && !inKick;
            _hoverKick = inKick;

            if (down && !prevDown)
            {
                _pressedKick = inKick;
                _pressedRow = inside && !inKick;
            }
            else if (!down && prevDown)
            {
                if (_pressedKick && inKick)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    var cs = MuGame.Network?.GetCharacterService();
                    _ = cs?.SendPartyKickRequestAsync(MemberInfo.Index);
                }
                else if (_pressedRow && inside && !inKick && !IsCurrentPlayer)
                {
                    TryWalkToTeammate();
                }

                _pressedKick = false;
                _pressedRow = false;
            }
            else if (!down)
            {
                _pressedKick = false;
                _pressedRow = false;
            }
        }

        private void TryWalkToTeammate()
        {
            if (MemberInfo == null || Scene is not GameScene gs || gs.World == null)
                return;

            if (gs.World.MapId != MemberInfo.MapId)
            {
                string mapName = MapDatabase.GetMapName(MemberInfo.MapId);
                gs.ChatLog?.AddMessage("队伍", $"队友 {MemberInfo.Name} 当前在 {mapName} ({MemberInfo.PositionX}, {MemberInfo.PositionY})。", MessageType.System);
                return;
            }

            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
            gs.AutoWalk?.StartToTile($"队友·{MemberInfo.Name}", new Vector2(MemberInfo.PositionX, MemberInfo.PositionY));
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || Status != GameControlStatus.Ready || MemberInfo == null)
                return;

            var sb = GraphicsManager.Instance.Sprite;
            var pixel = GraphicsManager.Instance.Pixel;
            if (sb == null || pixel == null)
                return;

            Rectangle rect = DisplayRectangle;
            float hp = Math.Clamp(MemberInfo.HealthPercentage, 0f, 1f);
            double t = gameTime?.TotalGameTime.TotalSeconds ?? 0.0;

            // 1. Card backdrop & border
            Color bg = IsCurrentPlayer
                ? (_hoverRow ? Color.Lerp(CardBgSelf, Color.White, 0.06f) : CardBgSelf)
                : (_hoverRow ? CardBgHover : CardBgNormal);
            Color border = IsCurrentPlayer ? CardBorderSelf : (_hoverRow ? new Color(142, 126, 84) : CardBorderNormal);

            sb.Draw(pixel, rect, bg * (0.90f * Alpha));
            UiDrawHelper.DrawBorder(sb, rect, border * (0.82f * Alpha), 1);

            // Subtle top inner sheen
            sb.Draw(pixel, new Rectangle(rect.X + 4, rect.Y + 1, Math.Max(1, rect.Width - 6), 1), Color.White * (0.06f * Alpha));

            // 2. Left 3px role accent bar (Gold = Leader, Jade = Self, SkyBlue = Teammate)
            Color accent = IsLeader ? AccentLeader : (IsCurrentPlayer ? AccentSelf : AccentTeammate);
            sb.Draw(pixel, new Rectangle(rect.X + 1, rect.Y + 1, 3, Math.Max(1, rect.Height - 2)), accent * (0.95f * Alpha));

            // 3. Top row: Leader crown + Name + Offline mini crescent moon + optional Leader kick ×
            int contentLeft = rect.X + 9;
            int contentRight = rect.Right - 6;
            int nameX = contentLeft;

            if (IsLeader)
            {
                DrawMiniCrown(sb, pixel, nameX, rect.Y + 6, AccentLeader * Alpha);
                nameX += 14;
            }

            int rightReserved = CanKick ? 22 : 4;
            int offlineIconSlot = IsOfflineLeveling ? 17 : 0;
            int maxNameWidth = Math.Max(40, contentRight - rightReserved - offlineIconSlot - nameX);

            string displayName = MemberInfo.Name ?? string.Empty;
            float nameFontSize = OrnateDraw.FitSize(displayName, 12.2f, maxNameWidth, 9.5f);
            Color nameColor = hp <= 0.28f
                ? new Color(255, 118, 118)
                : (IsLeader ? new Color(255, 236, 174) : Color.White);

            Rectangle nameArea = new(nameX, rect.Y + 2, maxNameWidth, 18);
            OrnateDraw.TextLeft(sb, displayName, nameArea, nameFontSize, nameColor, Alpha, bold: true);

            if (IsOfflineLeveling)
            {
                float measuredW = MathF.Min(maxNameWidth, OrnateDraw.Measure(displayName, nameFontSize).X);
                int moonX = nameX + (int)MathF.Ceiling(measuredW) + 4;
                int moonY = rect.Y + 4;
                DrawMiniOfflineMoon(sb, pixel, moonX, moonY, 13, t, Alpha);
            }

            if (CanKick && !_kickRect.IsEmpty)
            {
                Color kickBg = _pressedKick
                    ? new Color(118, 28, 34)
                    : (_hoverKick ? new Color(96, 26, 32) : new Color(46, 20, 26));
                Color kickBorder = _hoverKick ? new Color(230, 102, 102) : new Color(152, 68, 72);
                sb.Draw(pixel, _kickRect, kickBg * (0.92f * Alpha));
                UiDrawHelper.DrawBorder(sb, _kickRect, kickBorder * (0.85f * Alpha), 1);
                OrnateDraw.TextCentered(sb, "×", _kickRect, 11.5f, new Color(248, 212, 212), Alpha, bold: true);
            }

            // 4. Middle row: 5-segment ruby/amber/crimson HP bar + right-aligned %
            int barX = contentLeft;
            int barY = rect.Y + 23;
            int barH = 6;
            int pctAreaW = 36;
            int barTotalW = Math.Max(60, contentRight - barX - pctAreaW - 4);
            const int segments = 5;
            const int segGap = 2;
            int segW = Math.Max(4, (barTotalW - segGap * (segments - 1)) / segments);

            float lowPulse = hp <= 0.28f ? (0.68f + 0.32f * MathF.Sin((float)(t * 7.5))) : 1f;
            Color fillCol = hp <= 0.28f
                ? new Color(246, 48, 58) * lowPulse
                : (hp <= 0.55f ? new Color(236, 152, 42) : new Color(224, 52, 58));
            Color glossCol = hp <= 0.28f
                ? new Color(255, 148, 152) * (0.55f * lowPulse)
                : (hp <= 0.55f ? new Color(255, 216, 128) * 0.50f : new Color(255, 138, 142) * 0.48f);

            for (int i = 0; i < segments; i++)
            {
                int sx = barX + i * (segW + segGap);
                var segRect = new Rectangle(sx, barY, segW, barH);
                sb.Draw(pixel, segRect, new Color(8, 10, 16) * (0.92f * Alpha));
                UiDrawHelper.DrawBorder(sb, segRect, new Color(46, 52, 68) * (0.70f * Alpha), 1);

                float segStart = i / (float)segments;
                float segEnd = (i + 1) / (float)segments;
                float segFill = Math.Clamp((hp - segStart) / (segEnd - segStart), 0f, 1f);
                if (segFill > 0.001f)
                {
                    int innerW = Math.Max(1, (int)MathF.Round((segW - 2) * segFill));
                    int innerH = Math.Max(1, barH - 2);
                    sb.Draw(pixel, new Rectangle(sx + 1, barY + 1, innerW, innerH), fillCol * Alpha);
                    sb.Draw(pixel, new Rectangle(sx + 1, barY + 1, innerW, 1), glossCol * Alpha);
                }
            }

            int hpPct = (int)MathF.Round(hp * 100f);
            Color pctCol = hp <= 0.28f
                ? new Color(255, 104, 104)
                : (hp <= 0.55f ? new Color(248, 194, 88) : new Color(220, 238, 228));
            Rectangle pctRect = new(contentRight - pctAreaW, barY - 4, pctAreaW, 14);
            OrnateDraw.TextRight(sb, $"{hpPct}%", pctRect, 10.5f, pctCol, Alpha, bold: true);

            // 5. Bottom row: Map name + (X, Y) + right micro tag ("离线" / "自己")
            string mapName = MapDatabase.GetMapName(MemberInfo.MapId);
            string locText = $"{mapName} ({MemberInfo.PositionX},{MemberInfo.PositionY})";
            string tagText = IsOfflineLeveling
                ? (Localization.Loc.IsChinese ? "离线" : "OFF")
                : (IsCurrentPlayer ? (Localization.Loc.IsChinese ? "自己" : "ME") : string.Empty);

            int tagWidth = string.IsNullOrEmpty(tagText) ? 0 : 28;
            int maxLocW = Math.Max(48, contentRight - contentLeft - tagWidth - 4);
            float locFont = OrnateDraw.FitSize(locText, 10f, maxLocW, 8.5f);
            Rectangle locRect = new(contentLeft, rect.Y + 31, maxLocW, 14);
            OrnateDraw.TextLeft(sb, locText, locRect, locFont, TextSub, Alpha);

            if (!string.IsNullOrEmpty(tagText))
            {
                Color tagCol = IsOfflineLeveling ? OfflineCyan : AccentSelf;
                Rectangle tagRect = new(contentRight - tagWidth, rect.Y + 31, tagWidth, 14);
                OrnateDraw.TextRight(sb, tagText, tagRect, 9.8f, tagCol, Alpha, bold: true);
            }
        }

        private static void DrawMiniCrown(SpriteBatch sb, Texture2D pixel, int x, int y, Color gold)
        {
            // Crisp 11x8 pixel royal crown silhouette with bright top jewels
            sb.Draw(pixel, new Rectangle(x, y + 6, 11, 2), gold);
            sb.Draw(pixel, new Rectangle(x + 1, y + 4, 9, 2), gold);
            sb.Draw(pixel, new Rectangle(x + 1, y + 2, 2, 2), gold);
            sb.Draw(pixel, new Rectangle(x + 4, y + 1, 3, 3), gold);
            sb.Draw(pixel, new Rectangle(x + 8, y + 2, 2, 2), gold);
            Color glint = new Color(255, 250, 224);
            sb.Draw(pixel, new Rectangle(x + 1, y + 1, 1, 1), glint);
            sb.Draw(pixel, new Rectangle(x + 5, y, 1, 1), glint);
            sb.Draw(pixel, new Rectangle(x + 9, y + 1, 1, 1), glint);
        }

        private static void DrawMiniOfflineMoon(SpriteBatch sb, Texture2D pixel, int x, int y, int size, double t, float alpha)
        {
            float pulse = 0.85f + 0.15f * MathF.Sin((float)(t * 2.8));
            Texture2D moonTex = OrnateAssets.Get(OfflineMoonEmblemPath);
            if (moonTex != null && !moonTex.IsDisposed)
            {
                sb.Draw(moonTex, new Rectangle(x, y, size, size), Color.White * (pulse * alpha));
                return;
            }

            // Crisp vector crescent fallback
            int cx = x + size / 2;
            int cy = y + size / 2;
            float r = size * 0.42f;
            float cutDx = r * 0.48f;
            float cutDy = -r * 0.16f;
            float cutR = r * 0.82f;
            Color col = OfflineCyan * (pulse * alpha);
            int lim = (int)MathF.Ceiling(r);
            for (int dy = -lim; dy <= lim; dy++)
            {
                for (int dx = -lim; dx <= lim; dx++)
                {
                    if (dx * dx + dy * dy > r * r)
                        continue;
                    float cdx = dx - cutDx;
                    float cdy = dy - cutDy;
                    if (cdx * cdx + cdy * cdy < cutR * cutR)
                        continue;
                    sb.Draw(pixel, new Rectangle(cx + dx, cy + dy, 1, 1), col);
                }
            }
        }
    }
}
