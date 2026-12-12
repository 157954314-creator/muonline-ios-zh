#nullable enable
using System;
using System.Collections.Generic;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Command;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Core.Models;
using Client.Main.Graphics;
using Client.Main.Helpers;
using Client.Main.Models;
using Client.Main.Objects.Player;
using Client.Main.Scenes;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI.Game
{
    /// <summary>
    /// Minimalist dark-obsidian & brushed antique-gold player interaction HUD:
    /// 1) Top-center compact Target Bar when a player is selected in the 3D world (1-tap Trade/Party/Whisper/Shop/Friend/Follow/Duel).
    /// 2) Crowded-town Overlap Disambiguation Bubble right next to the tap point when 2+ players stand on top of each other.
    /// </summary>
    public sealed class PlayerTargetBarControl : UIControl
    {
        public readonly record struct TargetCandidate(ushort Id, string Name, int DistanceTiles, bool HasShop);

        private static readonly (CommandWindow.SocialCommand Cmd, string Label)[] BarActions =
        {
            (CommandWindow.SocialCommand.Trade, "交易"),
            (CommandWindow.SocialCommand.Party, "组队"),
            (CommandWindow.SocialCommand.Whisper, "私聊"),
            (CommandWindow.SocialCommand.Buy, "摊位"),
            (CommandWindow.SocialCommand.AddFriend, "好友"),
            (CommandWindow.SocialCommand.Follow, "跟随"),
            (CommandWindow.SocialCommand.Duel, "决斗"),
        };

        private static readonly Color ObsidianTop = new(24, 23, 28);
        private static readonly Color ObsidianBot = new(11, 10, 14);
        private static readonly Color GoldTrim = new(166, 136, 84);
        private static readonly Color GoldBright = new(236, 204, 130);
        private static readonly Color GoldDim = new(96, 80, 52);

        private readonly GameScene _scene;

        private ushort _targetId;
        private string _targetName = string.Empty;
        private int _targetDist;
        private bool _targetHasShop;

        private readonly List<TargetCandidate> _overlapCandidates = new();
        private Point _overlapAnchor;
        private Rectangle _overlapRect;

        private Rectangle _barRect;
        private Rectangle _barCloseRect;
        private readonly Rectangle[] _barActionRects = new Rectangle[BarActions.Length];

        private int _hoveredAction = -1;
        private bool _hoveredClose;
        private int _hoveredOverlapIdx = -1;

        public bool HasTarget => _targetId != 0;
        public bool HasOverlapPicker => _overlapCandidates.Count > 0;
        public ushort TargetPlayerId => _targetId;

        public PlayerTargetBarControl(GameScene scene)
        {
            _scene = scene ?? throw new ArgumentNullException(nameof(scene));
            AutoViewSize = false;
            Interactive = true;
            Visible = false;
            BackgroundColor = Color.Transparent;
            BorderColor = Color.Transparent;
            BorderThickness = 0;
            SyncFullViewportBounds();
        }

        private void SyncFullViewportBounds()
        {
            Point vs = UiScaler.VirtualSize;
            X = 0;
            Y = 0;
            ControlSize = vs;
            ViewSize = vs;
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            SyncFullViewportBounds();
            LayoutAll();
        }

        public void SelectPlayer(ushort playerId, string playerName)
        {
            if (playerId == 0 || string.IsNullOrWhiteSpace(playerName))
                return;

            _overlapCandidates.Clear();
            _targetId = playerId;
            _targetName = playerName;
            RefreshTargetLiveMeta();
            SyncFullViewportBounds();
            LayoutAll();
            Visible = true;
            BringToFront();
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
        }

        public void ShowOverlapPicker(IReadOnlyList<TargetCandidate> candidates, Point anchor)
        {
            _overlapCandidates.Clear();
            int limit = Math.Min(6, candidates.Count);
            for (int i = 0; i < limit; i++)
                _overlapCandidates.Add(candidates[i]);

            if (_overlapCandidates.Count == 0)
                return;

            if (_overlapCandidates.Count == 1)
            {
                SelectPlayer(_overlapCandidates[0].Id, _overlapCandidates[0].Name);
                return;
            }

            _overlapAnchor = anchor;
            SyncFullViewportBounds();
            LayoutAll();
            Visible = true;
            BringToFront();
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
        }

        public void ClearAll()
        {
            _targetId = 0;
            _targetName = string.Empty;
            _overlapCandidates.Clear();
            _hoveredAction = -1;
            _hoveredClose = false;
            _hoveredOverlapIdx = -1;
            Visible = false;
        }

        public void HideOverlapPicker()
        {
            _overlapCandidates.Clear();
            _hoveredOverlapIdx = -1;
            if (_targetId == 0)
                Visible = false;
        }

        private bool IsTargetStillInScope()
        {
            if (_targetId == 0)
                return false;

            if (_scene.World is WalkableWorldControl ww &&
                ww.WalkerObjectsById.TryGetValue(_targetId, out var walker) &&
                walker is PlayerObject po &&
                po.World == _scene.World)
            {
                return true;
            }

            var scope = MuGame.Network?.GetScopeManager();
            if (scope != null)
            {
                foreach (var obj in scope.GetScopeItems(ScopeObjectType.Player))
                {
                    if (obj is PlayerScopeObject p && p.Id == _targetId)
                        return true;
                }
            }
            return false;
        }

        private void RefreshTargetLiveMeta()
        {
            if (_targetId == 0)
                return;

            var heroLoc = _scene.Hero?.Location ?? Vector2.Zero;
            var charState = MuGame.Network?.GetCharacterState();
            _targetHasShop = charState != null &&
                             charState.PlayerShopTitles.TryGet(_targetId, out string title) &&
                             !string.IsNullOrWhiteSpace(title);

            if (_scene.World is WalkableWorldControl ww &&
                ww.WalkerObjectsById.TryGetValue(_targetId, out var walker) &&
                walker is PlayerObject po)
            {
                _targetDist = (int)MathF.Round(Vector2.Distance(heroLoc, po.Location));
                return;
            }

            var scope = MuGame.Network?.GetScopeManager();
            if (scope != null)
            {
                foreach (var obj in scope.GetScopeItems(ScopeObjectType.Player))
                {
                    if (obj is PlayerScopeObject p && p.Id == _targetId)
                    {
                        _targetDist = (int)MathF.Round(Vector2.Distance(heroLoc, new Vector2(p.PositionX, p.PositionY)));
                        return;
                    }
                }
            }
        }

        private void LayoutAll()
        {
            Point vs = UiScaler.VirtualSize;

            if (_targetId != 0)
            {
                const int barH = 44;
                const int padX = 10;
                const int btnW = 46;
                const int btnH = 28;
                const int btnGap = 5;
                const int closeW = 26;
                int infoW = Math.Clamp(vs.X < 1000 ? 136 : 168, 120, 180);
                int actionsTotalW = BarActions.Length * btnW + (BarActions.Length - 1) * btnGap;
                int barW = Math.Min(vs.X - 24, padX + infoW + 8 + actionsTotalW + 8 + closeW + padX);
                int barX = (vs.X - barW) / 2;
                int barY = 76; // Safely below top-left bar (Y=16..74) and above center battlefield
                _barRect = new Rectangle(barX, barY, barW, barH);

                int btnY = barY + (barH - btnH) / 2;
                _barCloseRect = new Rectangle(_barRect.Right - padX - closeW, btnY, closeW, btnH);

                int actualBtnW = Math.Max(34, (_barCloseRect.X - 8 - (_barRect.X + padX + infoW + 8) - (BarActions.Length - 1) * btnGap) / BarActions.Length);
                int curX = _barCloseRect.X - 8 - (BarActions.Length * actualBtnW + (BarActions.Length - 1) * btnGap);
                for (int i = 0; i < BarActions.Length; i++)
                {
                    _barActionRects[i] = new Rectangle(curX, btnY, actualBtnW, btnH);
                    curX += actualBtnW + btnGap;
                }
            }
            else
            {
                _barRect = Rectangle.Empty;
                _barCloseRect = Rectangle.Empty;
            }

            if (_overlapCandidates.Count > 0)
            {
                const int bubW = 224;
                const int hdrH = 26;
                const int rowH = 32;
                const int pad = 6;
                int bubH = hdrH + _overlapCandidates.Count * rowH + pad;

                int bx = _overlapAnchor.X + 14;
                int by = _overlapAnchor.Y - bubH / 2;
                if (bx + bubW > vs.X - 12)
                    bx = _overlapAnchor.X - bubW - 14;
                bx = Math.Clamp(bx, 12, Math.Max(12, vs.X - bubW - 12));
                by = Math.Clamp(by, 68, Math.Max(68, vs.Y - bubH - 86));
                _overlapRect = new Rectangle(bx, by, bubW, bubH);
            }
            else
            {
                _overlapRect = Rectangle.Empty;
            }
        }

        private Rectangle GetOverlapRowRect(int idx)
            => new(_overlapRect.X + 6, _overlapRect.Y + 26 + idx * 32, _overlapRect.Width - 12, 30);

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (!Visible)
                return;

            if (_targetId != 0)
            {
                if (!IsTargetStillInScope())
                {
                    _targetId = 0;
                    _targetName = string.Empty;
                    if (_overlapCandidates.Count == 0)
                    {
                        Visible = false;
                        return;
                    }
                }
                else
                {
                    RefreshTargetLiveMeta();
                }
            }

            SyncFullViewportBounds();
            LayoutAll();

            var mouse = MuGame.Instance.UiMouseState;
            var prev = MuGame.Instance.PrevUiMouseState;
            Point pos = mouse.Position;

            bool overBar = !_barRect.IsEmpty && _barRect.Contains(pos);
            bool overBubble = !_overlapRect.IsEmpty && _overlapRect.Contains(pos);
            bool leftPressed = mouse.LeftButton == ButtonState.Pressed;
            bool leftJustReleased = prev.LeftButton == ButtonState.Pressed && !leftPressed;
            bool leftJustPressed = leftPressed && prev.LeftButton == ButtonState.Released;

            if (overBar || overBubble)
            {
                if (leftPressed || leftJustPressed || leftJustReleased)
                    _scene.SetMouseInputConsumed();
            }

            _hoveredClose = overBar && _barCloseRect.Contains(pos);
            _hoveredAction = -1;
            if (overBar && !_hoveredClose)
            {
                for (int i = 0; i < _barActionRects.Length; i++)
                {
                    if (_barActionRects[i].Contains(pos))
                    {
                        _hoveredAction = i;
                        break;
                    }
                }
            }

            _hoveredOverlapIdx = -1;
            if (overBubble)
            {
                for (int i = 0; i < _overlapCandidates.Count; i++)
                {
                    if (GetOverlapRowRect(i).Contains(pos))
                    {
                        _hoveredOverlapIdx = i;
                        break;
                    }
                }
            }

            if (!leftJustReleased)
                return;

            // Overlap picker takes priority
            if (_overlapCandidates.Count > 0)
            {
                if (_hoveredOverlapIdx >= 0 && _hoveredOverlapIdx < _overlapCandidates.Count)
                {
                    var chosen = _overlapCandidates[_hoveredOverlapIdx];
                    SelectPlayer(chosen.Id, chosen.Name);
                    _scene.SetMouseInputConsumed();
                    return;
                }

                if (!overBubble)
                {
                    HideOverlapPicker();
                }
            }

            if (overBar && _targetId != 0)
            {
                if (_hoveredClose)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    ClearAll();
                    _scene.SetMouseInputConsumed();
                    return;
                }

                if (_hoveredAction >= 0 && _hoveredAction < BarActions.Length)
                {
                    var cmd = BarActions[_hoveredAction].Cmd;
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _scene.CommandWindow?.ExecuteSocialCommand(cmd, _targetId, _targetName);
                    if (cmd is CommandWindow.SocialCommand.Trade or CommandWindow.SocialCommand.Buy or CommandWindow.SocialCommand.Whisper)
                    {
                        ClearAll();
                    }
                    _scene.SetMouseInputConsumed();
                }
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible)
                return;

            SpriteBatch? sb = GraphicsManager.Instance?.Sprite;
            Texture2D? pixel = GraphicsManager.Instance?.Pixel;
            if (sb == null || pixel == null)
                return;

            SpriteBatchScope? scope = null;
            if (!SpriteBatchScope.BatchIsBegun)
            {
                scope = new SpriteBatchScope(
                    sb,
                    SpriteSortMode.Deferred,
                    BlendState.AlphaBlend,
                    GraphicsManager.GetQualityLinearSamplerState(),
                    transform: UiScaler.SpriteTransform);
            }

            try
            {
                float alpha = Alpha;

                if (_targetId != 0 && !_barRect.IsEmpty)
                {
                    DrawTargetBar(sb, pixel, alpha);
                }

                if (_overlapCandidates.Count > 0 && !_overlapRect.IsEmpty)
                {
                    DrawOverlapBubble(sb, pixel, alpha);
                }
            }
            finally
            {
                scope?.Dispose();
            }
        }

        private void DrawTargetBar(SpriteBatch sb, Texture2D pixel, float alpha)
        {
            Rectangle r = _barRect;
            sb.Draw(pixel, new Rectangle(r.X - 2, r.Y - 1, r.Width + 4, r.Height + 4), Color.Black * (0.48f * alpha));
            UiDrawHelper.DrawVerticalGradient(sb, r, ObsidianTop * (0.95f * alpha), ObsidianBot * (0.98f * alpha), 10);
            UiDrawHelper.DrawBorder(sb, r, GoldTrim * (0.92f * alpha), 1);
            sb.Draw(pixel, new Rectangle(r.X + 2, r.Y + 1, r.Width - 4, 1), GoldBright * (0.35f * alpha));

            int infoLeft = r.X + 10;
            int infoRight = _barActionRects[0].X - 8;
            int infoW = Math.Max(60, infoRight - infoLeft);
            var nameRect = new Rectangle(infoLeft, r.Y + 4, infoW, 20);
            var subRect = new Rectangle(infoLeft, r.Y + 23, infoW, 17);

            float nameFit = OrnateDraw.FitSize(_targetName, 13.5f, infoW, 10.5f);
            OrnateDraw.TextLeft(sb, _targetName, nameRect, nameFit, GoldBright, alpha, bold: true);

            string subText = _targetHasShop ? $"摆摊中 · 距 {_targetDist} 格" : $"距离 {_targetDist} 格";
            Color subColor = _targetHasShop ? new Color(255, 214, 108) : new Color(172, 182, 198);
            OrnateDraw.TextLeft(sb, subText, subRect, 11f, subColor, alpha);

            for (int i = 0; i < BarActions.Length; i++)
            {
                var (cmd, label) = BarActions[i];
                Rectangle br = _barActionRects[i];
                bool hover = i == _hoveredAction;
                bool highlight = cmd == CommandWindow.SocialCommand.Buy && _targetHasShop;

                Color top = highlight
                    ? new Color(88, 66, 26, 238)
                    : (hover ? new Color(64, 52, 30, 238) : new Color(28, 27, 34, 232));
                Color bot = highlight
                    ? new Color(46, 34, 14, 245)
                    : (hover ? new Color(34, 28, 16, 244) : new Color(14, 14, 18, 240));
                Color rim = highlight || hover ? GoldBright : GoldDim;
                Color txt = highlight || hover ? Color.White : new Color(230, 222, 206);

                UiDrawHelper.DrawVerticalGradient(sb, br, top * alpha, bot * alpha, 6);
                UiDrawHelper.DrawBorder(sb, br, rim * (0.92f * alpha), 1);
                OrnateDraw.TextCentered(sb, label, br, 12f, txt, alpha, bold: highlight || hover);
            }

            // Close button
            Color cTop = _hoveredClose ? new Color(128, 42, 42, 240) : new Color(40, 24, 26, 230);
            Color cBot = _hoveredClose ? new Color(72, 22, 22, 246) : new Color(22, 14, 16, 240);
            UiDrawHelper.DrawVerticalGradient(sb, _barCloseRect, cTop * alpha, cBot * alpha, 4);
            UiDrawHelper.DrawBorder(sb, _barCloseRect, (_hoveredClose ? new Color(238, 118, 118) : GoldDim) * (0.9f * alpha), 1);
            OrnateDraw.TextCentered(sb, "×", _barCloseRect, 14f, Color.White, alpha, bold: true);
        }

        private void DrawOverlapBubble(SpriteBatch sb, Texture2D pixel, float alpha)
        {
            Rectangle r = _overlapRect;
            sb.Draw(pixel, new Rectangle(r.X - 3, r.Y - 2, r.Width + 6, r.Height + 6), Color.Black * (0.55f * alpha));
            UiDrawHelper.DrawVerticalGradient(sb, r, ObsidianTop * (0.96f * alpha), ObsidianBot * (0.98f * alpha), 10);
            UiDrawHelper.DrawBorder(sb, r, GoldTrim * (0.95f * alpha), 1);

            var hdrRect = new Rectangle(r.X + 8, r.Y + 2, r.Width - 16, 22);
            OrnateDraw.TextLeft(sb, $"选择目标 ({_overlapCandidates.Count}人重叠)", hdrRect, 11.5f, GoldBright, alpha, bold: true);
            sb.Draw(pixel, new Rectangle(r.X + 6, r.Y + 24, r.Width - 12, 1), GoldDim * (0.7f * alpha));

            for (int i = 0; i < _overlapCandidates.Count; i++)
            {
                var c = _overlapCandidates[i];
                Rectangle row = GetOverlapRowRect(i);
                bool hover = i == _hoveredOverlapIdx;

                Color bg = hover ? new Color(68, 54, 28, 236) : new Color(18, 20, 26, 210);
                Color rim = hover ? GoldBright : new Color(66, 60, 48, 160);
                sb.Draw(pixel, row, bg * alpha);
                UiDrawHelper.DrawBorder(sb, row, rim * alpha, 1);

                string right = c.HasShop ? $"[摆摊] {c.DistanceTiles}格" : $"{c.DistanceTiles}格";
                Color rightCol = c.HasShop ? new Color(255, 216, 108) : OrnateStyle.TextMuted;
                OrnateDraw.TextRight(sb, right, new Rectangle(row.Right - 84, row.Y, 78, row.Height), 11f, rightCol, alpha, bold: c.HasShop);

                var nameRect = new Rectangle(row.X + 8, row.Y, Math.Max(40, row.Width - 94), row.Height);
                float fit = OrnateDraw.FitSize(c.Name, 12.5f, nameRect.Width, 10f);
                OrnateDraw.TextLeft(sb, c.Name, nameRect, fit, hover ? Color.White : OrnateStyle.TextLight, alpha, bold: hover);
            }
        }
    }
}
