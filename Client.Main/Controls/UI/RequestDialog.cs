using Client.Main.Graphics;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Text;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Controllers;

namespace Client.Main.Controls.UI
{
    public class RequestDialog : DialogControl
    {
        // ═══════════════════════════════════════════════════════════════
        // MODERN DARK THEME (muonline-ui-design skill)
        // ═══════════════════════════════════════════════════════════════
        private static class Theme
        {
            // Background layers (5 levels for depth)
            public static Color BgDarkest => ModernHudTheme.BgDarkest;
            public static Color BgDark => ModernHudTheme.BgDark;
            public static Color BgMid => ModernHudTheme.BgMid;
            public static Color BgLight => ModernHudTheme.BgLight;
            public static Color BgLighter => ModernHudTheme.BgLighter;

            // Primary Accent - Warm Gold (MU signature color)
            public static Color Accent => ModernHudTheme.Accent;
            public static Color AccentBright => ModernHudTheme.AccentBright;
            public static Color AccentDim => ModernHudTheme.AccentDim;
            public static Color AccentGlow => ModernHudTheme.AccentGlow;

            // Secondary accent - Cool Blue (optional)
            public static Color Secondary => ModernHudTheme.Secondary;
            public static Color SecondaryBright => ModernHudTheme.SecondaryBright;
            public static Color SecondaryDim => ModernHudTheme.SecondaryDim;

            // Borders (3 levels)
            public static Color BorderOuter => ModernHudTheme.BorderOuter;
            public static Color BorderInner => ModernHudTheme.BorderInner;
            public static Color BorderHighlight => ModernHudTheme.BorderHighlight;

            // Interactive Elements
            public static Color SlotBg => ModernHudTheme.SlotBg;
            public static Color SlotBorder => ModernHudTheme.SlotBorder;
            public static Color SlotHover => ModernHudTheme.SlotHover;
            public static Color SlotSelected => ModernHudTheme.SlotSelected;

            // Text (4 levels)
            public static Color TextWhite => ModernHudTheme.TextWhite;
            public static Color TextGold => ModernHudTheme.TextGold;
            public static Color TextGray => ModernHudTheme.TextGray;
            public static Color TextDark => ModernHudTheme.TextDark;

            // Status colors
            public static Color Success => ModernHudTheme.Success;
            public static Color Warning => ModernHudTheme.Warning;
            public static Color Danger => ModernHudTheme.Danger;
        }

        private const int BASE_BG_WIDTH = 480;
        private const int BASE_BG_HEIGHT = 236;
        private const int HEADER_AREA_H = 54;
        private const int SIDE_PAD = 32;
        private const int TEXT_INNER_PAD = 18;
        private const int BTN_HEIGHT = 42;
        private const int BTN_MIN_WIDTH = 148;
        private const int BTN_GAP = 20;
        private const int BOTTOM_PAD = 24;

        private readonly LabelControl _label;
        private readonly ButtonControl _acceptButton;
        private readonly ButtonControl _rejectButton;

        private bool _infoOnly = false; // single OK button mode
        private bool _closeHovered;
        private Rectangle _contentBoxLocal;

        private static readonly ILogger _logger
            = MuGame.AppLoggerFactory?.CreateLogger<RequestDialog>();

        public event EventHandler Accepted;
        public event EventHandler Rejected;

        private string _rawText = string.Empty;

        public string Text
        {
            get => _rawText;
            set
            {
                _rawText = value ?? string.Empty;
                UpdateWrappedText();
                AdjustSizeAndLayout();
            }
        }

        private RequestDialog()
        {
            Interactive = true; // consume mouse interactions over the dialog
            Align = ControlAlign.HorizontalCenter | ControlAlign.VerticalCenter;
            AutoViewSize = false;
            BorderThickness = 0;
            BackgroundColor = Color.Transparent;

            _label = new LabelControl
            {
                FontSize = 14.5f,
                TextColor = new Color(240, 238, 232),
                TextAlign = HorizontalAlign.Center
            };
            Controls.Add(_label);

            _acceptButton = MakeButton(
                text: Localization.Loc.IsChinese ? "确定" : "Accept",
                bg: Theme.BgDarkest,
                bgH: Color.Lerp(Theme.BgLight, Theme.AccentDim, 0.35f),
                bgP: Color.Lerp(Theme.BgDarkest, Theme.AccentDim, 0.55f),
                border: Theme.BorderInner,
                textColor: Theme.TextWhite,
                hoverTextColor: Theme.TextGold,
                disabledTextColor: Theme.TextDark);
            _acceptButton.Click += (s, e) => { Scene?.SetMouseInputConsumed(); Accepted?.Invoke(this, EventArgs.Empty); Close(); };
            Controls.Add(_acceptButton);

            _rejectButton = MakeButton(
                text: Localization.Loc.IsChinese ? "取消" : "Reject",
                bg: Theme.BgDarkest,
                bgH: Color.Lerp(Theme.BgLight, Theme.Danger, 0.25f),
                bgP: Color.Lerp(Theme.BgDarkest, Theme.Danger, 0.45f),
                border: Theme.BorderInner,
                textColor: Theme.TextWhite,
                hoverTextColor: Theme.TextGold,
                disabledTextColor: Theme.TextDark);
            _rejectButton.Click += (s, e) => { Scene?.SetMouseInputConsumed(); Rejected?.Invoke(this, EventArgs.Empty); Close(); };
            Controls.Add(_rejectButton);

            if (S6ClassicFrame.Top == null)
                _ = S6ClassicFrame.EnsureLoadedAsync();

            AdjustButtonSize(_acceptButton);
            AdjustButtonSize(_rejectButton);

            UpdateWrappedText();
            AdjustSizeAndLayout();
        }

