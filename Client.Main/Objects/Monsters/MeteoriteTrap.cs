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

        public MeteoriteTrap()
        {
            RenderShadow = false;
            Interactive = false;
            BoundingBoxLocal = new BoundingBox(
                new Vector3(-560f, -560f, -100f),
                new Vector3(560f, 560f, 450f));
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
