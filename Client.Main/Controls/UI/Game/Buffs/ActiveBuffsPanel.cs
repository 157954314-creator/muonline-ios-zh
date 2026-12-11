#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Client.Main.Controls.UI.Game.Map;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Controllers;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Game.Buffs
{
    /// <summary>
    /// Transparent container that lays out buff icon slots in a grid.
    /// </summary>
    public sealed class ActiveBuffsPanel : UIControl
    {
        private readonly CharacterState _characterState;
        private readonly CurrentLocationControl _locationControl;
        private readonly List<BuffSlotControl> _buffSlots = new();

        private const int MaxVisibleBuffs = 32;
        private const int BuffsPerRow = 10;

        private static bool IsMobile => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

        private int _slotWidth = BuffSlotControl.DefaultSlotWidth;
        private int _slotHeight = BuffSlotControl.DefaultSlotHeight;
        private int _spacing = 3;
        private int _visibleBuffCount;
        private Rectangle _charmDividerLocalRect = Rectangle.Empty;

        private Point _lastVirtualSize = Point.Zero;

        private bool IsSeason6 => UiThemeManager.CurrentId == UiThemeId.Season6;

        public ActiveBuffsPanel(CharacterState characterState, CurrentLocationControl locationControl)
        {
            _characterState = characterState;
            _locationControl = locationControl;

            AutoViewSize = false;
            Interactive = false;
            BackgroundColor = Color.Transparent;
            BorderColor = Color.Transparent;
            BorderThickness = 0;

            for (int i = 0; i < MaxVisibleBuffs; i++)
            {
                var slot = new BuffSlotControl
                {
                    Visible = false,
                    X = 0,
                    Y = 0
                };

                _buffSlots.Add(slot);
                Controls.Add(slot);
            }

            _characterState.ActiveBuffsChanged += OnActiveBuffsChanged;
            _characterState.InventoryChanged += OnActiveBuffsChanged;

            RefreshViewportScale(force: true);
            UpdateBuffDisplay();
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            RefreshViewportScale();
            UpdateAnchorPosition();
        }

        protected override void OnThemeChanged(UiThemeChangedEventArgs e)
        {
            base.OnThemeChanged(e);
            _lastVirtualSize = Point.Zero;
            RefreshViewportScale(force: true);
        }

        public override void Draw(GameTime gameTime)
        {
            if (Status != GameControlStatus.Ready || !Visible || _visibleBuffCount <= 0)
            {
                return;
            }

            var spriteBatch = GraphicsManager.Instance.Sprite;
            if (spriteBatch == null)
            {
                return;
            }

            SpriteBatchScope? scope = null;
            if (!SpriteBatchScope.BatchIsBegun)
            {
                scope = new SpriteBatchScope(
                    spriteBatch,
                    SpriteSortMode.Deferred,
                    BlendState.AlphaBlend,
                    SamplerState.LinearClamp,
                    transform: UiScaler.SpriteTransform);
            }

            try
            {
                var controls = Controls.GetSnapshotArray();
                for (int i = 0; i < controls.Length; i++)
                {
                    controls[i].Draw(gameTime);
                }

                DrawCharmDivider(spriteBatch);
            }
            finally
            {
                scope?.Dispose();
            }
        }

        private void DrawCharmDivider(SpriteBatch spriteBatch)
        {
            if (_charmDividerLocalRect.IsEmpty)
            {
                return;
            }

            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null)
            {
                return;
            }

            Rectangle panelRect = DisplayRectangle;
            int x = panelRect.X + _charmDividerLocalRect.X;
            int y = panelRect.Y + _charmDividerLocalRect.Y;
            int h = _charmDividerLocalRect.Height;

            // Subtle dark shadow + crisp warm-gold vertical divider separating active skill buffs from backpack charms.
            spriteBatch.Draw(pixel, new Rectangle(x - 1, y, 3, h), new Color(10, 12, 16, 175) * Alpha);
            spriteBatch.Draw(pixel, new Rectangle(x, y + 1, 1, Math.Max(1, h - 2)), new Color(218, 178, 86, 225) * Alpha);
            // Small top/bottom gold diamond accents
            spriteBatch.Draw(pixel, new Rectangle(x - 1, y + h / 2 - 1, 3, 3), new Color(245, 214, 126, 240) * Alpha);
        }

        public override void Dispose()
        {
            _characterState.ActiveBuffsChanged -= OnActiveBuffsChanged;
            _characterState.InventoryChanged -= OnActiveBuffsChanged;
            base.Dispose();
        }

        private void OnActiveBuffsChanged()
        {
            MuGame.ScheduleOnMainThread(UpdateBuffDisplay);
        }

        private void RefreshViewportScale(bool force = false)
        {
            Point virtualSize = UiScaler.VirtualSize;
            if (!force && virtualSize == _lastVirtualSize)
            {
                return;
            }

            _lastVirtualSize = virtualSize;

            float scaleX = virtualSize.X / (IsSeason6 ? 1280f : 1024f);
            float scaleY = virtualSize.Y / (IsSeason6 ? 720f : 768f);
            float scale = IsSeason6
                ? Math.Clamp(MathF.Min(scaleX, scaleY), 0.90f, 1.20f)
                : Math.Clamp(MathF.Min(scaleX, scaleY), 0.82f, 1.25f);

            if (IsMobile)
            {
                // Slightly larger, crisp touch-friendly buff & passive-charm icons on the fixed second row.
                _slotWidth = ScaleValue(36, scale);
                _slotHeight = ScaleValue(46, scale);
                _spacing = ScaleValue(5, scale);
            }
            else
            {
                _slotWidth = ScaleValue(BuffIconAtlas.IconWidth + (IsSeason6 ? 8 : 4), scale);
                _slotHeight = ScaleValue(BuffIconAtlas.IconHeight + (IsSeason6 ? 8 : 4), scale);
                _spacing = ScaleValue(IsSeason6 ? 4 : 3, scale);
            }

            for (int i = 0; i < _buffSlots.Count; i++)
            {
                _buffSlots[i].SetSlotSize(_slotWidth, _slotHeight);
            }

            UpdateBuffDisplay();
            UpdateAnchorPosition();
        }

        private void UpdateBuffDisplay()
        {
            var sortedBuffs = _characterState.GetActiveBuffs()
                .Where(b => BuffIconAtlas.ShouldRender(b.EffectId))
                .ToList();

            var activeBuffs = OrderLikeReferenceClient(sortedBuffs).ToList();
            int skillBuffCount = activeBuffs.Count;

            // Append active passive inventory charms (SD/AG Auras, Figurines, Oak Charms, Worn Horseshoe)
            // using their actual 3D item icons + gold frames so players never confuse them with class skills.
            var charmSummary = PassiveCharmHelper.Analyze(_characterState);
            if (charmSummary.HasAny)
            {
                bool zh = Localization.Loc.IsChinese;
                for (int i = 0; i < charmSummary.ActiveCharms.Count; i++)
                {
                    var charm = charmSummary.ActiveCharms[i];
                    activeBuffs.Add(new ActiveBuffState
                    {
                        EffectId = charm.IconEffectId,
                        IsPassiveCharm = true,
                        CharmItemGroup = 13,
                        CharmItemId = charm.ItemId,
                        CharmBadge = charm.BadgeText,
                        ActivatedAt = DateTime.UtcNow,
                        Name = zh ? $"{charm.Name}（背包生效中）" : $"{charm.Name} (Active)",
                        ValueText = charm.DetailText
                    });
                }
            }

            if (activeBuffs.Count > MaxVisibleBuffs)
                activeBuffs.RemoveRange(MaxVisibleBuffs, activeBuffs.Count - MaxVisibleBuffs);

            _visibleBuffCount = activeBuffs.Count;
            _charmDividerLocalRect = Rectangle.Empty;

            bool hasBothGroups = skillBuffCount > 0 && _visibleBuffCount > skillBuffCount;
            int dividerRow = hasBothGroups ? skillBuffCount / BuffsPerRow : -1;
            int dividerCol = hasBothGroups ? skillBuffCount % BuffsPerRow : 0;
            int dividerExtraGap = (hasBothGroups && dividerCol > 0) ? Math.Max(7, _spacing + 5) : 0;

            int maxRight = 0;
            int maxBottom = 0;

            for (int i = 0; i < _buffSlots.Count; i++)
            {
                if (i >= _visibleBuffCount)
                {
                    _buffSlots[i].Buff = null;
                    _buffSlots[i].Visible = false;
                    continue;
                }

                int row = i / BuffsPerRow;
                int col = i % BuffsPerRow;

                int x = col * (_slotWidth + _spacing);
                if (dividerExtraGap > 0 && i >= skillBuffCount && row == dividerRow)
                {
                    x += dividerExtraGap;
                }

                int y = row * (_slotHeight + _spacing);

                _buffSlots[i].X = x;
                _buffSlots[i].Y = y;
                _buffSlots[i].Buff = activeBuffs[i];
                _buffSlots[i].Visible = true;

                if (x + _slotWidth > maxRight) maxRight = x + _slotWidth;
                if (y + _slotHeight > maxBottom) maxBottom = y + _slotHeight;
            }

            if (dividerExtraGap > 0)
            {
                int prevRight = (dividerCol - 1) * (_slotWidth + _spacing) + _slotWidth;
                int nextLeft = dividerCol * (_slotWidth + _spacing) + dividerExtraGap;
                int divX = prevRight + (nextLeft - prevRight) / 2;
                int divY = dividerRow * (_slotHeight + _spacing) + 3;
                _charmDividerLocalRect = new Rectangle(divX, divY, 2, Math.Max(8, _slotHeight - 6));
            }

            if (_visibleBuffCount <= 0)
            {
                ControlSize = new Point(1, 1);
                ViewSize = ControlSize;
                return;
            }

            ControlSize = new Point(Math.Max(1, maxRight), Math.Max(1, maxBottom));
            ViewSize = ControlSize;

            UpdateAnchorPosition();
        }

        private void UpdateAnchorPosition()
        {
            if (_locationControl == null)
            {
                return;
            }

            Point virtualSize = UiScaler.VirtualSize;
            Point anchor;
            if (IsMobile)
            {
                // Top-right zone immediately to the left of the MiniMap button (48x48 at Y=26, right inset 14),
                // and when the corner MiniMap is open, smoothly shifts left of the radar to avoid overlapping it.
                int rightAnchor = virtualSize.X - UiScaler.SafeInsetRight - 48 - 14 - 10;
                Rectangle openMiniMap = MiniMapControl.ActiveMobileBounds;
                if (!openMiniMap.IsEmpty)
                {
                    rightAnchor = Math.Min(rightAnchor, openMiniMap.Left - 8);
                }
                int alignedX = rightAnchor - ViewSize.X;
                int alignedY = 26 + Math.Max(0, (48 - _slotHeight) / 2);
                anchor = new Point(alignedX, alignedY);
            }
            else
            {
                anchor = _locationControl.GetBuffAnchor(_spacing + 2);
            }

            int rightLimit = Math.Max(0, virtualSize.X - ViewSize.X - 8);
            int bottomLimit = Math.Max(0, virtualSize.Y - ViewSize.Y - 8);

            X = Math.Clamp(anchor.X, 0, rightLimit);
            Y = Math.Clamp(anchor.Y, 0, bottomLimit);
        }

        private static int ScaleValue(int value, float scale)
        {
            return Math.Max(1, (int)MathF.Round(value * scale));
        }

        private static IEnumerable<ActiveBuffState> OrderLikeReferenceClient(IReadOnlyList<ActiveBuffState> buffs)
        {
            var ordered = new LinkedList<ActiveBuffState>();

            foreach (var buff in buffs)
            {
                if (BuffIconAtlas.IsDebuff(buff.EffectId))
                {
                    ordered.AddLast(buff);
                }
                else
                {
                    ordered.AddFirst(buff);
                }
            }

            return ordered;
        }
    }
}
