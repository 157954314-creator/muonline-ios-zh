using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Ornate;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Game.Common
{
    /// <summary>
    /// Shared loader and renderer for authentic MU Season 6 vertical panel assets
    /// (NewUICharacterInfoWindow / NewUIMyInventory / NewUIMuHelper, 190x429 native ratio).
    /// IMPORTANT: OZTReader pads every .OZT texture to the nearest power-of-two dimensions
    /// (transparent pixels on the right/bottom). Every draw MUST pass the exact logical
    /// source rectangle (nx x ny) so frames, boxes, slots, and buttons render 1:1 edge-to-edge.
    /// </summary>
    internal static class S6ClassicFrame
    {
        public const int PanelWidth = 304;
        public const int PanelHeight = 644;

        // Exact logical (non-POT-padded) pixel rects verified from Data/Interface/*.OZT headers:
        public static readonly Rectangle TopSrc = new(0, 0, 190, 64);
        public static readonly Rectangle SideSrc = new(0, 0, 21, 320);
        public static readonly Rectangle BottomSrc = new(0, 0, 190, 45);
        public static readonly Rectangle TableCornerSrc = new(0, 0, 14, 14);
        public static readonly Rectangle TableHorizSrc = new(0, 0, 1, 14);
        public static readonly Rectangle TableVertSrc = new(0, 0, 14, 1);
        public static readonly Rectangle StatHeaderSrc = new(0, 0, 170, 21);
        public static readonly Rectangle ItemBoxSrc = new(0, 0, 21, 21);
        public static readonly Rectangle MoneyBarSrc = new(0, 0, 170, 26);
        public static readonly Rectangle InputNumberSrc = new(0, 0, 28, 15);
        public static readonly Rectangle AccountTitleSrc = new(0, 0, 170, 28);
        public static readonly Rectangle TradeDividerSrc = new(0, 0, 188, 21);

        public const int SquareBtnW = 36;
        public const int SquareBtnH = 29;   // 36x58 (2 frames) inside 64x64 POT
        public const int SmallIconBtnW = 16;
        public const int SmallIconBtnH = 15; // 16x30 (2 frames) inside 16x32 POT
        public const int VerySmallPillW = 54;
        public const int VerySmallPillH = 23; // 54x69 (3 frames) inside 64x128 POT
        public const int SmallPillW = 64;
        public const int SmallPillH = 29;     // 64x87 (3 frames) inside 64x128 POT
        public const int MediumPillW = 108;
        public const int MediumPillH = 29;    // 108x87 (3 frames) inside 128x128 POT
        public const int BigPillW = 180;
        public const int BigPillH = 29;       // 180x87 (3 frames) inside 256x128 POT
        public const int TabW = 56;
        public const int TabH = 22;           // 56x44 (2 frames) inside 64x64 POT
        public const int CheckBoxW = 15;
        public const int CheckBoxH = 15;      // 15x30 (2 frames: 0=checked, 1=unchecked) inside 16x32 POT

        private static readonly string[] s_allPaths =
        {
            "Interface/newui_msgbox_back.jpg",
            "Interface/newui_item_back04.tga",
            "Interface/newui_item_back02-L.tga",
            "Interface/newui_item_back02-R.tga",
            "Interface/newui_item_back03.tga",
            "Interface/newui_item_table01(L).tga",
            "Interface/newui_item_table01(R).tga",
            "Interface/newui_item_table02(L).tga",
            "Interface/newui_item_table02(R).tga",
            "Interface/newui_item_table03(Up).tga",
            "Interface/newui_item_table03(Dw).tga",
            "Interface/newui_item_table03(L).tga",
            "Interface/newui_item_table03(R).tga",
            "Interface/newui_cha_textbox02.tga",
            "Interface/newui_chainfo_btn_level.tga",
            "Interface/newui_chainfo_btn_quest.tga",
            "Interface/newui_chainfo_btn_pet.tga",
            "Interface/newui_chainfo_btn_master.tga",
            "Interface/newui_exit_00.tga",
            "Interface/newui_repair_00.tga",
            "Interface/newui_Bt_openshop.tga",
            "Interface/newui_Bt_closeshop.tga",
            "Interface/newui_btn_empty_very_small.tga",
            "Interface/newui_btn_empty_small.tga",
            "Interface/newui_btn_empty.tga",
            "Interface/newui_btn_empty_big.tga",
            "Interface/newui_item_box.tga",
            "Interface/newui_item_money.tga",
            "Interface/newui_item_weapon(L).tga",
            "Interface/newui_item_weapon(R).tga",
            "Interface/newui_item_cap.tga",
            "Interface/newui_item_upper.tga",
            "Interface/newui_item_lower.tga",
            "Interface/newui_item_gloves.tga",
            "Interface/newui_item_boots.tga",
            "Interface/newui_item_wing.tga",
            "Interface/newui_item_fairy.tga",
            "Interface/newui_item_necklace.tga",
            "Interface/newui_item_ring.tga",
            "Interface/newui_guild_tab04.tga",
            "Interface/newui_option_check.tga",
            "Interface/MacroUI/MacroUI_RangeMinus.tga",
            "Interface/MacroUI/MacroUI_InputNumber.tga",
            "Interface/newui_Account_title.tga",
            "Interface/newui_myquest_Line.tga",
            "Interface/newui_Bt_accept.tga",
            "Interface/newui_Bt_money01.tga"
        };

        public static IReadOnlyList<string> PreloadPaths => s_allPaths;

        public static Texture2D Back { get; private set; }
        public static Texture2D Top { get; private set; }
        public static Texture2D Left { get; private set; }
        public static Texture2D Right { get; private set; }
        public static Texture2D Bottom { get; private set; }

        public static Texture2D TableTL { get; private set; }
        public static Texture2D TableTR { get; private set; }
        public static Texture2D TableBL { get; private set; }
        public static Texture2D TableBR { get; private set; }
        public static Texture2D TableTop { get; private set; }
        public static Texture2D TableBottom { get; private set; }
        public static Texture2D TableLeft { get; private set; }
        public static Texture2D TableRight { get; private set; }

        public static Texture2D StatHeaderBox { get; private set; }
        public static Texture2D BtnPlus { get; private set; }
        public static Texture2D BtnMinus { get; private set; }
        public static Texture2D BtnQuest { get; private set; }
        public static Texture2D BtnPet { get; private set; }
        public static Texture2D BtnMaster { get; private set; }
        public static Texture2D BtnExit { get; private set; }
        public static Texture2D BtnRepair { get; private set; }
        public static Texture2D BtnOpenShop { get; private set; }
        public static Texture2D BtnCloseShop { get; private set; }
        public static Texture2D BtnPill { get; private set; }
        public static Texture2D BtnSmallPill { get; private set; }
        public static Texture2D BtnMediumPill { get; private set; }
        public static Texture2D BtnBigPill { get; private set; }
        public static Texture2D TabBg { get; private set; }
        public static Texture2D CheckBox { get; private set; }
        public static Texture2D InputNumberBox { get; private set; }

        public static Texture2D ItemBox { get; private set; }
        public static Texture2D MoneyBar { get; private set; }
        public static Texture2D AccountTitleBar { get; private set; }
        public static Texture2D TradeDividerLine { get; private set; }
        public static Texture2D BtnTradeAccept { get; private set; }
        public static Texture2D BtnTradeMoney { get; private set; }

        private static readonly Texture2D[] s_equipSlotTextures = new Texture2D[12];
        private static Task s_loadTask;

        public static Texture2D GetEquipSlotTexture(byte slot)
            => slot < s_equipSlotTextures.Length ? s_equipSlotTextures[slot] : null;

        public static Rectangle GetEquipSlotSourceRect(byte slot) => slot switch
        {
            0 or 1 or 3 => new Rectangle(0, 0, 46, 66),
            7 => new Rectangle(0, 0, 61, 46),
            9 or 10 or 11 => new Rectangle(0, 0, 28, 28),
            _ => new Rectangle(0, 0, 46, 46)
        };

        private static bool IsUsable(Texture2D t) => t != null && !t.IsDisposed;

        private static Rectangle ClampSrc(Texture2D tex, Rectangle src)
        {
            int x = Math.Clamp(src.X, 0, Math.Max(0, tex.Width - 1));
            int y = Math.Clamp(src.Y, 0, Math.Max(0, tex.Height - 1));
            int w = Math.Clamp(src.Width, 1, Math.Max(1, tex.Width - x));
            int h = Math.Clamp(src.Height, 1, Math.Max(1, tex.Height - y));
            return new Rectangle(x, y, w, h);
        }

        public static Task EnsureLoadedAsync()
        {
            if (IsUsable(Top) && IsUsable(ItemBox) && IsUsable(StatHeaderBox) && IsUsable(BtnSmallPill) && IsUsable(BtnBigPill) && IsUsable(BtnTradeAccept))
                return Task.CompletedTask;

            if (s_loadTask != null && !s_loadTask.IsCompleted)
                return s_loadTask;

            return s_loadTask = LoadCoreAsync();
        }

        private static async Task LoadCoreAsync()
        {
            var tl = TextureLoader.Instance;
            if (tl == null)
                return;

            static async Task<Texture2D> SafeLoad(TextureLoader loader, string path)
            {
                try { return await loader.PrepareAndGetTexture(path); }
                catch { return null; }
            }

            Back = await SafeLoad(tl, "Interface/newui_msgbox_back.jpg");
            Top = await SafeLoad(tl, "Interface/newui_item_back04.tga");
            Left = await SafeLoad(tl, "Interface/newui_item_back02-L.tga");
            Right = await SafeLoad(tl, "Interface/newui_item_back02-R.tga");
            Bottom = await SafeLoad(tl, "Interface/newui_item_back03.tga");

            TableTL = await SafeLoad(tl, "Interface/newui_item_table01(L).tga");
            TableTR = await SafeLoad(tl, "Interface/newui_item_table01(R).tga");
            TableBL = await SafeLoad(tl, "Interface/newui_item_table02(L).tga");
            TableBR = await SafeLoad(tl, "Interface/newui_item_table02(R).tga");
            TableTop = await SafeLoad(tl, "Interface/newui_item_table03(Up).tga");
            TableBottom = await SafeLoad(tl, "Interface/newui_item_table03(Dw).tga");
            TableLeft = await SafeLoad(tl, "Interface/newui_item_table03(L).tga");
            TableRight = await SafeLoad(tl, "Interface/newui_item_table03(R).tga");

            StatHeaderBox = await SafeLoad(tl, "Interface/newui_cha_textbox02.tga");
            BtnPlus = await SafeLoad(tl, "Interface/newui_chainfo_btn_level.tga");
            BtnMinus = await SafeLoad(tl, "Interface/MacroUI/MacroUI_RangeMinus.tga");
            BtnQuest = await SafeLoad(tl, "Interface/newui_chainfo_btn_quest.tga");
            BtnPet = await SafeLoad(tl, "Interface/newui_chainfo_btn_pet.tga");
            BtnMaster = await SafeLoad(tl, "Interface/newui_chainfo_btn_master.tga");
            BtnExit = await SafeLoad(tl, "Interface/newui_exit_00.tga");
            BtnRepair = await SafeLoad(tl, "Interface/newui_repair_00.tga");
            BtnOpenShop = await SafeLoad(tl, "Interface/newui_Bt_openshop.tga");
            BtnCloseShop = await SafeLoad(tl, "Interface/newui_Bt_closeshop.tga");
            BtnPill = await SafeLoad(tl, "Interface/newui_btn_empty_very_small.tga");
            BtnSmallPill = await SafeLoad(tl, "Interface/newui_btn_empty_small.tga");
            BtnMediumPill = await SafeLoad(tl, "Interface/newui_btn_empty.tga");
            BtnBigPill = await SafeLoad(tl, "Interface/newui_btn_empty_big.tga");
            TabBg = await SafeLoad(tl, "Interface/newui_guild_tab04.tga");
            CheckBox = await SafeLoad(tl, "Interface/newui_option_check.tga");
            InputNumberBox = await SafeLoad(tl, "Interface/MacroUI/MacroUI_InputNumber.tga");

            ItemBox = await SafeLoad(tl, "Interface/newui_item_box.tga");
            MoneyBar = await SafeLoad(tl, "Interface/newui_item_money.tga");
            AccountTitleBar = await SafeLoad(tl, "Interface/newui_Account_title.tga");
            TradeDividerLine = await SafeLoad(tl, "Interface/newui_myquest_Line.tga");
            BtnTradeAccept = await SafeLoad(tl, "Interface/newui_Bt_accept.tga");
            BtnTradeMoney = await SafeLoad(tl, "Interface/newui_Bt_money01.tga");

            // Match NewUIMyInventory.cpp::LoadImages() exact mapping
            s_equipSlotTextures[0] = await SafeLoad(tl, "Interface/newui_item_weapon(L).tga");
            s_equipSlotTextures[1] = await SafeLoad(tl, "Interface/newui_item_weapon(R).tga");
            s_equipSlotTextures[2] = await SafeLoad(tl, "Interface/newui_item_cap.tga");
            s_equipSlotTextures[3] = await SafeLoad(tl, "Interface/newui_item_upper.tga");
            s_equipSlotTextures[4] = await SafeLoad(tl, "Interface/newui_item_lower.tga");
            s_equipSlotTextures[5] = await SafeLoad(tl, "Interface/newui_item_gloves.tga");
            s_equipSlotTextures[6] = await SafeLoad(tl, "Interface/newui_item_boots.tga");
            s_equipSlotTextures[7] = await SafeLoad(tl, "Interface/newui_item_wing.tga");
            s_equipSlotTextures[8] = await SafeLoad(tl, "Interface/newui_item_fairy.tga");
            s_equipSlotTextures[9] = await SafeLoad(tl, "Interface/newui_item_necklace.tga");
            var ring = await SafeLoad(tl, "Interface/newui_item_ring.tga");
            s_equipSlotTextures[10] = ring;
            s_equipSlotTextures[11] = ring;

            await OrnateAssets.PreloadAsync(new[] { "Glyphs/zen" });
        }

        /// <summary>
        /// Hit rectangle for the built-in golden ornate (X) close icon in the top-right corner of newui_item_back04.tga.
        /// Native coordinates in 190x64 are roughly (168, 4, 18, 18); scaled cleanly to any panel width.
        /// </summary>
        public static Rectangle GetBuiltInCloseRect(Rectangle frame)
        {
            float sx = frame.Width / 190f;
            float capScale = MathF.Min(sx, 1.55f);
            int topH = Math.Min(frame.Height / 3, (int)MathF.Round(64f * capScale));
            float sy = topH / 64f;
            int w = Math.Max(26, (int)MathF.Round(21f * capScale));
            int h = Math.Max(26, (int)MathF.Round(21f * sy));
            int x = frame.Right - (int)MathF.Round(24f * capScale);
            int y = frame.Y + (int)MathF.Round(4f * sy);
            return new Rectangle(x, y, w, h);
        }

        /// <summary>
        /// Draws a subtle warm highlight ring over the built-in golden (X) icon when hovered (no extra boxy X!).
        /// </summary>
        public static void DrawBuiltInCloseHover(SpriteBatch sb, Rectangle frame, bool hovered, float alpha)
        {
            if (!hovered)
                return;

            var pixel = GraphicsManager.Instance?.Pixel;
            if (pixel == null)
                return;

            Rectangle r = GetBuiltInCloseRect(frame);
            sb.Draw(pixel, r, new Color(255, 220, 120) * (0.24f * alpha));
            UiDrawHelper.DrawBorder(sb, r, new Color(255, 224, 130) * (0.78f * alpha), 1);
        }

        /// <summary>
        /// Draws the authentic S6 5-piece window frame (newui_msgbox_back + item_back04/02-L/02-R/03)
        /// with exact POT-cropped source rectangles, subtle outer shadow, and S6-positioned title text.
        /// </summary>
        public static void DrawWindowFrame(
            SpriteBatch sb,
            Rectangle rect,
            string title,
            float alpha,
            string subtitle = null,
            Color? titleColor = null,
            float titleFontSize = 14.5f)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            Color tint = Color.White * alpha;

            if (pixel != null)
            {
                sb.Draw(pixel, new Rectangle(rect.X + 4, rect.Y + 5, rect.Width, rect.Height), Color.Black * (0.48f * alpha));
            }

            // Native S6 proportions (190x429 -> top=64, bottom=45, side=21), clamped cleanly for wider panels
            float scaleX = rect.Width / 190f;
            float capScale = MathF.Min(scaleX, 1.55f);
            int topH = Math.Min(rect.Height / 3, (int)MathF.Round(64f * capScale));
            int botH = Math.Min(rect.Height / 4, (int)MathF.Round(45f * capScale));
            int sideW = Math.Max(20, (int)MathF.Round(21f * MathF.Min(scaleX, 1.50f)));
            int midH = Math.Max(0, rect.Height - topH - botH);

            // Stone background inset strictly inside the scrollwork frame
            if (IsUsable(Back))
            {
                sb.Draw(Back, new Rectangle(rect.X + 4, rect.Y + 4, Math.Max(1, rect.Width - 8), Math.Max(1, rect.Height - 8)), tint);
            }
            else if (pixel != null)
            {
                sb.Draw(pixel, rect, new Color(18, 20, 26) * (0.95f * alpha));
            }

            if (IsUsable(Top))
            {
                if (scaleX > 1.55f)
                {
                    // 3-slice top scrollwork so left/right corners and the close (X) icon never stretch horizontally.
                    const int srcCap = 44;
                    int dstCap = Math.Min(rect.Width / 3, (int)MathF.Round(srcCap * capScale));
                    int midDstW = Math.Max(0, rect.Width - dstCap * 2);
                    Rectangle fullTop = ClampSrc(Top, TopSrc);
                    sb.Draw(Top, new Rectangle(rect.X, rect.Y, dstCap, topH),
                        new Rectangle(fullTop.X, fullTop.Y, srcCap, fullTop.Height), tint);
                    if (midDstW > 0)
                    {
                        sb.Draw(Top, new Rectangle(rect.X + dstCap, rect.Y, midDstW, topH),
                            new Rectangle(fullTop.X + srcCap, fullTop.Y, fullTop.Width - srcCap * 2, fullTop.Height), tint);
                    }
                    sb.Draw(Top, new Rectangle(rect.Right - dstCap, rect.Y, dstCap, topH),
                        new Rectangle(fullTop.Right - srcCap, fullTop.Y, srcCap, fullTop.Height), tint);
                }
                else
                {
                    sb.Draw(Top, new Rectangle(rect.X, rect.Y, rect.Width, topH), ClampSrc(Top, TopSrc), tint);
                }
            }
            if (IsUsable(Left) && midH > 0)
                sb.Draw(Left, new Rectangle(rect.X, rect.Y + topH, sideW, midH), ClampSrc(Left, SideSrc), tint);
            if (IsUsable(Right) && midH > 0)
                sb.Draw(Right, new Rectangle(rect.Right - sideW, rect.Y + topH, sideW, midH), ClampSrc(Right, SideSrc), tint);
            if (IsUsable(Bottom))
            {
                if (scaleX > 1.55f)
                {
                    const int srcCap = 44;
                    int dstCap = Math.Min(rect.Width / 3, (int)MathF.Round(srcCap * capScale));
                    int midDstW = Math.Max(0, rect.Width - dstCap * 2);
                    Rectangle fullBot = ClampSrc(Bottom, BottomSrc);
                    sb.Draw(Bottom, new Rectangle(rect.X, rect.Bottom - botH, dstCap, botH),
                        new Rectangle(fullBot.X, fullBot.Y, srcCap, fullBot.Height), tint);
                    if (midDstW > 0)
                    {
                        sb.Draw(Bottom, new Rectangle(rect.X + dstCap, rect.Bottom - botH, midDstW, botH),
                            new Rectangle(fullBot.X + srcCap, fullBot.Y, fullBot.Width - srcCap * 2, fullBot.Height), tint);
                    }
                    sb.Draw(Bottom, new Rectangle(rect.Right - dstCap, rect.Bottom - botH, dstCap, botH),
                        new Rectangle(fullBot.Right - srcCap, fullBot.Y, srcCap, fullBot.Height), tint);
                }
                else
                {
                    sb.Draw(Bottom, new Rectangle(rect.X, rect.Bottom - botH, rect.Width, botH), ClampSrc(Bottom, BottomSrc), tint);
                }
            }

            if (!string.IsNullOrEmpty(title))
            {
                // The dark title cutout in newui_item_back04 sits near the top center between the scrolls.
                int headerInset = Math.Max(44, (int)MathF.Round(30f * scaleX));
                Color mainTitleCol = titleColor ?? new Color(246, 246, 248);
                if (string.IsNullOrEmpty(subtitle))
                {
                    var titleRect = new Rectangle(rect.X + headerInset, rect.Y + 12, Math.Max(10, rect.Width - headerInset * 2), 26);
                    OrnateDraw.TextCentered(sb, title, titleRect, titleFontSize, mainTitleCol, alpha, bold: true);
                }
                else
                {
                    var titleRect = new Rectangle(rect.X + headerInset, rect.Y + 10, Math.Max(10, rect.Width - headerInset * 2), 24);
                    var subRect = new Rectangle(rect.X + 24, rect.Y + 38, Math.Max(10, rect.Width - 48), 20);
                    OrnateDraw.TextCentered(sb, title, titleRect, titleFontSize, mainTitleCol, alpha, bold: true);
                    OrnateDraw.TextCentered(sb, subtitle, subRect, Math.Max(12f, titleFontSize - 2.5f), new Color(230, 234, 240), alpha);
                }
            }
        }

        /// <summary>
        /// Draws the authentic S6 recessed metallic info table (newui_item_table01~03) with exact 14x14 / 1x14 / 14x1 cropping.
        /// </summary>
        public static void DrawTableBox(SpriteBatch sb, Rectangle rect, float alpha, float fillDarkness = 0.62f)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            if (pixel != null && fillDarkness > 0f)
            {
                sb.Draw(pixel, new Rectangle(rect.X + 4, rect.Y + 4, Math.Max(0, rect.Width - 8), Math.Max(0, rect.Height - 8)),
                    new Color(4, 5, 8) * (fillDarkness * alpha));
            }

            Color tint = Color.White * alpha;
            const int c = 14;
            if (IsUsable(TableTL) && IsUsable(TableTR) && IsUsable(TableBL) && IsUsable(TableBR) &&
                rect.Width >= c * 2 && rect.Height >= c * 2)
            {
                int innerW = rect.Width - c * 2;
                int innerH = rect.Height - c * 2;
                sb.Draw(TableTL, new Rectangle(rect.X, rect.Y, c, c), ClampSrc(TableTL, TableCornerSrc), tint);
                sb.Draw(TableTR, new Rectangle(rect.Right - c, rect.Y, c, c), ClampSrc(TableTR, TableCornerSrc), tint);
                sb.Draw(TableBL, new Rectangle(rect.X, rect.Bottom - c, c, c), ClampSrc(TableBL, TableCornerSrc), tint);
                sb.Draw(TableBR, new Rectangle(rect.Right - c, rect.Bottom - c, c, c), ClampSrc(TableBR, TableCornerSrc), tint);
                if (innerW > 0)
                {
                    if (IsUsable(TableTop))
                        sb.Draw(TableTop, new Rectangle(rect.X + c, rect.Y, innerW, c), ClampSrc(TableTop, TableHorizSrc), tint);
                    if (IsUsable(TableBottom))
                        sb.Draw(TableBottom, new Rectangle(rect.X + c, rect.Bottom - c, innerW, c), ClampSrc(TableBottom, TableHorizSrc), tint);
                }
                if (innerH > 0)
                {
                    if (IsUsable(TableLeft))
                        sb.Draw(TableLeft, new Rectangle(rect.X, rect.Y + c, c, innerH), ClampSrc(TableLeft, TableVertSrc), tint);
                    if (IsUsable(TableRight))
                        sb.Draw(TableRight, new Rectangle(rect.Right - c, rect.Y + c, c, innerH), ClampSrc(TableRight, TableVertSrc), tint);
                }
            }
            else if (pixel != null)
            {
                UiDrawHelper.DrawBorder(sb, rect, new Color(128, 108, 68) * (0.85f * alpha));
            }
        }

        /// <summary>
        /// Draws the S6 stat header bar (newui_cha_textbox02.tga cropped cleanly to 170x21).
        /// </summary>
        public static void DrawStatHeaderBox(SpriteBatch sb, Rectangle dest, float alpha)
        {
            if (IsUsable(StatHeaderBox))
            {
                sb.Draw(StatHeaderBox, dest, ClampSrc(StatHeaderBox, StatHeaderSrc), Color.White * alpha);
            }
            else if (GraphicsManager.Instance?.Pixel is { } pixel)
            {
                sb.Draw(pixel, dest, new Color(24, 20, 16) * (0.9f * alpha));
                UiDrawHelper.DrawBorder(sb, dest, new Color(156, 126, 68) * alpha);
            }
        }

        /// <summary>
        /// Draws an S6 equipment slot icon texture cropped to its exact non-POT logical size.
        /// </summary>
        public static void DrawEquipSlotBackground(SpriteBatch sb, byte slot, Rectangle dest, bool occupied, bool hovered, float alpha)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            Texture2D slotTex = GetEquipSlotTexture(slot);
            if (IsUsable(slotTex))
            {
                // Slightly dim the background silhouette when an item is equipped so the 3D item pops boldly (like original S6).
                Color tint = occupied ? new Color(150, 150, 158) * alpha : Color.White * alpha;
                sb.Draw(slotTex, dest, ClampSrc(slotTex, GetEquipSlotSourceRect(slot)), tint);
            }
            else if (pixel != null)
            {
                sb.Draw(pixel, dest, new Color(18, 20, 26) * (0.9f * alpha));
                UiDrawHelper.DrawBorder(sb, dest, new Color(128, 108, 68) * alpha);
            }

            if (hovered && pixel != null)
            {
                UiDrawHelper.DrawBorder(sb, dest, new Color(255, 224, 130) * (0.82f * alpha), 1);
            }
        }

        /// <summary>
        /// Draws an authentic S6 inventory grid cell (newui_item_box.tga cropped cleanly to 21x21).
        /// </summary>
        public static void DrawItemBoxCell(SpriteBatch sb, Rectangle dest, float alpha)
        {
            if (IsUsable(ItemBox))
            {
                sb.Draw(ItemBox, dest, ClampSrc(ItemBox, ItemBoxSrc), Color.White * alpha);
            }
            else if (GraphicsManager.Instance?.Pixel is { } pixel)
            {
                sb.Draw(pixel, dest, new Color(16, 18, 24) * (0.9f * alpha));
                UiDrawHelper.DrawBorder(sb, dest, new Color(62, 58, 52) * alpha);
            }
        }

        /// <summary>
        /// Draws the authentic S6 Zen bar (newui_item_money.tga cropped cleanly to 170x26).
        /// </summary>
        public static void DrawMoneyBar(SpriteBatch sb, Rectangle dest, long zenAmount, float alpha)
        {
            DrawMoneyBarText(sb, dest, zenAmount.ToString("N0"), GetS6GoldColor(zenAmount), alpha);
        }

        /// <summary>
        /// Draws a refined compact dark-obsidian &amp; antique-gold Zen bar with crisp HD embossed gold coin
        /// and right-aligned tabular amount, replacing the stretched low-res S6 money bar bitmap.
        /// </summary>
        public static void DrawMoneyBarText(
            SpriteBatch sb,
            Rectangle dest,
            string text,
            Color textColor,
            float alpha,
            bool active = false,
            bool hovered = false)
        {
            var pixel = GraphicsManager.Instance?.Pixel;

            // Keep a refined, slim bar height (<=26px) vertically centered inside dest so the bar
            // feels crisp and proportional without changing parent window heights or alignments.
            int barH = Math.Min(dest.Height, 26);
            int insetX = dest.Width > 200 ? 6 : 0;
            var bar = new Rectangle(
                dest.X + insetX,
                dest.Y + (dest.Height - barH) / 2,
                Math.Max(40, dest.Width - insetX * 2),
                barH);

            if (pixel != null)
            {
                // Subtle outer drop shadow
                sb.Draw(pixel, new Rectangle(bar.X + 1, bar.Y + 1, bar.Width, bar.Height), Color.Black * (0.45f * alpha));

                // Deep obsidian recessed well
                Color fillCol = active
                    ? new Color(22, 18, 12, 240)
                    : hovered
                        ? new Color(18, 17, 18, 236)
                        : new Color(11, 12, 16, 232);
                sb.Draw(pixel, bar, fillCol * alpha);

                // Top inner recess shadow + delicate warm bottom lip sheen
                sb.Draw(pixel, new Rectangle(bar.X + 1, bar.Y + 1, Math.Max(0, bar.Width - 2), 2), Color.Black * (0.38f * alpha));
                sb.Draw(pixel, new Rectangle(bar.X + 2, bar.Bottom - 2, Math.Max(0, bar.Width - 4), 1), new Color(196, 162, 92) * (0.14f * alpha));

                // Fine antique-bronze/gold hairline border
                Color borderCol = active
                    ? new Color(242, 202, 102) * (0.95f * alpha)
                    : hovered
                        ? new Color(196, 162, 96) * (0.85f * alpha)
                        : new Color(132, 106, 62) * (0.82f * alpha);
                UiDrawHelper.DrawBorder(sb, bar, borderCol, 1);

                // Micro corner gold rivets (2x2) for handcrafted refinement
                Color rivet = active
                    ? new Color(255, 224, 138) * (0.95f * alpha)
                    : new Color(186, 152, 88) * (0.72f * alpha);
                sb.Draw(pixel, new Rectangle(bar.X, bar.Y, 2, 2), rivet);
                sb.Draw(pixel, new Rectangle(bar.Right - 2, bar.Y, 2, 2), rivet);
                sb.Draw(pixel, new Rectangle(bar.X, bar.Bottom - 2, 2, 2), rivet);
                sb.Draw(pixel, new Rectangle(bar.Right - 2, bar.Bottom - 2, 2, 2), rivet);
            }

            // Compact HD embossed MU gold coin on the left + hairline separator
            int coinSize = Math.Clamp(bar.Height - 8, 14, 18);
            int coinX = bar.X + 7;
            int coinY = bar.Y + (bar.Height - coinSize) / 2;
            var coinRect = new Rectangle(coinX, coinY, coinSize, coinSize);
            Texture2D coinTex = OrnateAssets.Get("Glyphs/zen");
            if (IsUsable(coinTex))
            {
                sb.Draw(coinTex, coinRect, Color.White * alpha);
            }
            else if (pixel != null)
            {
                sb.Draw(pixel, new Rectangle(coinX + 2, coinY + 2, coinSize - 4, coinSize - 4), new Color(230, 186, 74) * alpha);
            }

            int divX = coinRect.Right + 6;
            if (pixel != null && divX < bar.Right - 20)
            {
                int divH = Math.Max(6, bar.Height - 10);
                sb.Draw(pixel, new Rectangle(divX, bar.Y + (bar.Height - divH) / 2, 1, divH), new Color(138, 112, 66) * (0.45f * alpha));
            }

            int textLeft = divX + 7;
            var zenArea = new Rectangle(textLeft, bar.Y, Math.Max(10, bar.Right - textLeft - 9), bar.Height);
            OrnateDraw.TextLeft(sb, text, zenArea, 12.5f, textColor, alpha, bold: true);
        }

        /// <summary>
        /// Draws the authentic S6 trade/account name plaque (newui_Account_title.tga cropped cleanly to 170x28).
        /// </summary>
        public static void DrawAccountTitleBar(SpriteBatch sb, Rectangle dest, float alpha)
        {
            if (IsUsable(AccountTitleBar))
            {
                sb.Draw(AccountTitleBar, dest, ClampSrc(AccountTitleBar, AccountTitleSrc), Color.White * alpha);
            }
            else if (GraphicsManager.Instance?.Pixel is { } pixel)
            {
                sb.Draw(pixel, dest, new Color(22, 19, 16) * (0.92f * alpha));
                UiDrawHelper.DrawBorder(sb, dest, new Color(148, 118, 66) * alpha);
            }
        }

        /// <summary>
        /// Draws the authentic S6 ornate horizontal divider (newui_myquest_Line.tga cropped cleanly to 188x21).
        /// </summary>
        public static void DrawTradeDividerLine(SpriteBatch sb, Rectangle dest, float alpha)
        {
            if (IsUsable(TradeDividerLine))
            {
                sb.Draw(TradeDividerLine, dest, ClampSrc(TradeDividerLine, TradeDividerSrc), Color.White * alpha);
            }
            else if (GraphicsManager.Instance?.Pixel is { } pixel)
            {
                int midY = dest.Y + dest.Height / 2;
                sb.Draw(pixel, new Rectangle(dest.X + 8, midY, Math.Max(0, dest.Width - 16), 2), new Color(168, 134, 72) * (0.85f * alpha));
            }
        }

        /// <summary>
        /// Draws the S6 Trade Accept / Confirm 2-frame indicator or button (newui_Bt_accept.tga, 36x29 x 2 frames)
        /// with optional crimson tint during the 3-second trade change warning cooldown.
        /// </summary>
        public static void DrawTradeAcceptButton(
            SpriteBatch sb,
            Rectangle dest,
            bool isChecked,
            bool isRedCooldown,
            bool hovered,
            float alpha = 1f)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            if (IsUsable(BtnTradeAccept))
            {
                int frameIndex = isChecked ? 1 : 0;
                var src = ClampSrc(BtnTradeAccept, new Rectangle(0, frameIndex * SquareBtnH, SquareBtnW, SquareBtnH));
                Color tint = isRedCooldown
                    ? new Color(255, 72, 72) * alpha
                    : hovered
                        ? new Color(255, 248, 224) * alpha
                        : Color.White * alpha;
                sb.Draw(BtnTradeAccept, dest, src, tint);

                if (pixel != null)
                {
                    if (isRedCooldown)
                        UiDrawHelper.DrawBorder(sb, dest, new Color(255, 92, 92) * (0.9f * alpha), 1);
                    else if (isChecked)
                        UiDrawHelper.DrawBorder(sb, dest, new Color(120, 235, 145) * (0.88f * alpha), 1);
                    else if (hovered)
                        UiDrawHelper.DrawBorder(sb, dest, new Color(235, 200, 120) * (0.65f * alpha), 1);
                }
            }
            else if (pixel != null)
            {
                Color bg = isRedCooldown ? new Color(168, 42, 42) : isChecked ? new Color(36, 128, 72) : new Color(46, 40, 32);
                sb.Draw(pixel, dest, bg * alpha);
                UiDrawHelper.DrawBorder(sb, dest, new Color(180, 144, 76) * alpha);
            }
        }

        /// <summary>
        /// Draws an authentic S6 2-frame square action button (36x29 per frame inside 64x64 POT:
        /// newui_exit_00, newui_repair_00, newui_Bt_openshop/closeshop, newui_chainfo_btn_quest/pet/master).
        /// </summary>
        public static void DrawSquareActionButton(
            SpriteBatch sb,
            Texture2D tex,
            Rectangle dest,
            bool hovered,
            bool pressed,
            bool disabled = false,
            bool selected = false,
            float alpha = 1f)
        {
            DrawTwoFrameCroppedButton(sb, tex, SquareBtnW, SquareBtnH, dest, hovered, pressed, disabled, selected, alpha);
        }

        /// <summary>
        /// Draws an authentic S6 2-frame compact 16x15 icon button (newui_chainfo_btn_level [+] / MacroUI_RangeMinus [-]).
        /// </summary>
        public static void DrawSmallIconButton(
            SpriteBatch sb,
            Texture2D tex,
            Rectangle dest,
            bool hovered,
            bool pressed,
            bool disabled = false,
            float alpha = 1f)
        {
            DrawTwoFrameCroppedButton(sb, tex, SmallIconBtnW, SmallIconBtnH, dest, hovered, pressed, disabled, false, alpha);
        }

        private static void DrawTwoFrameCroppedButton(
            SpriteBatch sb,
            Texture2D tex,
            int frameW,
            int frameH,
            Rectangle dest,
            bool hovered,
            bool pressed,
            bool disabled,
            bool selected,
            float alpha)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            if (IsUsable(tex))
            {
                int frameIndex = (pressed || selected) && !disabled ? 1 : 0;
                var src = ClampSrc(tex, new Rectangle(0, frameIndex * frameH, frameW, frameH));
                Color tint = disabled
                    ? new Color(110, 110, 118) * (0.72f * alpha)
                    : hovered
                        ? new Color(255, 248, 224) * alpha
                        : Color.White * alpha;
                sb.Draw(tex, dest, src, tint);
                if (selected && pixel != null)
                    UiDrawHelper.DrawBorder(sb, dest, new Color(248, 198, 76) * (0.9f * alpha), 1);
                else if (hovered && !disabled && pixel != null)
                    UiDrawHelper.DrawBorder(sb, dest, new Color(235, 200, 120) * (0.58f * alpha), 1);
            }
            else if (pixel != null)
            {
                Color bg = disabled ? new Color(36, 36, 40) : pressed ? new Color(120, 86, 32) : hovered ? new Color(82, 62, 30) : new Color(42, 34, 24);
                sb.Draw(pixel, dest, bg * alpha);
                UiDrawHelper.DrawBorder(sb, dest, new Color(172, 138, 72) * alpha);
            }
        }

        /// <summary>
        /// Draws an authentic S6 3-frame stone/bronze pill button
        /// (useSmall = false -> newui_btn_empty_very_small 54x23; useSmall = true -> newui_btn_empty_small 64x29).
        /// </summary>
        public static void DrawThreeFramePillButton(
            SpriteBatch sb,
            Rectangle dest,
            string text,
            bool hovered,
            bool pressed,
            bool selected = false,
            bool disabled = false,
            float fontSize = 13f,
            float alpha = 1f,
            bool useSmall = false)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            Texture2D tex = useSmall && IsUsable(BtnSmallPill) ? BtnSmallPill : BtnPill;
            int fw = ReferenceEquals(tex, BtnSmallPill) ? SmallPillW : VerySmallPillW;
            int fh = ReferenceEquals(tex, BtnSmallPill) ? SmallPillH : VerySmallPillH;

            if (IsUsable(tex))
            {
                int frame = disabled ? 0 : (pressed || selected) ? 2 : hovered ? 1 : 0;
                var src = ClampSrc(tex, new Rectangle(0, frame * fh, fw, fh));
                Color tint = disabled
                    ? new Color(130, 130, 136) * (0.75f * alpha)
                    : selected
                        ? new Color(255, 236, 175) * alpha
                        : Color.White * alpha;
                sb.Draw(tex, dest, src, tint);
            }
            else if (pixel != null)
            {
                Color bg = selected ? new Color(132, 92, 28) : hovered ? new Color(76, 56, 26) : new Color(38, 30, 20);
                sb.Draw(pixel, dest, bg * alpha);
                UiDrawHelper.DrawBorder(sb, dest, (selected ? new Color(255, 212, 96) : new Color(165, 130, 68)) * alpha);
            }

            if (!string.IsNullOrEmpty(text))
            {
                Color textCol = disabled
                    ? new Color(145, 145, 155)
                    : (selected || hovered)
                        ? new Color(255, 246, 204)
                        : new Color(238, 232, 216);
                Rectangle textRect = pressed ? new Rectangle(dest.X, dest.Y + 1, dest.Width, dest.Height) : dest;
                OrnateDraw.TextCentered(sb, text, textRect, fontSize, textCol, alpha, bold: selected || hovered);
            }
        }

        /// <summary>
        /// Draws an authentic S6 wide 3-frame beveled stone button (newui_btn_empty_big.tga 180x29,
        /// or newui_btn_empty.tga 108x29 when <paramref name="useMedium"/> is true), matching the
        /// Chaos Goblin mix selection and primary action buttons in Season 6.
        /// </summary>
        public static void DrawBigPillButton(
            SpriteBatch sb,
            Rectangle dest,
            string text,
            bool hovered,
            bool pressed,
            bool disabled = false,
            float fontSize = 16.5f,
            float alpha = 1f,
            bool useMedium = false)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            Texture2D tex = useMedium
                ? (IsUsable(BtnMediumPill) ? BtnMediumPill : BtnBigPill)
                : (IsUsable(BtnBigPill) ? BtnBigPill : BtnMediumPill);
            int fw = ReferenceEquals(tex, BtnMediumPill) ? MediumPillW : BigPillW;
            int fh = ReferenceEquals(tex, BtnMediumPill) ? MediumPillH : BigPillH;

            if (IsUsable(tex))
            {
                int frame = disabled ? 0 : pressed ? 2 : hovered ? 1 : 0;
                var src = ClampSrc(tex, new Rectangle(0, frame * fh, fw, fh));
                Color tint = disabled
                    ? new Color(130, 130, 136) * (0.75f * alpha)
                    : Color.White * alpha;
                sb.Draw(tex, dest, src, tint);
            }
            else if (pixel != null)
            {
                Color bg = hovered ? new Color(64, 64, 68) : new Color(36, 36, 40);
                sb.Draw(pixel, dest, bg * alpha);
                UiDrawHelper.DrawBorder(sb, dest, new Color(160, 154, 142) * alpha, 2);
            }

            if (!string.IsNullOrEmpty(text))
            {
                Color textCol = disabled
                    ? new Color(145, 145, 155)
                    : hovered
                        ? new Color(255, 246, 206)
                        : new Color(242, 238, 228);
                Rectangle textRect = pressed ? new Rectangle(dest.X, dest.Y + 1, dest.Width, dest.Height) : dest;
                OrnateDraw.TextCentered(sb, text, textRect, fontSize, textCol, alpha, bold: hovered);
            }
        }

        /// <summary>
        /// Draws an authentic S6 tab header (newui_guild_tab04.tga, 56x22 per frame: 0=inactive, 1=active).
        /// </summary>
        public static void DrawTabButton(SpriteBatch sb, Rectangle dest, string text, bool active, bool hovered, float alpha)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            if (IsUsable(TabBg))
            {
                int frame = active ? 1 : 0;
                var src = ClampSrc(TabBg, new Rectangle(0, frame * TabH, TabW, TabH));
                Color tint = active ? Color.White * alpha : hovered ? new Color(235, 235, 240) * alpha : new Color(185, 185, 192) * alpha;
                sb.Draw(TabBg, dest, src, tint);
            }
            else if (pixel != null)
            {
                sb.Draw(pixel, dest, (active ? new Color(62, 58, 52) : new Color(32, 30, 28)) * alpha);
                UiDrawHelper.DrawBorder(sb, dest, (active ? new Color(185, 165, 120) : new Color(90, 84, 76)) * alpha);
            }

            if (!string.IsNullOrEmpty(text))
            {
                Color col = active ? Color.White : hovered ? new Color(224, 224, 228) : new Color(165, 165, 172);
                OrnateDraw.TextCentered(sb, text, dest, 12.5f, col, alpha, bold: active);
            }
        }

        /// <summary>
        /// Draws an authentic S6 checkbox (newui_option_check.tga, 15x15 per frame: 0=checked, 1=unchecked).
        /// </summary>
        public static void DrawCheckBoxIcon(SpriteBatch sb, Rectangle dest, bool isChecked, bool hovered, float alpha)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            if (IsUsable(CheckBox))
            {
                int frame = isChecked ? 0 : 1;
                var src = ClampSrc(CheckBox, new Rectangle(0, frame * CheckBoxH, CheckBoxW, CheckBoxH));
                sb.Draw(CheckBox, dest, src, (hovered ? new Color(255, 248, 220) : Color.White) * alpha);
            }
            else if (pixel != null)
            {
                sb.Draw(pixel, dest, (isChecked ? new Color(232, 232, 236) : new Color(220, 220, 224)) * alpha);
                UiDrawHelper.DrawBorder(sb, dest, new Color(40, 40, 44) * alpha);
                if (isChecked)
                    OrnateDraw.TextCentered(sb, "✓", dest, 13f, Color.Black, alpha, bold: true);
            }
        }

        /// <summary>
        /// Draws an S6 recessed dark numeric input box (MacroUI_InputNumber.tga 28x15).
        /// </summary>
        public static void DrawInputBox(SpriteBatch sb, Rectangle dest, string text, float alpha, Color? textColor = null)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            if (IsUsable(InputNumberBox))
            {
                sb.Draw(InputNumberBox, dest, ClampSrc(InputNumberBox, InputNumberSrc), Color.White * alpha);
            }
            else if (pixel != null)
            {
                sb.Draw(pixel, dest, new Color(10, 10, 12) * (0.92f * alpha));
                UiDrawHelper.DrawBorder(sb, dest, new Color(120, 106, 82) * alpha);
            }

            if (!string.IsNullOrEmpty(text))
                OrnateDraw.TextCentered(sb, text, dest, 12f, textColor ?? new Color(242, 240, 232), alpha);
        }

        /// <summary>
        /// Adaptive authentic S6 stone button that automatically picks the best native S6 texture
        /// (very_small / small / medium / big) for the given destination width, preserving crisp bevel edges.
        /// </summary>
        public static void DrawClassicButton(
            SpriteBatch sb,
            Rectangle dest,
            string text,
            bool hovered,
            bool pressed,
            bool selected = false,
            bool disabled = false,
            bool primary = false,
            float alpha = 1f,
            float maxFontSize = 14.5f)
        {
            if (Top == null)
                _ = EnsureLoadedAsync();

            var pixel = GraphicsManager.Instance?.Pixel;
            Texture2D tex;
            int fw, fh;
            if (dest.Width >= 150 && IsUsable(BtnBigPill))
            {
                tex = BtnBigPill; fw = BigPillW; fh = BigPillH;
            }
            else if (dest.Width >= 96 && IsUsable(BtnMediumPill))
            {
                tex = BtnMediumPill; fw = MediumPillW; fh = MediumPillH;
            }
            else if (dest.Width >= 60 && IsUsable(BtnSmallPill))
            {
                tex = BtnSmallPill; fw = SmallPillW; fh = SmallPillH;
            }
            else
            {
                tex = BtnPill; fw = VerySmallPillW; fh = VerySmallPillH;
            }

            if (IsUsable(tex))
            {
                int frame = disabled ? 0 : (pressed || selected) ? 2 : hovered ? 1 : 0;
                var src = ClampSrc(tex, new Rectangle(0, frame * fh, fw, fh));
                Color tint = disabled
                    ? new Color(128, 128, 134) * (0.72f * alpha)
                    : (selected || primary)
                        ? new Color(255, 232, 166) * alpha
                        : hovered
                            ? new Color(255, 248, 228) * alpha
                            : Color.White * alpha;
                sb.Draw(tex, dest, src, tint);
                if (selected && pixel != null)
                    UiDrawHelper.DrawBorder(sb, dest, new Color(238, 196, 98) * (0.85f * alpha), 1);
            }
            else if (pixel != null)
            {
                Color bg = disabled ? new Color(32, 32, 36)
                    : (selected || primary) ? new Color(84, 62, 26)
                    : hovered ? new Color(64, 64, 68)
                    : new Color(40, 40, 44);
                sb.Draw(pixel, dest, bg * alpha);
                UiDrawHelper.DrawBorder(sb, dest, (selected || primary ? new Color(224, 186, 98) : new Color(156, 152, 146)) * alpha, 1);
            }

            if (!string.IsNullOrEmpty(text))
            {
                float fit = OrnateDraw.FitSize(text, maxFontSize, Math.Max(20, dest.Width - 12), 10f);
                Color textCol = disabled
                    ? new Color(145, 145, 152)
                    : (selected || primary || hovered)
                        ? new Color(255, 242, 196)
                        : new Color(240, 238, 232);
                Rectangle textRect = pressed ? new Rectangle(dest.X, dest.Y + 1, dest.Width, dest.Height) : dest;
                OrnateDraw.TextCentered(sb, text, textRect, fit, textCol, alpha, bold: selected || primary || hovered);
            }
        }

        /// <summary>
        /// Authentic MU Season 6 getGoldColor(dwZen) color progression (matches live S6 crimson-red for 10M+).
        /// </summary>
        public static Color GetS6GoldColor(long zen)
        {
            if (zen >= 10_000_000) return new Color(255, 68, 48);    // 10M+: S6 crimson-red (like 23,278,073)
            if (zen >= 1_000_000) return new Color(255, 206, 56);    // 1M+: classic gold
            if (zen >= 100_000) return new Color(120, 236, 128);     // 100k+: bright green
            return new Color(238, 238, 244);                         // <100k: crisp white
        }
    }
}
