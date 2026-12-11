namespace Client.Main.Objects.Monsters
{
    // Crywolf field variants (316, 317) and Barracks/Refuge 3rd-quest trainee variants (409-412).
    [NpcInfo(316, "Balram")]
    internal class CrywolfBalram : Balram { public CrywolfBalram() { } }

    [NpcInfo(317, "Soram")]
    internal class CrywolfSoram : Soram { public CrywolfSoram() { } }

    [NpcInfo(409, "Balram (Trainee Soldier)")]
    internal class BalramTrainee : Balram { public BalramTrainee() { } }

    [NpcInfo(410, "Death Spirit (Trainee Soldier)")]
    internal class DeathSpiritTrainee : DeathSpirit { public DeathSpiritTrainee() { } }

    [NpcInfo(411, "Soram (Trainee Soldier)")]
    internal class SoramTrainee : Soram { public SoramTrainee() { } }

    [NpcInfo(412, "Dark Elf (Trainee Soldier)")]
    internal class DarkElfTrainee : DarkElf { public DarkElfTrainee() { } }
}