        private void SetButtonLabels(string acceptText, string rejectText)
        {
            bool layoutNeedsUpdate = false;
            if (!string.IsNullOrWhiteSpace(acceptText) && !_acceptButton.Text.Equals(acceptText, StringComparison.Ordinal))
            {
                _acceptButton.Text = acceptText;
                AdjustButtonSize(_acceptButton);
                layoutNeedsUpdate = true;
            }

            if (!string.IsNullOrWhiteSpace(rejectText) && !_rejectButton.Text.Equals(rejectText, StringComparison.Ordinal))
            {
                _rejectButton.Text = rejectText;
                AdjustButtonSize(_rejectButton);
                layoutNeedsUpdate = true;
            }

            if (layoutNeedsUpdate)
            {
                AdjustSizeAndLayout();
            }
        }

        private static void AdjustButtonSize(ButtonControl button)
        {
            float width = OrnateDraw.Measure(button.Text ?? string.Empty, button.FontSize).X;
            int paddedWidth = (int)Math.Ceiling(width) + 40;
            int finalWidth = Math.Clamp(Math.Max(paddedWidth, BTN_MIN_WIDTH), BTN_MIN_WIDTH, 210);
            button.ViewSize = new Point(finalWidth, BTN_HEIGHT);
            button.ControlSize = new Point(finalWidth, BTN_HEIGHT);
        }

        private void SetInfoMode()
        {
            _infoOnly = true;
            _acceptButton.Text = Localization.Loc.IsChinese ? "确定" : "OK";
            AdjustButtonSize(_acceptButton);
            _rejectButton.Visible = false;
            AdjustSizeAndLayout();
        }

        private void AdjustSizeAndLayout()
        {
            int width = BASE_BG_WIDTH;

            // Measure wrapped text height accurately with UiFont metrics
            string[] lines = (_label.Text ?? string.Empty).Split('\n');
            float lineH = Math.Max(22f, OrnateDraw.Measure("测试Ag", _label.FontSize).Y + 4f);
            int measuredTextH = Math.Max((int)MathF.Ceiling(lines.Length * lineH), _label.ControlSize.Y);
            int boxH = Math.Max(88, measuredTextH + TEXT_INNER_PAD * 2);

            int btnY = HEADER_AREA_H + 8 + boxH + 16;
            int height = Math.Max(BASE_BG_HEIGHT, btnY + BTN_HEIGHT + BOTTOM_PAD);

            // Center content box cleanly when window hits minimum height
            int availBoxH = height - BOTTOM_PAD - BTN_HEIGHT - 16 - (HEADER_AREA_H + 8);
            boxH = Math.Max(boxH, availBoxH);
            btnY = height - BOTTOM_PAD - BTN_HEIGHT;

            ControlSize = new Point(width, height);
            ViewSize = ControlSize;

            _contentBoxLocal = new Rectangle(SIDE_PAD - 8, HEADER_AREA_H + 8, width - (SIDE_PAD - 8) * 2, boxH);

            _label.X = (width - _label.ControlSize.X) / 2;
            _label.Y = _contentBoxLocal.Y + Math.Max(10, (_contentBoxLocal.Height - _label.ControlSize.Y) / 2);

            if (_infoOnly)
            {
                int startX = (width - _acceptButton.ViewSize.X) / 2;
                _acceptButton.X = startX;
                _acceptButton.Y = btnY;
            }
            else
            {
                int unifiedBtnW = Math.Max(_acceptButton.ViewSize.X, _rejectButton.ViewSize.X);
                int maxAllowedW = (width - SIDE_PAD * 2 - BTN_GAP) / 2;
                unifiedBtnW = Math.Min(unifiedBtnW, maxAllowedW);
                _acceptButton.ViewSize = _acceptButton.ControlSize = new Point(unifiedBtnW, BTN_HEIGHT);
                _rejectButton.ViewSize = _rejectButton.ControlSize = new Point(unifiedBtnW, BTN_HEIGHT);

                int totalBtnsWidth = unifiedBtnW * 2 + BTN_GAP;
                int startX = (width - totalBtnsWidth) / 2;
                _acceptButton.X = startX;
                _acceptButton.Y = btnY;
                _rejectButton.X = startX + unifiedBtnW + BTN_GAP;
                _rejectButton.Y = btnY;
            }
        }

