using System;
using System.Collections.Generic;
using System.Text;
using Client.Main.Controllers;
using Client.Main.Models;
using Microsoft.Xna.Framework;

namespace Client.Main.Controls.UI
{
    /// <summary>
    /// Manages slim top-center event &amp; system notification ribbons with automatic
    /// same-event deduplication and short 5.5s auto-fade lifetime.
    /// </summary>
    public class NotificationManager : UIControl
    {
        // ──────────────────────────── Fields ────────────────────────────
        private readonly List<FloatingText> _active = new List<FloatingText>();
        private readonly object _sync = new object();

        private Vector2 _spawnCenter;
        private float _latestTotalSeconds;
        private float _lastProcessedTotalSeconds = -1f;

        private const int MAX_NOTICES = 2;
        private const float TOP_ANCHOR_Y = 84f;
        private const float NOTICE_GAP = 6f;

        private static readonly string[] KnownEventPrefixes =
        {
            "赤色要塞", "血色城堡", "恶魔广场", "幻影寺院", "白魔法师", "黄金部队", "骷髅王", "冰霜巨蛛", "昆顿",
            "Chaos Castle", "Blood Castle", "Devil Square", "Illusion Temple", "White Wizard", "Golden Invasion"
        };

        // ───────────────────────── Constructors ─────────────────────────
        public NotificationManager()
        {
            Visible = true;
            Interactive = false;
            UpdateSpawnCenter();
        }

        private void UpdateSpawnCenter()
        {
            // Place cleanly below the top HUD toolbar (Y=10..62) and top-right buff row (Y=26..72),
            // completely out of the character/combat center of the viewport.
            _spawnCenter = new Vector2(
                UiScaler.VirtualSize.X * 0.5f,
                TOP_ANCHOR_Y);
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            lock (_sync)
            {
                UpdateSpawnCenter();
                RecalculateStack();
            }
        }

        // ────────────────────────── Public API ──────────────────────────
        /// <summary>
        /// Adds a new notification, using the last known game time.
        /// </summary>
        public void AddNotification(string text, Color color)
        {
            AddNotificationInternal(text, color, _latestTotalSeconds);
        }

        /// <summary>
        /// Adds a new notification at the specified game time.
        /// </summary>
        public void AddNotification(string text, Color color, GameTime gameTime)
        {
            AddNotificationInternal(text, color, (float)gameTime.TotalGameTime.TotalSeconds);
        }

        // ──────────────────────── Private Methods ───────────────────────
        private void AddNotificationInternal(string text, Color color, float creationTime)
        {
            if (string.IsNullOrWhiteSpace(text))
                return;

            lock (_sync)
            {
                AddNoticeSlot(text.Trim(), color, creationTime);
            }
        }

        private static string BuildDedupeKey(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            foreach (var prefix in KnownEventPrefixes)
            {
                if (text.Contains(prefix, StringComparison.OrdinalIgnoreCase))
                    return "EVT:" + prefix;
            }

            // Fallback: strip countdown digits & spaces so "将在 5 分钟" and "将在 4 分钟" collapse to one slot.
            var sb = new StringBuilder(text.Length);
            foreach (char ch in text)
            {
                if (!char.IsDigit(ch) && !char.IsWhiteSpace(ch))
                    sb.Append(ch);
            }
            return sb.ToString();
        }

        private void AddNoticeSlot(string text, Color color, float creationTime)
        {
            string incomingKey = BuildDedupeKey(text);
            int replaceIndex = -1;
            if (!string.IsNullOrEmpty(incomingKey))
            {
                for (int i = 0; i < _active.Count; i++)
                {
                    if (string.Equals(BuildDedupeKey(_active[i].Text), incomingKey, StringComparison.OrdinalIgnoreCase))
                    {
                        replaceIndex = i;
                        break;
                    }
                }
            }

            var note = new FloatingText(text, color, _spawnCenter, creationTime);

            if (replaceIndex >= 0)
            {
                // Replace same-event countdown in place so "5 min" and "4 min" never stack together.
                var existing = _active[replaceIndex];
                Controls.Remove(existing);
                _active[replaceIndex] = note;
                Controls.Add(note);
            }
            else
            {
                while (_active.Count >= MAX_NOTICES)
                {
                    var oldest = _active[0];
                    Controls.Remove(oldest);
                    _active.RemoveAt(0);
                }

                _active.Add(note);
                Controls.Add(note);
            }

            RecalculateStack();
        }

        /// <summary>
        /// Arranges active top-center notices in a tight vertical stack without gaps.
        /// </summary>
        private void RecalculateStack()
        {
            float currentY = _spawnCenter.Y;
            foreach (var note in _active)
            {
                float h = note.ControlSize.Y > 0 ? note.ControlSize.Y : 24f;
                note.SetCenterX(_spawnCenter.X);
                note.SetCenterY(currentY + h * 0.5f);
                currentY += h + NOTICE_GAP;
            }
        }

        // ───────────────────────── Overrides ──────────────────────────
        public override void Update(GameTime gameTime)
        {
            float totalSec = (float)gameTime.TotalGameTime.TotalSeconds;
            if (totalSec == _lastProcessedTotalSeconds)
            {
                return;
            }
            _lastProcessedTotalSeconds = totalSec;
            _latestTotalSeconds = totalSec;

            bool removedAny = false;
            lock (_sync)
            {
                for (int i = _active.Count - 1; i >= 0; i--)
                {
                    var note = _active[i];
                    note.Update(gameTime);
                    if (!note.Visible || note.Status == GameControlStatus.Disposed)
                    {
                        Controls.Remove(note);
                        _active.RemoveAt(i);
                        removedAny = true;
                    }
                }

                if (removedAny)
                {
                    RecalculateStack();
                }
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible)
                return;

            lock (_sync)
            {
                for (int i = 0; i < _active.Count; i++)
                {
                    _active[i].Draw(gameTime);
                }
            }
        }
    }
}
