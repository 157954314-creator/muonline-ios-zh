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
        private const int OrnateSidePad = 22;
        private const int OrnateMinCellSize = 36;
        private const int OrnateMaxCellSize = 52;

        private bool _ornateCompactVert;
        private Rectangle _ornateZenRect;

        private int OrnateMobilePageBarH => IsMobilePagedShop ? 36 : 0;
        private int OrnateGridTop => (_ornateCompactVert ? 54 : 58) + OrnateMobilePageBarH;
        private int OrnateAfterGridGap => _ornateCompactVert ? 6 : 8;
        private int OrnateButtonRow => _ornateCompactVert ? 34 : 36;
        private int OrnateQuickBuyRow => _ornateCompactVert ? 50 : 58;
        private int OrnateFooterHeight => _ornateCompactVert ? 28 : 30;
        private int OrnateBottomPad => _ornateCompactVert ? 14 : 16;

        private int GetOrnateChromeHeight(bool compactVert)
        {
            int gridTop = (compactVert ? 54 : 58) + OrnateMobilePageBarH;
            int afterGridGap = compactVert ? 6 : 8;
            int buttonRow = _isRepairShop ? (compactVert ? 34 : 36) : 0;
            int quickBuyRow = compactVert ? 50 : 58;
            int footerHeight = compactVert ? 28 : 30;
            int bottomPad = compactVert ? 14 : 16;
            return gridTop + afterGridGap + buttonRow + quickBuyRow + footerHeight + bottomPad;
        }

        private int GetOrnateWindowHeight()
            => GRID_HEIGHT + GetOrnateChromeHeight(_ornateCompactVert);

        private int ComputeOrnateSquareSize(out bool compactVert)
        {
            int virtualW = UiScaler.VirtualSize.X > 0 ? UiScaler.VirtualSize.X : Constants.BASE_UI_WIDTH;
            int virtualH = UiScaler.VirtualSize.Y > 0 ? UiScaler.VirtualSize.Y : Constants.BASE_UI_HEIGHT;

            compactVert = virtualH <= 760;
            int chromeHeight = GetOrnateChromeHeight(compactVert);

            // Standard 16:9 / 20:9 (~720 virtual height): maximize grid cells within viewport.
            // Taller 16:10 / 4:3 / foldable screens (>760): grow cells up to 52px while staying clear of top/bottom HUD.
            int usableHeight = compactVert
                ? virtualH - 8
                : Math.Max(712, virtualH - Math.Clamp((int)((virtualH - 720) * 0.42f) + 8, 8, 172));

            int maxByHeight = (usableHeight - chromeHeight) / VisibleShopRows;

            // Keep generous middle space between Shop (left) and Inventory (right, ~312px on desktop or ~420px on mobile).
            int rightPanelReserved = IsMobilePagedShop ? 420 : 312;
            int tooltipClearance = IsMobilePagedShop ? 280 : 360;
            int maxShopWidth = Math.Max(340, virtualW - rightPanelReserved - tooltipClearance - 28);
            int maxByWidth = (maxShopWidth - OrnateSidePad * 2) / SHOP_COLUMNS;

            return Math.Clamp(Math.Min(maxByHeight, maxByWidth), OrnateMinCellSize, OrnateMaxCellSize);
        }

        private void BuildOrnateLayout()
        {
            _shopSquareSize = ComputeOrnateSquareSize(out _ornateCompactVert);

            _headerRect = new Rectangle(0, 0, WINDOW_WIDTH, 52);
            _gridRect = new Rectangle(OrnateSidePad, OrnateGridTop, GRID_WIDTH, GRID_HEIGHT);
            _gridFrameRect = _gridRect;
            if (IsMobilePagedShop)
            {
                const int pageBtnW = 104;
                int pageY = _headerRect.Bottom + 4;
                int pageH = OrnateMobilePageBarH - 6;
                _mobilePrevPageRect = new Rectangle(OrnateSidePad, pageY, pageBtnW, pageH);
                _mobileNextPageRect = new Rectangle(WINDOW_WIDTH - OrnateSidePad - pageBtnW, pageY, pageBtnW, pageH);
            }
            else
            {
                _mobilePrevPageRect = Rectangle.Empty;
                _mobileNextPageRect = Rectangle.Empty;
            }
            _closeButtonRect = S6ClassicFrame.GetBuiltInCloseRect(new Rectangle(0, 0, WINDOW_WIDTH, WindowHeight));

            int y = _gridRect.Bottom + OrnateAfterGridGap;
            if (_isRepairShop)
            {
                int width = (GRID_WIDTH - 8) / 2;
                int btnH = _ornateCompactVert ? 30 : 32;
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

            BuildQuickBuyRects(14, y, WINDOW_WIDTH - 28, OrnateQuickBuyRow);
            y += OrnateQuickBuyRow;

            _footerRect = new Rectangle(OrnateSidePad, y, GRID_WIDTH, OrnateFooterHeight);
            _ornateZenRect = new Rectangle(OrnateSidePad, y + 1, GRID_WIDTH, _ornateCompactVert ? 24 : 26);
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
                Rectangle prevR = Translate(_mobilePrevPageRect);
                Rectangle nextR = Translate(_mobileNextPageRect);
                S6ClassicFrame.DrawThreeFramePillButton(
                    sb, prevR, "上一页", _mobilePrevPageHovered, false,
                    disabled: _mobilePage <= 0, fontSize: 12f, alpha: alpha, useSmall: true);
                S6ClassicFrame.DrawThreeFramePillButton(
                    sb, nextR, "下一页", _mobileNextPageHovered, false,
                    disabled: _mobilePage >= MobilePageCount - 1, fontSize: 12f, alpha: alpha, useSmall: true);
                Rectangle pageLabelRect = new(prevR.Right, prevR.Y, Math.Max(1, nextR.X - prevR.Right), prevR.Height);
                OrnateDraw.TextCentered(sb, $"第 {_mobilePage + 1} / {MobilePageCount} 页", pageLabelRect, 12f, new Color(255, 224, 140), alpha, bold: true);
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

            S6ClassicFrame.DrawMoneyBar(sb, Translate(_ornateZenRect), _characterState?.InventoryZen ?? 0, alpha);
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
