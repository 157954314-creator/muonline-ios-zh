using Client.Main.Controls;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Client.Main.Core.Utilities
{
    public class PathNode
    {
        public Vector2 Position { get; private set; }
        public PathNode Parent { get; set; }
        public float GCost { get; set; } // Cost from the start
        public float HCost { get; set; } // Heuristic to the goal
        public float FCost => GCost + HCost;

        public PathNode(Vector2 position)
        {
            Reset(position);
        }

        public void Reset(Vector2 position)
        {
            Position = position;
            GCost = float.MaxValue;
            HCost = 0;
            Parent = null;
        }
    }

    public static class Pathfinding
    {
        // Reused direction offsets to avoid per-call array allocations in GetNeighbors
        private static readonly Vector2[] Directions = new[]
        {
            new Vector2(0, -1),  // North
            new Vector2(0, 1),   // South
            new Vector2(-1, 0),  // West
            new Vector2(1, 0),   // East
            new Vector2(-1, -1), // Northwest
            new Vector2(1, -1),  // Northeast
            new Vector2(-1, 1),  // Southwest
            new Vector2(1, 1)    // Southeast
        };

        // Thread-local buffers to avoid per-call allocations in A*
        private static readonly ThreadLocal<PathfindingContext> _ctx = new(() => new PathfindingContext());
        private static readonly SemaphoreSlim _workerGate = new(Math.Clamp(Environment.ProcessorCount / 4, 1, 2));

        public static List<Vector2> FindPath(Vector2 start, Vector2 goal, WorldControl world)
            => FindPath(start, goal, world, CancellationToken.None);

        public static Task<List<Vector2>> FindPathAsync(
            Vector2 start,
            Vector2 goal,
            WorldControl world,
            CancellationToken cancellationToken)
            => RunBoundedAsync(
                token => FindPath(start, goal, world, token),
                cancellationToken);

        /// <summary>
        /// Long-distance auto-walk A* variant that stays clear of wall edges (avoiding S20/S6 ATT
        /// boundary mismatches), prevents diagonal wall-corner cutting, and avoids runtime-learned
        /// server-blocked tiles.
        /// </summary>
        public static Task<List<Vector2>> FindPathAsync(
            Vector2 start,
            Vector2 goal,
            WorldControl world,
            CancellationToken cancellationToken,
            bool avoidWallHugging,
            IReadOnlySet<int> extraBlockedTiles = null)
            => RunBoundedAsync(
                token => FindPath(start, goal, world, token, int.MaxValue, avoidWallHugging, extraBlockedTiles),
                cancellationToken);

        public static int PackTileKey(int x, int y) => ((y & 0xFF) << 8) | (x & 0xFF);
        public static int PackTileKey(Vector2 tile) => PackTileKey((int)tile.X, (int)tile.Y);

        /// <summary>
        /// Executes a CPU pathfinding job through the shared bounded worker gate. Compound
        /// searches (for example, finding an accessible tile around an NPC) use this method so
        /// they cannot bypass the global pathfinding concurrency limit with a raw Task.Run.
        /// </summary>
        public static async Task<T> RunBoundedAsync<T>(
            Func<CancellationToken, T> work,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(work);

            // Cancellation is an expected result when a newer movement request supersedes
            // the current one. Avoid propagating a canceled Task/OperationCanceledException,
            // because debuggers treat the cooperative cancellation as an unhandled user-code
            // exception even though callers catch it later.
            bool enteredGate = false;
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    if (await _workerGate.WaitAsync(16).ConfigureAwait(false))
                    {
                        enteredGate = true;
                        break;
                    }
                }

                if (!enteredGate || cancellationToken.IsCancellationRequested)
                    return default;

                // Do not pass the token to Task.Run. The worker observes it cooperatively and
                // returns default instead of creating a canceled Task that throws on await.
                return await Task.Run(() => work(cancellationToken)).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return default;
            }
            finally
            {
                if (enteredGate)
                    _workerGate.Release();
            }
        }

        public static List<Vector2> FindPath(
            Vector2 start,
            Vector2 goal,
            WorldControl world,
            CancellationToken cancellationToken)
            => FindPath(start, goal, world, cancellationToken, int.MaxValue);

        /// <summary>
        /// A* limited to <paramref name="maxExpandedNodes"/> expansions; returns null when the goal is not reached
        /// within the budget (an unreachable goal would otherwise flood the whole 256 x 256 map).
        /// </summary>
        public static List<Vector2> FindPath(
            Vector2 start,
            Vector2 goal,
            WorldControl world,
            CancellationToken cancellationToken,
            int maxExpandedNodes)
            => FindPath(start, goal, world, cancellationToken, maxExpandedNodes, avoidWallHugging: false, extraBlockedTiles: null);

        public static List<Vector2> FindPath(
            Vector2 start,
            Vector2 goal,
            WorldControl world,
            CancellationToken cancellationToken,
            int maxExpandedNodes,
            bool avoidWallHugging,
            IReadOnlySet<int> extraBlockedTiles)
        {
            if (avoidWallHugging)
            {
                var safePath = FindPathCore(start, goal, world, cancellationToken, maxExpandedNodes, avoidWallHugging: true, forbidCornerCut: true, extraBlockedTiles);
                if (safePath != null || cancellationToken.IsCancellationRequested)
                    return safePath;
                // Fallback if a narrow 1-tile diagonal passage exists
                return FindPathCore(start, goal, world, cancellationToken, maxExpandedNodes, avoidWallHugging: true, forbidCornerCut: false, extraBlockedTiles);
            }

            return FindPathCore(start, goal, world, cancellationToken, maxExpandedNodes, avoidWallHugging: false, forbidCornerCut: false, extraBlockedTiles);
        }

        private static List<Vector2> FindPathCore(
            Vector2 start,
            Vector2 goal,
            WorldControl world,
            CancellationToken cancellationToken,
            int maxExpandedNodes,
            bool avoidWallHugging,
            bool forbidCornerCut,
            IReadOnlySet<int> extraBlockedTiles)
        {
            ArgumentNullException.ThrowIfNull(world);
            if (cancellationToken.IsCancellationRequested)
                return null;

            // Escape bridge: if the walker currently stands on a client-unwalkable tile (e.g. minor S6/S20
            // terrain border mismatch at a warp/respawn point), step cleanly to the nearest walkable tile
            // within radius 4 first so the player is never permanently frozen in place.
            List<Vector2> escapePrefix = null;
            Vector2 searchStart = start;
            if (!world.IsWalkable(start) && world.IsWalkable(goal))
            {
                if (TryFindNearestWalkableEscape(start, goal, world, 4, out Vector2 escapeTile))
                {
                    escapePrefix = BuildDirectStepBridge(start, escapeTile);
                    if (escapeTile == goal)
                        return escapePrefix;
                    searchStart = escapeTile;
                }
            }

            var ctx = _ctx.Value;
            ctx.Clear(avoidWallHugging);
            int expandedNodes = 0;

            try
            {
                PathNode startNode = ctx.GetOrCreateNode(searchStart);
                PathNode goalNode = ctx.GetOrCreateNode(goal);

                startNode.GCost = 0;
                startNode.HCost = Heuristic(searchStart, goal);
                ctx.OpenSet.Enqueue(startNode, startNode.FCost);

                while (ctx.OpenSet.Count > 0)
                {
                    if ((expandedNodes++ & 63) == 0 && cancellationToken.IsCancellationRequested)
                        return null;

                    if (expandedNodes > maxExpandedNodes)
                        return null;

                    PathNode currentNode = ctx.OpenSet.Dequeue();

                    if (currentNode.Position == goalNode.Position)
                    {
                        var path = RetracePath(startNode, currentNode);
                        if (escapePrefix != null && escapePrefix.Count > 0)
                        {
                            // escapePrefix ends at searchStart; path starts at searchStart, so skip duplicate junction.
                            var combined = new List<Vector2>(escapePrefix.Count + path.Count);
                            combined.AddRange(escapePrefix);
                            for (int i = (path.Count > 0 && path[0] == searchStart) ? 1 : 0; i < path.Count; i++)
                                combined.Add(path[i]);
                            return combined;
                        }
                        return path;
                    }

                    if (!ctx.ClosedSet.Add(currentNode.Position))
                        continue;

                    int curX = (int)currentNode.Position.X;
                    int curY = (int)currentNode.Position.Y;

                    // Avoid the iterator allocation previously created for every expanded node.
                    for (int directionIndex = 0; directionIndex < Directions.Length; directionIndex++)
                    {
                        Vector2 dir = Directions[directionIndex];
                        Vector2 neighborPos = currentNode.Position + dir;
                        if (!IsWithinMapBounds(neighborPos, world) || !world.IsWalkable(neighborPos))
                            continue;

                        if (extraBlockedTiles != null &&
                            neighborPos != goal &&
                            extraBlockedTiles.Contains(PackTileKey(neighborPos)))
                        {
                            continue;
                        }

                        // Prevent diagonal corner-cutting across wall corners / doorway edges.
                        if (forbidCornerCut && dir.X != 0 && dir.Y != 0)
                        {
                            var orthA = new Vector2(curX + dir.X, curY);
                            var orthB = new Vector2(curX, curY + dir.Y);
                            if (!world.IsWalkable(orthA) || !world.IsWalkable(orthB))
                                continue;
                            if (extraBlockedTiles != null &&
                                (extraBlockedTiles.Contains(PackTileKey(orthA)) || extraBlockedTiles.Contains(PackTileKey(orthB))))
                            {
                                continue;
                            }
                        }

                        if (ctx.ClosedSet.Contains(neighborPos))
                            continue;

                        PathNode neighborNode = ctx.GetOrCreateNode(neighborPos);
                        float stepCost = (dir.X != 0 && dir.Y != 0) ? 1.4142135f : 1.0f;
                        if (avoidWallHugging && neighborPos != goal)
                        {
                            stepCost += ctx.GetWallClearancePenalty((int)neighborPos.X, (int)neighborPos.Y, world);
                        }
                        float tentativeGCost = currentNode.GCost + stepCost;

                        if (tentativeGCost < neighborNode.GCost)
                        {
                            neighborNode.GCost = tentativeGCost;
                            neighborNode.HCost = Heuristic(neighborPos, goal);
                            neighborNode.Parent = currentNode;
                            ctx.OpenSet.Enqueue(neighborNode, neighborNode.FCost);
                        }
                    }
                }

                return null;
            }
            finally
            {
                ctx.ReleaseNodes();
            }
        }

        private static float Heuristic(Vector2 a, Vector2 b)
        {
            return Vector2.Distance(a, b);
        }

        private static float Distance(Vector2 a, Vector2 b)
        {
            return Vector2.Distance(a, b);
        }

        private static bool IsWithinMapBounds(Vector2 position, WorldControl world)
        {
            return position.X >= 0 && position.X < Constants.TERRAIN_SIZE &&
                   position.Y >= 0 && position.Y < Constants.TERRAIN_SIZE;
        }

        private static bool TryFindNearestWalkableEscape(
            Vector2 start,
            Vector2 goal,
            WorldControl world,
            int maxRadius,
            out Vector2 bestTile)
        {
            bestTile = default;
            bool found = false;
            float bestGoalDistSq = float.MaxValue;
            int sx = (int)start.X;
            int sy = (int)start.Y;

            for (int r = 1; r <= maxRadius; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r)
                            continue;

                        var candidate = new Vector2(sx + dx, sy + dy);
                        if (!IsWithinMapBounds(candidate, world) || !world.IsWalkable(candidate))
                            continue;

                        float distSq = Vector2.DistanceSquared(candidate, goal);
                        if (!found || distSq < bestGoalDistSq)
                        {
                            found = true;
                            bestGoalDistSq = distSq;
                            bestTile = candidate;
                        }
                    }
                }

                if (found)
                    return true;
            }

            return false;
        }

        private static List<Vector2> BuildDirectStepBridge(Vector2 from, Vector2 to)
        {
            var steps = new List<Vector2>(4);
            int cx = (int)from.X;
            int cy = (int)from.Y;
            int tx = (int)to.X;
            int ty = (int)to.Y;
            while (cx != tx || cy != ty)
            {
                cx += Math.Sign(tx - cx);
                cy += Math.Sign(ty - cy);
                steps.Add(new Vector2(cx, cy));
            }
            return steps;
        }

        private static List<Vector2> RetracePath(PathNode startNode, PathNode endNode)
        {
            List<Vector2> path = new();
            PathNode currentNode = endNode;

            while (currentNode != null && currentNode != startNode)
            {
                path.Add(currentNode.Position);
                currentNode = currentNode.Parent;
            }

            path.Reverse(); // Reverse the path to go from start to goal
            return path;
        }

        /// <summary>
        /// True when every tile of <see cref="BuildDirectPath"/> from start to goal is walkable (no allocation).
        /// </summary>
        public static bool IsDirectPathWalkable(Vector2 start, Vector2 goal, WorldControl world)
        {
            Vector2 current = start;
            while (current != goal)
            {
                if (current.X != goal.X)
                    current.X += (float)Math.Sign(goal.X - current.X);
                if (current.Y != goal.Y)
                    current.Y += (float)Math.Sign(goal.Y - current.Y);
                if (!IsWithinMapBounds(current, world) || !world.IsWalkable(current))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Builds a simple straight-line path ignoring obstacles. Used as a
        /// fallback when A* fails but we still need visible movement.
        /// </summary>
        public static List<Vector2> BuildDirectPath(Vector2 start, Vector2 goal)
        {
            List<Vector2> path = new();
            Vector2 current = start;
            while (current != goal)
            {
                if (current.X != goal.X)
                    current.X += (float)Math.Sign(goal.X - current.X);
                if (current.Y != goal.Y)
                    current.Y += (float)Math.Sign(goal.Y - current.Y);
                path.Add(current);
            }

            return path;
        }

        private sealed class PathfindingContext
        {
            private const float WallEdgePenalty = 1.6f;
            private const float NearWallPenalty = 0.35f;

            public PriorityQueue<PathNode, float> OpenSet { get; } = new();
            public Dictionary<Vector2, PathNode> AllNodes { get; } = new();
            public HashSet<Vector2> ClosedSet { get; } = new();
            private readonly Stack<PathNode> _nodePool = new();

            private int[] _clearanceStamp;
            private byte[] _clearanceTier; // 0 = open, 1 = within 2 tiles of wall, 2 = adjacent to wall
            private int _clearanceGeneration;

            public void Clear(bool needClearance = false)
            {
                OpenSet.Clear();
                ClosedSet.Clear();
                if (needClearance)
                {
                    _clearanceStamp ??= new int[Constants.TERRAIN_SIZE * Constants.TERRAIN_SIZE];
                    _clearanceTier ??= new byte[Constants.TERRAIN_SIZE * Constants.TERRAIN_SIZE];
                    _clearanceGeneration++;
                    if (_clearanceGeneration <= 0)
                    {
                        Array.Clear(_clearanceStamp);
                        _clearanceGeneration = 1;
                    }
                }
                // AllNodes cleared in ReleaseNodes
            }

            public float GetWallClearancePenalty(int x, int y, WorldControl world)
            {
                int idx = (y << 8) | x;
                if (_clearanceStamp[idx] == _clearanceGeneration)
                {
                    byte cached = _clearanceTier[idx];
                    return cached == 2 ? WallEdgePenalty : (cached == 1 ? NearWallPenalty : 0f);
                }

                byte tier = 0;
                // Ring 1 (immediate 8 neighbors): majority of S20/S6 ATT boundary mismatches sit here.
                for (int dy = -1; dy <= 1 && tier < 2; dy++)
                {
                    int ny = y + dy;
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0)
                            continue;
                        int nx = x + dx;
                        if ((uint)nx >= Constants.TERRAIN_SIZE || (uint)ny >= Constants.TERRAIN_SIZE ||
                            !world.IsWalkable(new Vector2(nx, ny)))
                        {
                            tier = 2;
                            break;
                        }
                    }
                }

                // Ring 2 (Chebyshev distance 2): gentle preference for open road centers.
                if (tier == 0)
                {
                    for (int dy = -2; dy <= 2 && tier == 0; dy++)
                    {
                        int ny = y + dy;
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            if (Math.Abs(dx) != 2 && Math.Abs(dy) != 2)
                                continue;
                            int nx = x + dx;
                            if ((uint)nx >= Constants.TERRAIN_SIZE || (uint)ny >= Constants.TERRAIN_SIZE ||
                                !world.IsWalkable(new Vector2(nx, ny)))
                            {
                                tier = 1;
                                break;
                            }
                        }
                    }
                }

                _clearanceStamp[idx] = _clearanceGeneration;
                _clearanceTier[idx] = tier;
                return tier == 2 ? WallEdgePenalty : (tier == 1 ? NearWallPenalty : 0f);
            }

            public PathNode GetOrCreateNode(Vector2 position)
            {
                if (AllNodes.TryGetValue(position, out PathNode node))
                {
                    return node;
                }

                node = _nodePool.Count > 0 ? _nodePool.Pop() : new PathNode(position);
                node.Reset(position);
                AllNodes[position] = node;
                return node;
            }

            public void ReleaseNodes()
            {
                foreach (var node in AllNodes.Values)
                {
                    _nodePool.Push(node);
                }
                AllNodes.Clear();
            }
        }
    }
}