        private static bool IsNoLineStartPunctuation(char c)
            => c is ')' or '）' or ']' or '】' or '」' or '』' or ',' or '，' or '.' or '。' or '!' or '！' or '?' or '？' or '、' or ':' or '：' or ';' or '；';

        private void UpdateWrappedText()
        {
            float maxWidth = BASE_BG_WIDTH - (SIDE_PAD + TEXT_INNER_PAD) * 2;
            if (maxWidth <= 40f)
            {
                _label.Text = _rawText;
                return;
            }

            var sb = new StringBuilder();
            string[] paragraphs = _rawText.Replace("\r\n", "\n").Split('\n');

            for (int p = 0; p < paragraphs.Length; p++)
            {
                if (p > 0) sb.Append('\n');
                string para = paragraphs[p];
                if (string.IsNullOrEmpty(para)) continue;

                var current = new StringBuilder();
                for (int i = 0; i < para.Length; i++)
                {
                    char ch = para[i];
                    string candidate = current.ToString() + ch;
                    float w = OrnateDraw.Measure(candidate, _label.FontSize).X;
                    if (current.Length > 0 && w > maxWidth)
                    {
                        // Avoid putting a lone closing punctuation mark like ')' or '。' at the start of the next line.
                        if (IsNoLineStartPunctuation(ch) && w <= maxWidth + 14f)
                        {
                            current.Append(ch);
                            continue;
                        }

                        sb.Append(current);
                        sb.Append('\n');
                        current.Clear();
                        if (ch == ' ') continue;
                    }
                    current.Append(ch);
                }
                if (current.Length > 0)
                {
                    sb.Append(current);
                }
            }

            _label.Text = sb.ToString();
        }

        private static ButtonControl MakeButton(string text,
                                                Color bg, Color bgH, Color bgP,
                                                Color border,
                                                Color textColor, Color hoverTextColor, Color disabledTextColor)
            => new ButtonControl
            {
                Text = text,
                FontSize = 14f,
                ViewSize = new Point(BTN_MIN_WIDTH, BTN_HEIGHT),
                ControlSize = new Point(BTN_MIN_WIDTH, BTN_HEIGHT),
                BackgroundColor = Color.Transparent,
                HoverBackgroundColor = Color.Transparent,
                PressedBackgroundColor = Color.Transparent,
                BorderColor = Color.Transparent,
                BorderThickness = 0,
                TextColor = textColor,
                HoverTextColor = hoverTextColor,
                DisabledTextColor = disabledTextColor
            };

        public static RequestDialog Show(string text,
                                         Action onAccept = null,
                                         Action onReject = null,
                                         string acceptText = null,
                                         string rejectText = null)
        {
            var scene = MuGame.Instance?.ActiveScene;
            if (scene == null)
            {
                _logger?.LogDebug("[RequestDialog.Show] Error: ActiveScene is null.");
                return null;
            }

            foreach (var r in scene.Controls.OfType<RequestDialog>().ToList())
                r.Close();

            var dlg = new RequestDialog { Text = text };
            dlg.SetButtonLabels(acceptText, rejectText);
            if (onAccept != null) dlg.Accepted += (s, e) => onAccept();
            if (onReject != null) dlg.Rejected += (s, e) => onReject();

            dlg.ShowDialog();
            dlg.BringToFront();
            return dlg;
        }

