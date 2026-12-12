using System;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Core.Utilities;
using Client.Main.Controls.UI.Game.Inventory;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Game
{
    // Modern theme: the shop drawn with the ornate kit - title plaque, slot grid with rarity-rimmed items, the player's
    // Zen, Repair / Repair All buttons for repairing NPCs and ornate tooltips with the price.
    public partial class NpcShopControl
    {
        private const int OrnateSidePad = 18;
        private const int OrnateMinCellSize = 32;
        private static int OrnateMaxCellSize => IsMobileLargeShop ? 124 : (IsMobileEnlargedShop ? 68 : 56);

        private bool _ornateCompactVert;
        private Rectangle _ornateZenRect;

        private int OrnateMobilePageBarH => IsMobilePagedShop ? 48 : 0;
        private int OrnateGridTop => (_ornateCompactVert ? 56 : 60) + OrnateMobilePageBarH;
        private int OrnateAfterGridGap => _ornateCompactVert ? 10 : 12;
        private int OrnateButtonRow => _ornateCompactVert ? 38 : 40;
        private int OrnateQuickBuyRow => _ornateCompactVert ? 78 : 82;
        private int OrnateFooterHeight => 0;
        private int OrnateBottomPad => _ornateCompactVert ? 24 : 26;

        private int GetOrnateChromeHeight(bool compactVert)
        {
            int gridTop = (compactVert ? 56 : 60) + OrnateMobilePageBarH;
            int afterGridGap = compactVert ? 10 : 12;
            int buttonRow = _isRepairShop ? (compactVert ? 38 : 40) : 0;
            int quickBuyRow = compactVert ? 78 : 82;
            int bottomPad = compactVert ? 24 : 26;
            return gridTop + afterGridGap + buttonRow + quickBuyRow + bottomPad;
        }

        private static int GetTargetInventoryVisualHeight()
        {
            var inv = InventoryControl.Instance;
            if (inv == null)
                return 0;

            inv.SyncPanelScaleIfNeeded(forceDualWidth: true);
            int invH = inv.ViewSize.Y > 0
                ? (int)MathF.Round(inv.ViewSize.Y * inv.Scale)
                : inv.DisplaySize.Y;
            return invH > 200 ? invH : 0;
        }

        private int GetOrnateWindowHeight()
        {
            int natural = GRID_HEIGHT + GetOrnateChromeHeight(_ornateCompactVert);
            int targetInvH = GetTargetInventoryVisualHeight();
            return targetInvH > 0 ? Math.Max(natural, targetInvH) : natural;
        }

        private int ComputeOrnateSquareSize(out bool compactVert)
        {
            int virtualW = UiScaler.VirtualSize.X > 0 ? UiScaler.VirtualSize.X : Constants.BASE_UI_WIDTH;
            int virtualH = UiScaler.VirtualSize.Y > 0 ? UiScaler.VirtualSize.Y : Constants.BASE_UI_HEIGHT;

            compactVert = virtualH <= 760;
            int chromeHeight = GetOrnateChromeHeight(compactVert);

            // When Inventory is available, size shop cells directly against Inventory's visual height
            // so Shop and Inventory match top-to-bottom pixel-for-pixel.
            int targetInvH = GetTargetInventoryVisualHeight();
            int usableHeight = targetInvH > 0
                ? targetInvH
                : (compactVert
                    ? virtualH - 8
                    : Math.Max(712, virtualH - Math.Clamp((int)((virtualH - 720) * 0.42f) + 8, 8, 172)));

            int maxByHeight = (usableHeight - chromeHeight) / VisibleShopRows;

            // Keep generous middle space between Shop (left) and Inventory (right) at 80-110%,
            // and use tight dual-pane alignment (gap ~10px) in enlarged full-height mode (120-300%).
            var invRef = InventoryControl.Instance;
            int actualInvW = invRef != null && invRef.ViewSize.X > 0
                ? (int)MathF.Round(invRef.ViewSize.X * invRef.Scale)
                : (IsMobilePagedShop ? 420 : 312);
            int rightPanelReserved = IsMobilePagedShop ? actualInvW : 312;
            int tooltipClearance = IsMobileEnlargedShop ? 10 : (IsMobilePagedShop ? 260 : 360);
            int maxShopWidth = Math.Max(320, virtualW - rightPanelReserved - tooltipClearance - 16);
            int maxByWidth = (maxShopWidth - OrnateSidePad * 2) / SHOP_COLUMNS;

            int maxFit = Math.Max(OrnateMinCellSize, Math.Min(maxByHeight, maxByWidth));
            int capped;
            if (IsMobileEnlargedShop && !IsMobileLargeShop)
            {
                // 120%-140% (8x8): fill full vertical height cleanly matching InventoryControl (zero empty stone bands).
                capped = maxFit;
            }
            else if (IsMobileLargeShop)
            {
                float userFactor = MathHelper.Clamp(Constants.MOBILE_PANEL_SCALE, 0.80f, 3.00f);
                float t = Math.Clamp((userFactor - 1.50f) / 0.80f, 0f, 1f);
                int minLarge = Math.Min(maxFit, Math.Max(68, (int)MathF.Round(maxFit * 0.78f)));
                capped = (int)MathF.Round(MathHelper.Lerp(minLarge, maxFit, t));
            }
            else
            {
                capped = Math.Min(OrnateMaxCellSize, maxFit);
            }
            return Math.Clamp(capped, OrnateMinCellSize, OrnateMaxCellSize);
        }

        private void BuildOrnateLayout()
        {
            if (IsMobilePagedShop)
                _mobilePage = Math.Clamp(_mobilePage, 0, MobilePageCount - 1);

            _shopSquareSize = ComputeOrnateSquareSize(out _ornateCompactVert);

            int naturalHeight = GRID_HEIGHT + GetOrnateChromeHeight(_ornateCompactVert);
            int totalHeight = GetOrnateWindowHeight();
            int extraH = Math.Max(0, totalHeight - naturalHeight);
            int topSlack = extraH / 2;

            _headerRect = new Rectangle(0, 0, WINDOW_WIDTH, 52);
            _gridRect = new Rectangle(OrnateSidePad, OrnateGridTop + topSlack, GRID_WIDTH, GRID_HEIGHT);
            _gridFrameRect = _gridRect;
            if (IsMobilePagedShop)
            {
                int pageBtnW = Math.Clamp(GRID_WIDTH / 3 - 4, 108, 128);
                int pageH = 36;
                int pageY = _gridRect.Y - pageH - 10;
                _mobilePrevPageRect = new Rectangle(OrnateSidePad, pageY, pageBtnW, pageH);
                _mobileNextPageRect = new Rectangle(OrnateSidePad + GRID_WIDTH - pageBtnW, pageY, pageBtnW, pageH);
            }
            else
            {
                _mobilePrevPageRect = Rectangle.Empty;
                _mobileNextPageRect = Rectangle.Empty;
            }
            _closeButtonRect = S6ClassicFrame.GetBuiltInCloseRect(new Rectangle(0, 0, WINDOW_WIDTH, totalHeight));

            // Anchor bottom chrome (Repair + QuickBuy + Zen bar) cleanly to the bottom of the matched window height.
            int bottomChromeH = (_isRepairShop ? OrnateButtonRow : 0) + OrnateQuickBuyRow + OrnateFooterHeight + OrnateBottomPad;
            int y = Math.Max(_gridRect.Bottom + OrnateAfterGridGap, totalHeight - bottomChromeH);
            if (_isRepairShop)
            {
                int width = (GRID_WIDTH - 8) / 2;
                int btnH = _ornateCompactVert ? 34 : 36;
                _repairButtonRect = new Rectangle(OrnateSidePad, y + 2, width, btnH);
                _repairAllButtonRect = new Rectangle(OrnateSidePad + width + 8, y + 2, width, btnH);
                _buttonAreaRect = new Rectangle(OrnateSidePad, y, GRID_WIDTH, OrnateButtonRow);
                y += OrnateButtonRow;
            }
            else
            {
                _buttonAreaRect = Rectangle.Empty;
                _repairButtonRect = Rectangle.Empty;
                _repairAllButtonRect = Rectangle.Empty;
            }

            BuildQuickBuyRects(OrnateSidePad, y, GRID_WIDTH, OrnateQuickBuyRow);
            _footerRect = Rectangle.Empty;
            _ornateZenRect = Rectangle.Empty;
        }

        private void DrawOrnateShop(SpriteBatch sb)
        {
            float alpha = Alpha;
            Rectangle frame = DisplayRectangle;
            bool repairing = _shopMode == ShopMode.Repair;
            bool zh = Localization.Loc.IsChinese;
            string title = zh ? (repairing ? "修理" : "商店") : (repairing ? "Repair" : "Shop");

            S6ClassicFrame.DrawWindowFrame(sb, frame, title, alpha, titleColor: new Color(255, 224, 140));
            S6ClassicFrame.DrawBuiltInCloseHover(sb, frame, _closeHovered, alpha);

            Rectangle grid = Translate(_gridRect);
            Rectangle gridBox = new(grid.X - 4, grid.Y - 4, grid.Width + 8, grid.Height + 8);
            S6ClassicFrame.DrawTableBox(sb, gridBox, alpha, 0.58f);
            for (int row = 0; row < VisibleShopRows; row++)
            {
                for (int col = 0; col < SHOP_COLUMNS; col++)
                {
                    var cell = new Rectangle(
                        grid.X + col * SHOP_SQUARE_WIDTH,
                        grid.Y + row * SHOP_SQUARE_HEIGHT,
                        SHOP_SQUARE_WIDTH,
                        SHOP_SQUARE_HEIGHT);
                    S6ClassicFrame.DrawItemBoxCell(sb, cell, alpha);
                }
            }

            if (IsMobilePagedShop)
            {
                var pixel = GraphicsManager.Instance.Pixel;
                Rectangle prevR = Translate(_mobilePrevPageRect);
                Rectangle nextR = Translate(_mobileNextPageRect);
                Rectangle barR = new(prevR.X - 4, prevR.Y - 3, (nextR.Right - prevR.X) + 8, prevR.Height + 6);
                if (pixel != null)
                {
                    sb.Draw(pixel, barR, new Color(11, 13, 18, 224) * alpha);
                    UiDrawHelper.DrawBorder(sb, barR, new Color(116, 94, 54, 155) * alpha, 1);
                }

                DrawOrnateShopActionButton(sb, prevR, "< 上一页", _mobilePrevPageHovered, disabled: _mobilePage <= 0, accent: ShopBtnAccent.Gold, fontSize: 13.5f, alpha: alpha);
                DrawOrnateShopActionButton(sb, nextR, "下一页 >", _mobileNextPageHovered, disabled: _mobilePage >= MobilePageCount - 1, accent: ShopBtnAccent.Gold, fontSize: 13.5f, alpha: alpha);

                Rectangle pagePill = new(prevR.Right + 8, prevR.Y + 3, Math.Max(40, nextR.X - prevR.Right - 16), prevR.Height - 6);
                if (pixel != null)
                {
                    UiDrawHelper.DrawVerticalGradient(sb, pagePill, new Color(24, 22, 18, 232) * alpha, new Color(14, 13, 12, 240) * alpha, 6);
                    UiDrawHelper.DrawBorder(sb, pagePill, new Color(156, 126, 68, 175) * alpha, 1);
                }
                OrnateDraw.TextCentered(sb, $"第 {_mobilePage + 1} / {MobilePageCount} 页", pagePill, 13.5f, new Color(255, 228, 148), alpha, bold: true);
            }

            if (repairing)
            {
                Rectangle well = grid;
                well.Inflate(4, 4);
                UiDrawHelper.DrawBorder(sb, well, OrnateStyle.Danger * (0.85f * alpha), 2);
            }

            DrawOrnateItems(sb, grid, alpha);

            if (_isRepairShop)
            {
                int damagedCount = InventoryControl.Instance?.CountDamagedRepairableItems(npcDiscount: true) ?? 0;
                string repairLabel = zh ? (repairing ? "退出修理" : "单件修理") : (repairing ? "Exit Repair" : "Repair");
                string repairAllLabel = zh
                    ? (damagedCount > 0 ? $"全部修理({damagedCount})" : "全部修理")
                    : (damagedCount > 0 ? $"Repair All ({damagedCount})" : "Repair All");
                S6ClassicFrame.DrawThreeFramePillButton(
                    sb, Translate(_repairButtonRect), repairLabel,
                    _repairButtonHovered, false, selected: repairing, fontSize: 12.5f, alpha: alpha, useSmall: true);
                S6ClassicFrame.DrawThreeFramePillButton(
                    sb, Translate(_repairAllButtonRect), repairAllLabel,
                    _repairAllButtonHovered, false, fontSize: 12.5f, alpha: alpha, useSmall: true);
            }

            DrawQuickBuySection(sb);
        }

        private void DrawOrnateItems(SpriteBatch sb, Rectangle grid, float alpha)
        {
            var font = _font ?? GraphicsManager.Instance.Font;
            var pixel = GraphicsManager.Instance.Pixel;
            _jewelEntries.Clear();

            int rowStart = MobileRowStart;
            int rowEnd = MobileRowEnd;
            foreach (var item in _items)
            {
                if (item.GridPosition.Y < rowStart || item.GridPosition.Y >= rowEnd)
                    continue;

                int visualY = item.GridPosition.Y - rowStart;
                var rect = new Rectangle(
                    grid.X + item.GridPosition.X * SHOP_SQUARE_WIDTH,
                    grid.Y + visualY * SHOP_SQUARE_HEIGHT,
                    item.Definition.Width * SHOP_SQUARE_WIDTH,
                    item.Definition.Height * SHOP_SQUARE_HEIGHT);

                bool isSelected = item == _selectedShopItem;
                bool hovered = item == _hoveredItem || isSelected;
                OrnateItemUi.ItemBacking(sb, rect, hovered ? OrnateStyle.Gold : RarityColor(item), alpha);
                if (hovered)
                    sb.Draw(pixel, new Rectangle(rect.X + 2, rect.Y + 2, rect.Width - 4, rect.Height - 4), new Color(255, 214, 128) * ((isSelected ? 0.18f : 0.08f) * alpha));
                if (isSelected && pixel != null)
                    UiDrawHelper.DrawBorder(sb, rect, new Color(255, 224, 96) * alpha, 2);

                Texture2D texture = ResolveItemTexture(item, rect.Width, rect.Height, hovered);
                if (texture != null)
                {
                    sb.Draw(texture, rect, Color.White * alpha);
                    if (JewelShineOverlay.ShouldShine(item))
                        _jewelEntries.Add((item, rect));
                }
                else if (pixel != null)
                {
                    ItemGridRenderHelper.DrawItemPlaceholder(sb, pixel, font, rect, item, Theme.BgLight, Theme.TextGray * 0.8f);
                }

                if (font != null && item.Definition.BaseDurability == 0 && item.Definition.MagicDurability == 0 && item.Durability > 1)
                    ItemGridRenderHelper.DrawItemStackCount(sb, font, rect, item.Durability, Theme.TextGold, alpha);

                ItemGridRenderHelper.DrawItemLevelBadge(sb, pixel, font, rect, item.Details.Level,
                    lvl => lvl >= 9 ? Theme.AccentBright : lvl >= 7 ? Theme.Accent : lvl >= 4 ? Theme.AccentDim : Theme.TextGray,
                    new Color(0, 0, 0, 180));
            }

            if (_jewelEntries.Count > 0)
                JewelShineOverlay.DrawBatch(sb, _jewelEntries, _currentGameTime, alpha, UiScaler.SpriteTransform);
        }

        private enum ShopBtnAccent { Gold, Emerald, Crimson }

        private static void DrawOrnateShopActionButton(
            SpriteBatch sb, Rectangle rect, string label, bool hovered, bool disabled,
            ShopBtnAccent accent, float fontSize, float alpha)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null)
                return;

            Color topCol, botCol, borderCol, innerHi, textCol;
            if (disabled)
            {
                topCol = new Color(34, 34, 38, 228);
                botCol = new Color(20, 20, 24, 238);
                borderCol = new Color(84, 76, 62, 165);
                innerHi = new Color(110, 102, 86, 48);
                textCol = new Color(138, 134, 124);
            }
            else if (accent == ShopBtnAccent.Crimson)
            {
                topCol = hovered ? new Color(184, 54, 54, 248) : new Color(148, 38, 38, 244);
                botCol = new Color(86, 20, 20, 250);
                borderCol = hovered ? new Color(255, 162, 152) : new Color(224, 108, 104);
                innerHi = new Color(255, 196, 188, 95);
                textCol = Color.White;
            }
            else if (accent == ShopBtnAccent.Emerald)
            {
                topCol = hovered ? new Color(46, 132, 82, 248) : new Color(32, 98, 60, 244);
                botCol = new Color(16, 56, 34, 250);
                borderCol = hovered ? new Color(158, 248, 186) : new Color(102, 204, 136);
                innerHi = new Color(188, 255, 210, 90);
                textCol = new Color(238, 255, 242);
            }
            else
            {
                topCol = hovered ? new Color(128, 96, 40, 248) : new Color(88, 66, 28, 244);
                botCol = new Color(42, 30, 14, 250);
                borderCol = hovered ? new Color(255, 224, 132) : new Color(204, 166, 86);
                innerHi = new Color(255, 234, 162, 90);
                textCol = hovered ? Color.White : new Color(255, 238, 182);
            }

            // Subtle drop shadow + beveled dark-gold body
            sb.Draw(pixel, new Rectangle(rect.X + 1, rect.Y + 2, rect.Width, rect.Height), Color.Black * (0.42f * alpha));
            UiDrawHelper.DrawVerticalGradient(sb, rect, topCol * alpha, botCol * alpha, 8);
            UiDrawHelper.DrawBorder(sb, rect, borderCol * alpha, hovered && !disabled ? 2 : 1);
            if (rect.Width > 4 && rect.Height > 4)
            {
                sb.Draw(pixel, new Rectangle(rect.X + 2, rect.Y + 1, rect.Width - 4, 1), innerHi * alpha);
            }

            OrnateDraw.TextCentered(sb, label, rect, fontSize, textCol, alpha, bold: !disabled);
        }

        private static Color? RarityColor(InventoryItem item) =>
            item.Details.IsExcellent ? new Color(110, 230, 110) :
            item.Details.IsAncient ? new Color(90, 190, 255) :
            item.Details.Level >= 7 ? OrnateStyle.Gold :
            null;

        private void DrawOrnateTooltip(SpriteBatch sb)
        {
            if (_hoveredItem == null)
                return;

            var lines = ItemUiHelper.BuildTooltipLines(_hoveredItem, new Core.Utilities.ItemTooltip.ItemTooltipType
            {
            } is var _ ? new Core.Utilities.ItemTooltip.ItemTooltipContext
            {
                Type = Core.Utilities.ItemTooltip.ItemTooltipType.NpcShop,
                NpcShopOpen = true,
            } : default);
            if (_selectedShopItem == _hoveredItem)
            {
                lines.Add((Localization.Loc.IsChinese ? "点下方「买1 / ×5 / ×10 / 买满」快捷购买" : "Use Quick-Buy buttons below", Theme.TextGold));
            }

            var itemRect = new Rectangle(
                DisplayRectangle.X + _gridRect.X + _hoveredItem.GridPosition.X * SHOP_SQUARE_WIDTH,
                DisplayRectangle.Y + _gridRect.Y + _hoveredItem.GridPosition.Y * SHOP_SQUARE_HEIGHT,
                _hoveredItem.Definition.Width * SHOP_SQUARE_WIDTH,
                _hoveredItem.Definition.Height * SHOP_SQUARE_HEIGHT);
            Color rarity = RarityColor(_hoveredItem) ?? OrnateStyle.TextLight;
            if (IsMobileTouch)
            {
                var anchorWindowRect = new Rectangle(DisplayRectangle.X, itemRect.Y, DisplayRectangle.Width, itemRect.Height);
                OrnateItemUi.Tooltip(sb, lines, rarity, anchorWindowRect, near: null);
            }
            else
            {
                OrnateItemUi.Tooltip(sb, lines, rarity, itemRect, MuGame.Instance.UiMouseState.Position);
            }
        }
    }
}
