#nullable enable
using System;
using System.Collections.Generic;
using Client.Main.Controllers;
using Client.Main.Controls;
using Client.Main.Controls.UI;
using Client.Main.Controls.UI.Game;
using Client.Main.Graphics;
using Client.Main.Models;
using Client.Main.Objects.Player;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Scenes
{
    internal sealed class GameScenePlayerMenuController
    {
        private const double PlayerMenuHintCooldownSeconds = 0.3;

        private readonly GameScene _scene;
        private readonly Action<string> _whisperRequested;
        private readonly Action<ushort, string> _duelRequested;

        private PlayerContextMenu? _playerContextMenu;
        private PlayerTargetBarControl? _targetBar;
        private LabelControl? _playerMenuHint;
        private double _playerMenuHoverTime;
        private ushort? _playerMenuHoverId;
        private double _playerMenuHintCooldown;
        private float _playerMenuHintAlpha;

        // Track tap-without-drag so camera rotation or joystick swipes never trigger accidental player selection
        private Point _leftPressStart;
        private bool _leftPressTracked;

        public GameScenePlayerMenuController(GameScene scene, Action<string> whisperRequested, Action<ushort, string> duelRequested)
        {
            _scene = scene ?? throw new ArgumentNullException(nameof(scene));
            _whisperRequested = whisperRequested;
            _duelRequested = duelRequested;
        }

        public void Initialize()
        {
            if (_targetBar == null)
            {
                _targetBar = new PlayerTargetBarControl(_scene);
                _scene.Controls.Add(_targetBar);
            }

            if (_playerMenuHint != null)
                return;

            _playerMenuHint = new LabelControl
            {
                Text = Localization.Loc.IsChinese ? "ALT + 右键：玩家菜单" : "ALT + RMB: player menu",
                FontSize = 11f,
                Padding = new Margin { Left = 6, Right = 6, Top = 4, Bottom = 4 },
                BackgroundColor = new Color(0, 0, 0, 180),
                TextColor = Color.White,
                HasShadow = true,
                Visible = false,
                Interactive = false
            };
            _scene.Controls.Add(_playerMenuHint);
            _playerMenuHint.BringToFront();
        }

        public bool IsMenuVisible =>
            _playerContextMenu?.Visible == true ||
            _targetBar?.HasOverlapPicker == true;

        public void HideMenu()
        {
            if (_playerContextMenu?.Visible == true)
            {
                _playerContextMenu.Visible = false;
                _playerMenuHintCooldown = PlayerMenuHintCooldownSeconds;
            }
            _targetBar?.HideOverlapPicker();
        }

        public void ResetOnWorldUnavailable()
        {
            if (_playerContextMenu?.Visible == true)
                _playerContextMenu.Visible = false;
            _targetBar?.ClearAll();
            if (_playerMenuHint?.Visible == true)
                _playerMenuHint.Visible = false;
            _playerMenuHoverTime = 0;
            _playerMenuHoverId = null;
            _playerMenuHintCooldown = 0;
            _playerMenuHintAlpha = 0;
            _leftPressTracked = false;
        }

        /// <summary>
        /// Opens the unified dark-obsidian player social menu from Chat names, Friends, Guild, or Party lists.
        /// Works for both nearby and remote players (auto-enabling Whisper/Friend when remote).
        /// </summary>
        public void ShowQuickMenuForPlayerName(string playerName, Point screenPos, ushort playerId = 0)
        {
            if (string.IsNullOrWhiteSpace(playerName))
                return;

            if (_scene.Hero != null && string.Equals(playerName.Trim(), _scene.Hero.Name, StringComparison.OrdinalIgnoreCase))
                return;

            EnsureContextMenu();
            _playerContextMenu!.SetTarget(playerId, playerName);
            _playerContextMenu.ShowAt(screenPos.X, screenPos.Y);
            _playerContextMenu.BringToFront();
            _targetBar?.HideOverlapPicker();
            _playerMenuHintCooldown = PlayerMenuHintCooldownSeconds;
            _playerMenuHintAlpha = 0;
            if (_playerMenuHint != null)
                _playerMenuHint.Visible = false;
        }

        public void Update(GameTime gameTime, KeyboardState keyboardState, MouseState uiMouse, MouseState prevUiMouse)
        {
            bool contextMenuOpened = false;
            bool isMobile = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

            bool leftJustPressed = uiMouse.LeftButton == ButtonState.Pressed && prevUiMouse.LeftButton == ButtonState.Released;
            bool leftJustReleased = prevUiMouse.LeftButton == ButtonState.Pressed && uiMouse.LeftButton == ButtonState.Released;
            bool rightJustReleased = prevUiMouse.RightButton == ButtonState.Pressed && uiMouse.RightButton == ButtonState.Released;

            if (leftJustPressed)
            {
                _leftPressStart = uiMouse.Position;
                _leftPressTracked = !_scene.IsMouseInputConsumedThisFrame;
            }

            bool cleanTouchTap = isMobile &&
                                 leftJustReleased &&
                                 _leftPressTracked &&
                                 Vector2.Distance(_leftPressStart.ToVector2(), uiMouse.Position.ToVector2()) <= 14f;

            if (leftJustReleased)
                _leftPressTracked = false;

            if (!_scene.IsMouseInputConsumedThisFrame && _scene.World is WalkableWorldControl)
            {
                bool altPressed = keyboardState.IsKeyDown(Keys.LeftAlt) || keyboardState.IsKeyDown(Keys.RightAlt);
                bool desktopAltRmb = !isMobile && altPressed && rightJustReleased;

                if (cleanTouchTap || desktopAltRmb)
                {
                    var hits = CollectPlayersNearScreenPoint(uiMouse.Position);
                    if (hits.Count == 1)
                    {
                        if (_targetBar != null)
                        {
                            _targetBar.SelectPlayer(hits[0].Id, hits[0].Name);
                            _scene.SetMouseInputConsumed();
                            contextMenuOpened = true;
                        }
                        else
                        {
                            ShowQuickMenuForPlayerName(hits[0].Name, uiMouse.Position, hits[0].Id);
                            _scene.SetMouseInputConsumed();
                            contextMenuOpened = true;
                        }
                    }
                    else if (hits.Count >= 2 && _targetBar != null)
                    {
                        // Crowded spot: show compact overlap disambiguation bubble right next to tap
                        _targetBar.ShowOverlapPicker(hits, uiMouse.Position);
                        _scene.SetMouseInputConsumed();
                        contextMenuOpened = true;
                    }
                }
            }

            if (_playerContextMenu?.Visible == true && !contextMenuOpened)
            {
                bool clickReleasedOutside = (leftJustReleased || rightJustReleased) && !_playerContextMenu.IsMouseOver;
                if (clickReleasedOutside)
                {
                    _playerContextMenu.Visible = false;
                    _playerMenuHintCooldown = PlayerMenuHintCooldownSeconds;
                }
            }

            UpdatePlayerMenuHint(gameTime, keyboardState, _scene.MouseHoverObject as PlayerObject, uiMouse.Position);
        }

        private List<PlayerTargetBarControl.TargetCandidate> CollectPlayersNearScreenPoint(Point screenPos)
        {
            var results = new List<(float ScreenDistSq, PlayerTargetBarControl.TargetCandidate Candidate)>();
            var seenIds = new HashSet<ushort>();
            var gd = MuGame.Instance?.GraphicsDevice;
            var cam = Camera.Instance;
            var heroLoc = _scene.Hero?.Location ?? Vector2.Zero;
            var charState = MuGame.Network?.GetCharacterState();

            bool HasShop(ushort id) =>
                charState != null &&
                charState.PlayerShopTitles.TryGet(id, out string title) &&
                !string.IsNullOrWhiteSpace(title);

            // Always include the exact 3D-raycast hovered player if any
            if (_scene.MouseHoverObject is PlayerObject hovered &&
                hovered != _scene.Hero &&
                hovered.World == _scene.World &&
                hovered.NetworkId != 0 &&
                !string.IsNullOrWhiteSpace(hovered.Name))
            {
                seenIds.Add(hovered.NetworkId);
                int tileDist = (int)MathF.Round(Vector2.Distance(heroLoc, hovered.Location));
                results.Add((0f, new PlayerTargetBarControl.TargetCandidate(hovered.NetworkId, hovered.Name, tileDist, HasShop(hovered.NetworkId))));
            }

            // Project all nearby players to detect overlapping characters in crowded towns (Lorencia / bosses)
            if (gd != null && cam != null && _scene.World is WalkableWorldControl ww)
            {
                foreach (var kv in ww.WalkerObjectsById)
                {
                    if (kv.Value is not PlayerObject po ||
                        po == _scene.Hero ||
                        po.Hidden ||
                        po.World != _scene.World ||
                        po.NetworkId == 0 ||
                        string.IsNullOrWhiteSpace(po.Name) ||
                        seenIds.Contains(po.NetworkId))
                    {
                        continue;
                    }

                    // Project chest center (~105 world units above feet) into virtual UI coordinates
                    Vector3 anchor = po.WorldPosition.Translation + new Vector3(0f, 0f, 105f);
                    Vector3 proj = gd.Viewport.Project(anchor, cam.Projection, cam.View, Matrix.Identity);
                    if (proj.Z < 0f || proj.Z > 1f)
                        continue;

                    Vector2 v = UiScaler.ToVirtual(new Vector2(proj.X, proj.Y));
                    float dx = MathF.Abs(screenPos.X - v.X);
                    float dy = MathF.Abs(screenPos.Y - v.Y);
                    if (dx <= 34f && dy <= 52f)
                    {
                        seenIds.Add(po.NetworkId);
                        float dSq = dx * dx + dy * dy;
                        int tileDist = (int)MathF.Round(Vector2.Distance(heroLoc, po.Location));
                        results.Add((dSq, new PlayerTargetBarControl.TargetCandidate(po.NetworkId, po.Name, tileDist, HasShop(po.NetworkId))));
                    }
                }
            }

            results.Sort((a, b) =>
            {
                int cmp = a.ScreenDistSq.CompareTo(b.ScreenDistSq);
                return cmp != 0 ? cmp : a.Candidate.DistanceTiles.CompareTo(b.Candidate.DistanceTiles);
            });

            var finalList = new List<PlayerTargetBarControl.TargetCandidate>(results.Count);
            for (int i = 0; i < results.Count; i++)
                finalList.Add(results[i].Candidate);
            return finalList;
        }

        private void EnsureContextMenu()
        {
            if (_playerContextMenu != null)
                return;

            _playerContextMenu = new PlayerContextMenu();
            _scene.Controls.Add(_playerContextMenu);
            _playerContextMenu.WhisperRequested += _whisperRequested;
            _playerContextMenu.DuelRequested += _duelRequested;
        }

        private void UpdatePlayerMenuHint(GameTime gameTime, KeyboardState keyboardState, PlayerObject? hoveredPlayer, Point mousePos)
        {
            const double hintDelaySeconds = 0.35;
            double dt = gameTime.ElapsedGameTime.TotalSeconds;

            if (_playerMenuHintCooldown > 0)
                _playerMenuHintCooldown = Math.Max(0, _playerMenuHintCooldown - dt);

            bool isMobile = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
            bool ctrlDown = keyboardState.IsKeyDown(Keys.LeftControl) || keyboardState.IsKeyDown(Keys.RightControl);
            bool menuOpen = IsMenuVisible;
            bool playerValid = hoveredPlayer != null && hoveredPlayer != _scene.Hero && hoveredPlayer.World == _scene.World;
            bool shouldShow = !isMobile && playerValid && !ctrlDown && !menuOpen && _playerMenuHintCooldown <= 0;

            if (!playerValid)
            {
                _playerMenuHoverId = null;
                _playerMenuHoverTime = 0;
            }

            if (shouldShow && hoveredPlayer != null && _playerMenuHoverId == hoveredPlayer.NetworkId)
                _playerMenuHoverTime += dt;
            else if (hoveredPlayer != null)
            {
                _playerMenuHoverId = hoveredPlayer.NetworkId;
                _playerMenuHoverTime = 0;
            }

            bool pastDelay = _playerMenuHoverTime >= hintDelaySeconds;
            float targetAlpha = (shouldShow && pastDelay) ? 1f : 0f;
            _playerMenuHintAlpha = MathHelper.Lerp(_playerMenuHintAlpha, targetAlpha, (float)Math.Min(1, dt * 8));

            if (_playerMenuHint == null)
                return;

            _playerMenuHint.Alpha = _playerMenuHintAlpha;

            if (_playerMenuHintAlpha < 0.01f)
            {
                _playerMenuHint.Visible = false;
                return;
            }

            var hintPosition = new Point(mousePos.X + 14, mousePos.Y + 18);
            int hintWidth = _playerMenuHint.ControlSize.X + _playerMenuHint.Padding.Left + _playerMenuHint.Padding.Right;
            int hintHeight = _playerMenuHint.ControlSize.Y + _playerMenuHint.Padding.Top + _playerMenuHint.Padding.Bottom;
            _playerMenuHint.ViewSize = new Point(hintWidth, hintHeight);

            int maxX = UiScaler.VirtualSize.X - hintWidth - 4;
            int maxY = UiScaler.VirtualSize.Y - hintHeight - 4;
            _playerMenuHint.X = Math.Clamp(hintPosition.X, 4, Math.Max(4, maxX));
            _playerMenuHint.Y = Math.Clamp(hintPosition.Y, 4, Math.Max(4, maxY));
            _playerMenuHint.Visible = true;
            _playerMenuHint.BringToFront();
        }
    }
}