        /// <summary>
        /// Shows a simple informational dialog with a centered OK button.
        /// </summary>
        public static RequestDialog ShowInfo(string text)
        {
            var scene = MuGame.Instance?.ActiveScene;
            if (scene == null)
            {
                _logger?.LogDebug("[RequestDialog.ShowInfo] Error: ActiveScene is null.");
                return null;
            }

            // Close existing dialogs
            foreach (var r in scene.Controls.OfType<RequestDialog>().ToList())
                r.Close();

            var dlg = new RequestDialog { Text = text };
            dlg.SetInfoMode();
            dlg.ShowDialog();
            dlg.BringToFront();
            return dlg;
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (!Visible || Status != GameControlStatus.Ready)
                return;

            var mouse = MuGame.Instance.UiMouseState;
            var prev = MuGame.Instance.PrevUiMouseState;
            Rectangle closeRect = S6ClassicFrame.GetBuiltInCloseRect(DisplayRectangle);
            _closeHovered = closeRect.Contains(mouse.Position);

            bool clicked = mouse.LeftButton == Microsoft.Xna.Framework.Input.ButtonState.Pressed &&
                           prev.LeftButton == Microsoft.Xna.Framework.Input.ButtonState.Released;
            if (clicked && _closeHovered)
            {
                Scene?.SetMouseInputConsumed();
                if (!_infoOnly)
                    Rejected?.Invoke(this, EventArgs.Empty);
                Close();
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (Status != GameControlStatus.Ready || !Visible) return;

            var sb = GraphicsManager.Instance.Sprite;
            var pixel = GraphicsManager.Instance.Pixel;
            using var scope = new SpriteBatchScope(sb, SpriteSortMode.Deferred, BlendState.AlphaBlend, GraphicsManager.GetQualityLinearSamplerState(), transform: UiScaler.SpriteTransform);

            // Subtle modal backdrop dim so the dialog stands out crisply over bright battle VFX
            if (pixel != null)
            {
                Point vs = UiScaler.VirtualSize;
                sb.Draw(pixel, new Rectangle(0, 0, vs.X, vs.Y), Color.Black * (0.45f * Alpha));
            }

            Rectangle rect = DisplayRectangle;
            string title = Localization.Loc.IsChinese
                ? (_infoOnly ? "系统提示" : "操作确认")
                : (_infoOnly ? "Notice" : "Confirmation");

            S6ClassicFrame.DrawWindowFrame(sb, rect, title, Alpha, titleFontSize: 15f);
            S6ClassicFrame.DrawBuiltInCloseHover(sb, rect, _closeHovered, Alpha);

            // Classic S6 recessed metallic text box
            var contentBox = new Rectangle(rect.X + _contentBoxLocal.X, rect.Y + _contentBoxLocal.Y, _contentBoxLocal.Width, _contentBoxLocal.Height);
            S6ClassicFrame.DrawTableBox(sb, contentBox, Alpha, fillDarkness: 0.66f);

            // Draw centered wrapped message lines with crisp OrnateDraw typography
            string[] lines = (_label.Text ?? string.Empty).Split('\n');
            float lineH = Math.Max(22f, OrnateDraw.Measure("测试Ag", _label.FontSize).Y + 4f);
            float totalH = lines.Length * lineH;
            float startY = contentBox.Y + Math.Max(10f, (contentBox.Height - totalH) * 0.5f);
            for (int i = 0; i < lines.Length; i++)
            {
                var lineRect = new Rectangle(contentBox.X + TEXT_INNER_PAD, (int)MathF.Round(startY + i * lineH), Math.Max(20, contentBox.Width - TEXT_INNER_PAD * 2), (int)MathF.Ceiling(lineH));
                OrnateDraw.TextCentered(sb, lines[i], lineRect, _label.FontSize, new Color(242, 240, 234), Alpha);
            }

            // Draw authentic S6 carved stone bevel buttons over the interactive button bounds
            if (_acceptButton.Visible)
            {
                S6ClassicFrame.DrawClassicButton(
                    sb,
                    _acceptButton.DisplayRectangle,
                    _acceptButton.Text,
                    hovered: _acceptButton.IsMouseOver,
                    pressed: _acceptButton.IsMouseOver && _acceptButton.IsMousePressed,
                    selected: false,
                    disabled: !_acceptButton.Enabled,
                    primary: true,
                    alpha: Alpha,
                    maxFontSize: 14.5f);
            }

            if (_rejectButton.Visible)
            {
                S6ClassicFrame.DrawClassicButton(
                    sb,
                    _rejectButton.DisplayRectangle,
                    _rejectButton.Text,
                    hovered: _rejectButton.IsMouseOver,
                    pressed: _rejectButton.IsMouseOver && _rejectButton.IsMousePressed,
                    selected: false,
                    disabled: !_rejectButton.Enabled,
                    primary: false,
                    alpha: Alpha,
                    maxFontSize: 14.5f);
            }
        }

        public override void Dispose()
        {
            base.Dispose();
        }

        // Consume clicks anywhere on the dialog (background or label), so they don't reach the world.
        public override bool OnClick()
        {
            return true; // don't propagate; buttons will handle their own click events
        }

        protected override void OnThemeChanged(UiThemeChangedEventArgs e)
        {
            base.OnThemeChanged(e);
            UpdateWrappedText();
            AdjustSizeAndLayout();
        }
    }
}
