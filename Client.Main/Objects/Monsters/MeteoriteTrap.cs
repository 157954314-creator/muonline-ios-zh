using Client.Main.Controls;
using Client.Main.Models;
using Client.Main.Objects.Effects;
using Microsoft.Xna.Framework;

namespace Client.Main.Objects.Monsters
{
    [NpcInfo(103, "Meteorite Trap")]
    public class MeteoriteTrap : MonsterObject
    {
        private const int AttackMeteorCount = 14;   // SourceMain5.2: AttackTime 1..14 at 25 Hz
        private const int AmbientMeteorCount = 7;   // Visible corridor warning rain before stepping in
        private const float AmbientTriggerRadiusSq = 1350f * 1350f;
        private double _nextAmbientShowerSec = -1.0;

        public MeteoriteTrap()
        {
            RenderShadow = false;
            Interactive = false;
            BoundingBoxLocal = new BoundingBox(
                new Vector3(-560f, -560f, -100f),
                new Vector3(560f, 560f, 450f));
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);

            if (Status != GameControlStatus.Ready ||
                !Visible ||
                World is not WalkableWorldControl world ||
                world.Walker == null)
            {
                return;
            }

            double now = gameTime.TotalGameTime.TotalSeconds;
            if (_nextAmbientShowerSec < 0.0)
            {
                _nextAmbientShowerSec = now + 0.25 + MuGame.Random.NextDouble() * 1.8;
                return;
            }

            if (now < _nextAmbientShowerSec)
                return;

            Vector2 trapPos2D = new(Position.X, Position.Y);
            Vector2 heroPos2D = new(world.Walker.Position.X, world.Walker.Position.Y);
            if (Vector2.DistanceSquared(trapPos2D, heroPos2D) <= AmbientTriggerRadiusSq)
            {
                SpawnShower(world, AmbientMeteorCount, primaryTarget: null);
            }

            _nextAmbientShowerSec = now + 2.1 + MuGame.Random.NextDouble() * 1.1;
        }

        public override void OnPerformAttack(int attackType = 1)
        {
            base.OnPerformAttack(attackType);

            if (World is not WalkableWorldControl world)
                return;

            ushort targetId = LastAttackTargetId;
            Vector3? targetPosition = null;

            if (targetId != 0 && world.TryGetWalkerById(targetId, out var target))
                targetPosition = target.WorldPosition.Translation;

            if (MuGame.Instance?.GameTime != null)
            {
                _nextAmbientShowerSec = MuGame.Instance.GameTime.TotalGameTime.TotalSeconds + 2.4 + MuGame.Random.NextDouble() * 0.8;
            }

            SpawnShower(world, AttackMeteorCount, targetPosition);
        }

        private void SpawnShower(WalkableWorldControl world, int count, Vector3? primaryTarget)
        {
            var shower = new MeteoriteTrapShowerEffect(
                this,
                WorldPosition.Translation,
                meteorCount: count,
                primaryTarget: primaryTarget);
            world.Objects.Add(shower);
            _ = shower.Load();
        }
    }
}
