#nullable enable
using System;
using System.Threading.Tasks;
using Client.Main.Controls;
using Client.Main.Core.Models;
using Client.Main.Objects;
using Microsoft.Xna.Framework;

namespace Client.Main.Core.Utilities
{
    /// <summary>
    /// Shared arrival check, walkable goal resolution, and packet dispatch for ground item pickup
    /// so manual tap, mobile [拾取] button, Spacebar, and MU Helper all require walking onto the item's tile.
    /// </summary>
    internal static class ItemPickupHelper
    {
        /// <summary>
        /// Visual 3D body radius (in tiles) from the item's tile center required to pick up on a walkable tile.
        /// Ensures the character visibly steps onto the item's position before looting.
        /// </summary>
        public const float DirectPickupVisualRadiusTiles = 0.55f;

        /// <summary>
        /// Fallback radius when the item landed on an unwalkable/blocked tile and the character
        /// finished walking onto the nearest walkable neighbor tile (diagonal neighbor = ~1.414 tiles).
        /// </summary>
        public const float BlockedTilePickupVisualRadiusTiles = 1.65f;

        public static Vector2 GetVisualTile(WalkerObject walker)
        {
            const float halfTile = Constants.TERRAIN_SCALE * 0.5f;
            return new Vector2(
                (walker.Position.X - halfTile) / Constants.TERRAIN_SCALE,
                (walker.Position.Y - halfTile) / Constants.TERRAIN_SCALE);
        }

        public static bool HasArrivedAtPickupTile(WalkableWorldControl? world, WalkerObject? walker, Vector2 itemTile)
        {
            if (walker == null)
                return false;

            float visualDist = Vector2.Distance(GetVisualTile(walker), itemTile);
            bool itemWalkable = world?.IsWalkable(itemTile) ?? true;
            if (itemWalkable)
            {
                if (visualDist <= DirectPickupVisualRadiusTiles)
                    return true;

                // Safety: if walker already came to rest on itemTile, allow minor sub-tile offset.
                return !walker.IsMoving &&
                       Vector2.Distance(walker.Location, itemTile) <= 0.5f &&
                       visualDist <= 0.95f;
            }

            return !walker.IsMoving && visualDist <= BlockedTilePickupVisualRadiusTiles;
        }

        public static Vector2 ResolveWalkGoal(WalkableWorldControl? world, Vector2 fromTile, Vector2 itemTile)
        {
            if (world == null || world.IsWalkable(itemTile))
                return itemTile;

            Vector2 best = itemTile;
            float bestDistSq = float.MaxValue;
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0)
                        continue;

                    int tx = (int)itemTile.X + dx;
                    int ty = (int)itemTile.Y + dy;
                    if (tx < 0 || ty < 0 || tx >= Constants.TERRAIN_SIZE || ty >= Constants.TERRAIN_SIZE)
                        continue;

                    var candidate = new Vector2(tx, ty);
                    if (!world.IsWalkable(candidate))
                        continue;

                    float dSq = Vector2.DistanceSquared(fromTile, candidate);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        best = candidate;
                    }
                }
            }

            return best;
        }

        public static bool TrySendPickup(ScopeObject? scopeObject)
        {
            if (scopeObject == null)
                return false;

            var network = MuGame.Network;
            var charState = network?.GetCharacterState();
            var charSvc = network?.GetCharacterService();
            if (network == null || charState == null || charSvc == null)
                return false;

            ushort rawId = scopeObject.RawId;
            charState.SetPendingPickupRawId(rawId);

            if (scopeObject is ItemScopeObject itemScope)
            {
                charState.StashPickedItem(itemScope.ItemData.ToArray());
            }
            else if (scopeObject is not MoneyScopeObject)
            {
                return false;
            }

            var targetVersion = network.TargetVersion;
            _ = Task.Run(async () =>
            {
                try
                {
                    await charSvc.SendPickupItemRequestAsync(rawId, targetVersion);
                }
                catch
                {
                }
            });
            return true;
        }
    }
}
