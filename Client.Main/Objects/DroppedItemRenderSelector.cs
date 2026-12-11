using System;
using System.Collections.Generic;
using Client.Main.Graphics;
using Microsoft.Xna.Framework;

namespace Client.Main.Objects
{
    /// <summary>
    /// Per-frame selector that caps how many dropped-item 3D models render simultaneously.
    /// When many drops stack on the same tile, only the highest-priority representative renders.
    /// When unique tiles exceed the configured budget (or AFK power-save cap), valuable drops
    /// (Jewels / Excellent / Ancient / Set) and drops closest to the player/camera win.
    /// Hidden items remain fully pickable by MU Helper and manual click.
    /// </summary>
    internal sealed class DroppedItemRenderSelector
    {
        private const int SafetyCeiling = 220;
        private const int AfkPowerSaveCap = 16;

        private readonly Dictionary<int, int> _tileBestIndex = new(256);
        private readonly List<(int Index, int Priority, float DistSq)> _candidates = new(256);

        private static int GetEffectiveCap()
        {
            if (Constants.IsAfkPowerSaveActive)
                return AfkPowerSaveCap;

            int configured = Constants.MAX_GROUND_DROPS_RENDERED;
            if (configured <= 0)
                return SafetyCeiling;

            return Math.Clamp(configured, 8, SafetyCeiling);
        }

        private static int GetItemPriority(DroppedItemObject item)
        {
            if (item.IsHighlightDrop)
                return 2; // Jewels, Excellent, Ancient, Set, Boss/Quest drops
            if (!item.IsMoney)
                return 1; // Regular equipment / consumables
            return 0;     // Zen piles
        }

        /// <summary>
        /// Call once per frame before drawing dropped items.
        /// Sets DroppedItemObject.RenderVisuals on each item.
        /// </summary>
        public void SelectRenderableItems(IReadOnlyList<DroppedItemObject> items, GameTime gameTime)
        {
            int count = items.Count;
            if (count == 0)
                return;

            int cap = GetEffectiveCap();
            if (count <= cap)
            {
                for (int i = 0; i < count; i++)
                    items[i].RenderVisuals = true;
                return;
            }

            _tileBestIndex.Clear();
            for (int i = 0; i < count; i++)
            {
                var item = items[i];
                item.RenderVisuals = false;
                if (!item.Visible)
                    continue;

                int tileKey = item.TileKey;
                if (_tileBestIndex.TryGetValue(tileKey, out int bestIdx))
                {
                    var existing = items[bestIdx];
                    int curPrio = GetItemPriority(item);
                    int bestPrio = GetItemPriority(existing);
                    if (curPrio > bestPrio || (curPrio == bestPrio && item.RawId < existing.RawId))
                        _tileBestIndex[tileKey] = i;
                }
                else
                {
                    _tileBestIndex[tileKey] = i;
                }
            }

            if (_tileBestIndex.Count <= cap)
            {
                foreach (var kv in _tileBestIndex)
                    items[kv.Value].RenderVisuals = true;
                return;
            }

            Vector3 refPos = Camera.Instance?.Target ?? Vector3.Zero;
            _candidates.Clear();
            foreach (var kv in _tileBestIndex)
            {
                int idx = kv.Value;
                var item = items[idx];
                float dx = item.Position.X - refPos.X;
                float dy = item.Position.Y - refPos.Y;
                float distSq = dx * dx + dy * dy;
                _candidates.Add((idx, GetItemPriority(item), distSq));
            }

            _candidates.Sort(static (a, b) =>
            {
                int prioCmp = b.Priority.CompareTo(a.Priority);
                if (prioCmp != 0)
                    return prioCmp;
                return a.DistSq.CompareTo(b.DistSq);
            });

            int limit = Math.Min(cap, _candidates.Count);
            for (int i = 0; i < limit; i++)
                items[_candidates[i].Index].RenderVisuals = true;
        }
    }
}
