using Client.Main.Content;
using System.Threading.Tasks;

namespace Client.Main.Objects.Monsters
{
    [NpcInfo(350, "Berserker")]
    public class Berserker : SoundMonsterObject
    {
        protected override string AttackSoundPath => "Sound/w37/ber_attack-01.wav";
        protected override string DeathSoundPath => "Sound/w37/ber_death.wav";

        protected override string GetMoveSoundPath() =>
            MuGame.Random.Next(2) == 0 ? "Sound/w37/ber_idle-01.wav" : "Sound/w37/ber_idle-02.wav";

        protected override string GetAttackSoundPath(int attackType) =>
            MuGame.Random.Next(2) == 0 ? "Sound/w37/ber_attack-01.wav" : "Sound/w37/ber_attack-02.wav";

        public Berserker()
        {
            Scale = 1.0f;
        }

        public override async Task Load()
        {
            Model = await BMDLoader.Instance.Prepare($"Monster/Monster107.bmd");
            await base.Load();
        }
    }
}
