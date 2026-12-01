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
    /// (NewUICharacterInfoWindow / NewUIMyInventory, 190x429 native ratio scaled to 304x644).
    /// All textures come directly from the standard client Data/Interface archive.
    /// </summary>
    internal static class S6ClassicFrame
    {
        public const int PanelWidth = 304;
        public const int PanelHeight = 644;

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
            "Interface/newui_item_ring.tga"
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
        public static Texture2D BtnQuest { get; private set; }
        public static Texture2D BtnPet { get; private set; }
        public static Texture2D BtnMaster { get; private set; }
        public static Texture2D BtnExit { get; private set; }
        public static Texture2D BtnRepair { get; private set; }
        public static Texture2D BtnOpenShop { get; private set; }
        public static Texture2D BtnCloseShop { get; private set; }
        public static Texture2D BtnPill { get; private set; }

        public static Texture2D ItemBox { get; private set; }
        public static Texture2D MoneyBar { get; private set; }

        private static readonly Texture2D[] s_equipSlotTextures = new Texture2D[12];
        private static Task s_loadTask;

        public static Texture2D GetEquipSlotTexture(byte slot)
            => slot < s_equipSlotTextures.Length ? s_equipSlotTextures[slot] : null;

        private static bool IsUsable(Texture2D t) => t != null && !t.IsDisposed;

        public static Task EnsureLoadedAsync()
        {
            if (IsUsable(Top) && IsUsable(ItemBox) && IsUsable(StatHeaderBox))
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
            BtnQuest = await SafeLoad(tl, "Interface/newui_chainfo_btn_quest.tga");
            BtnPet = await SafeLoad(tl, "Interface/newui_chainfo_btn_pet.tga");
            BtnMaster = await SafeLoad(tl, "Interface/newui_chainfo_btn_master.tga");
            BtnExit = await SafeLoad(tl, "Interface/newui_exit_00.tga");
            BtnRepair = await SafeLoad(tl, "Interface/newui_repair_00.tga");
            BtnOpenShop = await SafeLoad(tl, "Interface/newui_Bt_openshop.tga");
            BtnCloseShop = await SafeLoad(tl, "Interface/newui_Bt_closeshop.tga");
            BtnPill = await SafeLoad(tl, "Interface/newui_btn_empty_very_small.tga");

            ItemBox = await SafeLoad(tl, "Interface/newui_item_box.tga");
            MoneyBar = await SafeLoad(tl, "Interface/newui_item_money.tga");

            // Match NewUIMyInventory.cpp::LoadImages() exact mapping:
            // Slot 0 (Left visual / Right hand weapon) -> newui_item_weapon(L).tga
            // Slot 1 (Right visual / Left hand shield) -> newui_item_weapon(R).tga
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
        }

        /// <summary>
        /// Draws the authentic S6 5-piece window frame (newui_msgbox_back + item_back04/02-L/02-R/03)
        /// plus a subtle outer drop shadow and centered title text.
        /// </summary>
        public static void DrawWindowFrame(SpriteBatch sb, Rectangle rect, string title, float alpha, string subtitle = null)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            Color tint = Color.White * alpha;

            // Soft outer drop shadow so the S6 panel floats cleanly over bright snow or busy maps
            if (pixel != null)
            {
                sb.Draw(pixel, new Rectangle(rect.X + 4, rect.Y + 5, rect.Width, rect.Height), Color.Black * (0.48f * alpha));
            }

            // Native S6 proportions: 190x429 -> top=64, bottom=45, side=21
            int topH = (int)MathF.Round(rect.Width * (64f / 190f));
            int botH = (int)MathF.Round(rect.Width * (45f / 190f));
            int sideW = (int)MathF.Round(rect.Width * (21f / 190f));
            int midH = Math.Max(0, rect.Height - topH - botH);

            if (IsUsable(Back))
            {
                sb.Draw(Back, new Rectangle(rect.X + 4, rect.Y + 4, rect.Width - 8, rect.Height - 8), tint);
            }
            else if (pixel != null)
            {
                sb.Draw(pixel, rect, new Color(16, 18, 26) * (0.95f * alpha));
            }

            if (IsUsable(Top))
                sb.Draw(Top, new Rectangle(rect.X, rect.Y, rect.Width, topH), tint);
            if (IsUsable(Left) && midH > 0)
                sb.Draw(Left, new Rectangle(rect.X, rect.Y + topH, sideW, midH), tint);
            if (IsUsable(Right) && midH > 0)
                sb.Draw(Right, new Rectangle(rect.Right - sideW, rect.Y + topH, sideW, midH), tint);
            if (IsUsable(Bottom))
                sb.Draw(Bottom, new Rectangle(rect.X, rect.Bottom - botH, rect.Width, botH), tint);

            if (!string.IsNullOrEmpty(title))
            {
                if (string.IsNullOrEmpty(subtitle))
                {
                    var titleRect = new Rectangle(rect.X + 26, rect.Y + 12, rect.Width - 52, 28);
                    OrnateDraw.TextCentered(sb, title, titleRect, 15.5f, new Color(255, 232, 168), alpha, bold: true);
                }
                else
                {
                    var titleRect = new Rectangle(rect.X + 26, rect.Y + 8, rect.Width - 52, 22);
                    var subRect = new Rectangle(rect.X + 26, rect.Y + 29, rect.Width - 52, 18);
                    OrnateDraw.TextCentered(sb, title, titleRect, 15f, new Color(255, 236, 180), alpha, bold: true);
                    OrnateDraw.TextCentered(sb, subtitle, subRect, 11.5f, new Color(185, 206, 232), alpha);
                }
            }
        }

        /// <summary>
        /// Draws the authentic S6 recessed metallic info table (newui_item_table01~03).
        /// </summary>
        public static void DrawTableBox(SpriteBatch sb, Rectangle rect, float alpha)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            if (pixel != null)
                sb.Draw(pixel, new Rectangle(rect.X + 3, rect.Y + 3, Math.Max(0, rect.Width - 6), Math.Max(0, rect.Height - 6)),
                    new Color(6, 8, 12) * (0.68f * alpha));

            Color tint = Color.White * alpha;
            const int c = 14;
            if (IsUsable(TableTL) && IsUsable(TableTR) && IsUsable(TableBL) && IsUsable(TableBR) &&
                rect.Width >= c * 2 && rect.Height >= c * 2)
            {
                int innerW = rect.Width - c * 2;
                int innerH = rect.Height - c * 2;
                sb.Draw(TableTL, new Rectangle(rect.X, rect.Y, c, c), tint);
                sb.Draw(TableTR, new Rectangle(rect.Right - c, rect.Y, c, c), tint);
                sb.Draw(TableBL, new Rectangle(rect.X, rect.Bottom - c, c, c), tint);
                sb.Draw(TableBR, new Rectangle(rect.Right - c, rect.Bottom - c, c, c), tint);
                if (innerW > 0)
                {
                    if (IsUsable(TableTop))
                        sb.Draw(TableTop, new Rectangle(rect.X + c, rect.Y, innerW, c), tint);
                    if (IsUsable(TableBottom))
                        sb.Draw(TableBottom, new Rectangle(rect.X + c, rect.Bottom - c, innerW, c), tint);
                }
                if (innerH > 0)
                {
                    if (IsUsable(TableLeft))
                        sb.Draw(TableLeft, new Rectangle(rect.X, rect.Y + c, c, innerH), tint);
                    if (IsUsable(TableRight))
                        sb.Draw(TableRight, new Rectangle(rect.Right - c, rect.Y + c, c, innerH), tint);
                }
            }
            else if (pixel != null)
            {
                UiDrawHelper.DrawBorder(sb, rect, new Color(128, 108, 68) * (0.85f * alpha));
            }
        }

        /// <summary>
        /// Draws an authentic S6 2-frame vertical button sheet (36x58 = 2x 36x29, or 16x30 = 2x 16x15).
        /// </summary>
        public static void DrawTwoFrameButton(
            SpriteBatch sb,
            Texture2D tex,
            Rectangle dest,
            bool hovered,
            bool pressed,
            bool disabled = false,
            bool selected = false,
            float alpha = 1f)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            if (IsUsable(tex))
            {
                int frameH = Math.Max(1, tex.Height / 2);
                int frameIndex = (pressed || selected) && !disabled ? 1 : 0;
                var src = new Rectangle(0, frameIndex * frameH, tex.Width, frameH);
                Color tint = disabled
                    ? new Color(115, 115, 120) * (0.75f * alpha)
                    : hovered
                        ? new Color(255, 245, 218) * alpha
                        : Color.White * alpha;
                sb.Draw(tex, dest, src, tint);
                if (selected && pixel != null)
                    UiDrawHelper.DrawBorder(sb, dest, new Color(248, 198, 76) * (0.9f * alpha), 1);
                else if (hovered && !disabled && pixel != null)
                    UiDrawHelper.DrawBorder(sb, dest, new Color(230, 192, 110) * (0.55f * alpha), 1);
            }
            else if (pixel != null)
            {
                Color bg = disabled ? new Color(36, 36, 40) : pressed ? new Color(120, 86, 32) : hovered ? new Color(82, 62, 30) : new Color(42, 34, 24);
                sb.Draw(pixel, dest, bg * alpha);
                UiDrawHelper.DrawBorder(sb, dest, new Color(172, 138, 72) * alpha);
            }
        }

        /// <summary>
        /// Draws an authentic S6 3-frame bronze pill button (newui_btn_empty_very_small.tga, 54x69 = 3x 54x23).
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
            float alpha = 1f)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            if (IsUsable(BtnPill))
            {
                int frameH = Math.Max(1, BtnPill.Height / 3);
                int frame = disabled ? 0 : (pressed || selected) ? 2 : hovered ? 1 : 0;
                var src = new Rectangle(0, frame * frameH, BtnPill.Width, frameH);
                Color tint = disabled
                    ? new Color(130, 130, 136) * (0.75f * alpha)
                    : selected
                        ? new Color(255, 232, 165) * alpha
                        : Color.White * alpha;
                sb.Draw(BtnPill, dest, src, tint);
                if (selected && pixel != null)
                    UiDrawHelper.DrawBorder(sb, dest, new Color(255, 214, 96) * (0.92f * alpha), 1);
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
                        : new Color(242, 218, 160);
                Rectangle textRect = pressed ? new Rectangle(dest.X, dest.Y + 1, dest.Width, dest.Height) : dest;
                OrnateDraw.TextCentered(sb, text, textRect, fontSize, textCol, alpha, bold: selected || hovered);
            }
        }

        /// <summary>
        /// Draws a compact S6 top-right corner close button on the title header so mobile players can
        /// also tap top-right to close (in addition to the classic bottom-left exit icon).
        /// </summary>
        public static void DrawTopCloseX(SpriteBatch sb, Rectangle rect, bool hovered, float alpha)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            if (pixel != null)
            {
                Color bg = hovered ? new Color(135, 38, 32) : new Color(28, 22, 18);
                sb.Draw(pixel, rect, bg * (0.82f * alpha));
                UiDrawHelper.DrawBorder(sb, rect, (hovered ? new Color(255, 204, 108) : new Color(156, 126, 72)) * (0.9f * alpha));
            }
            OrnateDraw.TextCentered(sb, "×", new Rectangle(rect.X, rect.Y - 1, rect.Width, rect.Height), 15f,
                hovered ? Color.White : new Color(235, 212, 162), alpha, bold: true);
        }

        /// <summary>
        /// Authentic MU Season 6 getGoldColor(dwZen) color progression.
        /// </summary>
        public static Color GetS6GoldColor(long zen)
        {
            if (zen >= 10_000_000) return new Color(255, 128, 48);   // High gold: orange
            if (zen >= 1_000_000) return new Color(255, 214, 72);    // Millions: classic gold
            if (zen >= 100_000) return new Color(120, 236, 128);     // 100k+: bright green
            return new Color(238, 238, 244);                         // <100k: crisp white
        }
    }
}
