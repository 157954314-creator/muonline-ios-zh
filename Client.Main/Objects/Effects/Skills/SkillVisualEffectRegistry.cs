#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Client.Main.Core.Utilities;
using Microsoft.Extensions.Logging;

namespace Client.Main.Objects.Effects.Skills
{
    /// <summary>
    /// Registry for skill visual effects. Auto-discovers effect classes decorated with
    /// <see cref="SkillVisualEffectAttribute"/> at startup.
    /// </summary>
    public static class SkillVisualEffectRegistry
    {
        private static readonly Dictionary<ushort, ISkillVisualEffect> _effects = new();
        private static readonly Dictionary<ushort, ushort> _masterSkillReplaces = new();
        private static readonly ILogger? _logger;
        private static bool _initialized;

        static SkillVisualEffectRegistry()
        {
            _logger = MuGame.AppLoggerFactory?.CreateLogger("SkillVisualEffectRegistry");
        }

        /// <summary>
        /// Initializes the registry by discovering all effect classes.
        /// Call this once during game startup.
        /// </summary>
        public static void Initialize()
        {
            if (_initialized)
                return;

            _initialized = true;
            RegisterBuiltInEffects();
            DiscoverEffects();
            BuildMasterSkillFallbacks();
        }

        /// <summary>
        /// Tries to spawn a visual effect for the given skill.
        /// </summary>
        /// <param name="skillId">The skill ID.</param>
        /// <param name="context">The effect context with caster, target, and world.</param>
        /// <param name="effect">The spawned effect, or null if no effect registered.</param>
        /// <returns>True if an effect was spawned, false otherwise.</returns>
        public static bool TrySpawn(ushort skillId, SkillEffectContext context, out WorldObject? effect)
        {
            if (!_initialized)
                Initialize();

            if (TryResolveFactory(skillId, out var factory))
            {
                try
                {
                    effect = factory.CreateEffect(context);
                    if (effect != null)
                    {
                        _logger?.LogDebug("Spawned visual effect for skill {SkillId}: {EffectType}",
                            skillId, effect.GetType().Name);
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error creating visual effect for skill {SkillId}", skillId);
                }
            }

            effect = null;
            return false;
        }

        /// <summary>
        /// Spawns the skill visual into the world and starts loading it.
        /// </summary>
        public static bool SpawnInWorld(ushort skillId, SkillEffectContext context, Client.Main.Controls.WalkableWorldControl world) =>
            SpawnInWorld(skillId, context, world, out _);

        /// <summary>
        /// Spawns the skill visual into the world and starts loading it immediately on the current frame
        /// so cached effects become Ready and render before the server kill/hit response arrives.
        /// </summary>
        public static bool SpawnInWorld(ushort skillId, SkillEffectContext context, Client.Main.Controls.WalkableWorldControl world, out WorldObject? effect)
        {
            if (!TrySpawn(skillId, context, out effect) || effect == null)
                return false;

            WorldObject spawned = effect;
            if (spawned.Position == Microsoft.Xna.Framework.Vector3.Zero && context.Caster != null)
                spawned.Position = context.Caster.WorldPosition.Translation;

            if (spawned.World == null)
                world.Objects.Add(spawned);

            if (spawned.Status == Client.Main.Models.GameControlStatus.NonInitialized)
            {
                // Start loading immediately on the cast frame instead of deferring 1-4 frames
                // behind TaskScheduler. When textures/models are already cached, Load() finishes
                // synchronously so the effect renders on the very same frame the skill is cast.
                _ = spawned.Load();
            }

            if (spawned.Status == Client.Main.Models.GameControlStatus.Ready)
            {
                world.ActivateObjectForRendering(spawned);
            }

            return true;
        }

        /// <summary>
        /// Forces a newly spawned effect to bypass AnimationFrame release gating and primes its
        /// first tick immediately if it finished loading synchronously on this frame.
        /// </summary>
        public static void ReleaseAndPrimeImmediately(WorldObject? effect)
        {
            if (effect == null)
                return;

            if (effect is Objects.Effects.Joints.SourceSkillEffectBase sourceEffect)
                sourceEffect.ReleaseImmediately();

            var children = effect.Children;
            for (int i = 0; i < children.Count; i++)
            {
                if (children[i] is Objects.Effects.Joints.SourceSkillEffectBase child)
                    child.ReleaseImmediately();
            }

            if (effect.Status == Client.Main.Models.GameControlStatus.Ready)
            {
                var gt = MuGame.Instance?.GameTime;
                if (gt != null)
                {
                    effect.Update(gt);
                }
            }
        }

        /// <summary>
        /// Checks if a visual effect is registered for the given skill.
        /// </summary>
        public static bool HasEffect(ushort skillId)
        {
            if (!_initialized)
                Initialize();

            return TryResolveFactory(skillId, out _);
        }

        /// <summary>
        /// Gets all registered skill IDs with visual effects.
        /// </summary>
        public static IEnumerable<ushort> GetRegisteredSkillIds()
        {
            if (!_initialized)
                Initialize();

            return _effects.Keys;
        }

        /// <summary>
        /// Master-level skills reuse the visuals of the normal skill they replace (the original
        /// client maps them back to the base AT_SKILL before AttackStage), so a strengthener or
        /// mastery id without its own factory falls back along the replacement chain.
        /// </summary>
        private static bool TryResolveFactory(ushort skillId, out ISkillVisualEffect factory)
        {
            ushort current = skillId;
            for (int depth = 0; depth < 4; depth++)
            {
                if (_effects.TryGetValue(current, out factory!))
                    return true;

                if (!_masterSkillReplaces.TryGetValue(current, out ushort replaced) || replaced == current)
                    break;

                current = replaced;
            }

            factory = null!;
            return false;
        }

        private static void BuildMasterSkillFallbacks()
        {
            foreach (var entry in ServerMasterSkills.All)
            {
                if (entry.Replaced != 0)
                    _masterSkillReplaces[entry.Number] = entry.Replaced;
            }
        }

        private static void Register(ISkillVisualEffect effect, params ushort[] skillIds)
        {
            for (int i = 0; i < skillIds.Length; i++)
                _effects.TryAdd(skillIds[i], effect);
        }

        /// <summary>
        /// Explicit AOT/trimmer-safe registration of all built-in skill visual effect factories.
        /// Under Android Full AOT + LLVM + PublishTrimmed + UseInterpreter=false, reflection-only
        /// discovery via Assembly.GetTypes() + Activator.CreateInstance() can fail or skip types.
        /// </summary>
        private static void RegisterBuiltInEffects()
        {
            // Wizard / Soul Master / Grand Master
            Register(new PoisonSkillEffect(), 1);
            Register(new MeteoriteSkillEffect(), 2);
            Register(new LightningSkillEffect(), 3);
            Register(new FireBallSkillEffect(), 4);
            Register(new FlameSkillEffect(), 5, 378, 483);
            Register(new TeleportSkillEffect(), 6);
            Register(new IceSkillEffect(), 7);
            Register(new TwisterSkillEffect(), 8);
            Register(new EvilSpiritSkillEffect(), 9, 385, 487);
            Register(new HellFireSkillEffect(), 10, 388);
            Register(new PowerWaveSkillEffect(), 11);
            Register(new AquaBeamSkillEffect(), 12);
            Register(new CometfallSkillEffect(), 13, 382, 484);
            Register(new InfernoSkillEffect(), 14, 381, 486);
            Register(new TeleportAllySkillEffect(), 15);
            Register(new SoulBarrierSkillEffect(), 16);
            Register(new EnergyBallSkillEffect(), 17);
            Register(new DecaySkillEffect(), 38);
            Register(new IceStormSkillEffect(), 39, 302, 303, 304, 305, 306);
            Register(new NovaSkillEffect(), 40);
            Register(new NovaStartSkillEffect(), 58);
            Register(new ExpansionOfWizardrySkillEffect(), 233);

            // Knight / Elf / Magic Gladiator / Common
            Register(new ArrowSkillEffect(), 24, 25, 46, 51, 52, 235);
            Register(new ElfSupportSkillEffect(), 26, 27, 28, 30, 31, 32, 33, 34, 35, 36);
            Register(new TwistingSlashSkillEffect(), 41);
            Register(new RagefulBlowSkillEffect(), 42);
            Register(new DeathStabSkillEffect(), 43);
            Register(new CrescentMoonSlashSkillEffect(), 44);
            Register(new LanceSkillEffect(), 45);
            Register(new ImpaleSkillEffect(), 47);
            Register(new SwellLifeSkillEffect(), 48);
            Register(new FireBreathSkillEffect(), 49);
            Register(new FireSlashSkillEffect(), 55);
            Register(new PowerSlashSkillEffect(), 56);
            Register(new SpiralSlashSkillEffect(), 57);
            Register(new ComboSkillEffect(), 59);
            Register(new StrikeOfDestructionSkillEffect(), 232);
            Register(new RecoverySkillEffect(), 234);
            Register(new FlameStrikeSkillEffect(), 236);
            Register(new GiganticStormSkillEffect(), 237);

            // Dark Lord / Siege / Fenrir
            Register(new DarkLordForceSkillEffect(), 60, 66, 509);
            Register(new FireBurstSkillEffect(), 61, 508, 514);
            Register(new DarkHorseEarthquakeSkillEffect(), 62, 512, 516);
            Register(new PartySummonSkillEffect(), 63);
            Register(new CriticalDamageSkillEffect(), 64, 511, 515, 517);
            Register(new ElectricSpikeSkillEffect(), 65);
            Register(new StunSkillEffect(), 67);
            Register(new CancelFlashSkillEffect(), 68, 71);
            Register(new SwellManaSkillEffect(), 69);
            Register(new InvisibilitySkillEffect(), 70);
            Register(new RemoveBuffSkillEffect(), 72);
            Register(new ManaRaysSkillEffect(), 73);
            Register(new FireBlastSkillEffect(), 74);
            Register(new PlasmaStormSkillEffect(), 76);
            Register(new InfinityArrowSkillEffect(), 77, 441);
            Register(new FireScreamSkillEffect(), 78, 518);
            Register(new DarkLordExplosionSkillEffect(), 79);
            Register(new ChaoticDiseierSkillEffect(), 238);

            // Summoner
            Register(new DrainLifeSkillEffect(), 214, 458);
            Register(new ChainLightningSkillEffect(), 215, 455);
            Register(new LightningOrbSkillEffect(), 216);
            Register(new ThornsSkillEffect(), 217);
            Register(new BerserkerSkillEffect(), 218);
            Register(new SleepSkillEffect(), 219);
            Register(new BlindSkillEffect(), 220);
            Register(new WeaknessSkillEffect(), 221);
            Register(new EnervationSkillEffect(), 222);
            Register(new SummonExplosionSkillEffect(), 223);
            Register(new SummonRequiemSkillEffect(), 224);
            Register(new SummonPollutionSkillEffect(), 225);
            Register(new LightningShockSkillEffect(), 230);

            // Rage Fighter
            Register(new KillingBlowSkillEffect(), 260);
            Register(new BeastUppercutSkillEffect(), 261);
            Register(new ChainDriveSkillEffect(), 262);
            Register(new DarkSideSkillEffect(), 263);
            Register(new DragonRoarSkillEffect(), 264, 560);
            Register(new DragonSlasherSkillEffect(), 265);
            Register(new RageBuffSkillEffect(), 266, 267, 268);
            Register(new ChargeSkillEffect(), 269);
        }

        private static void DiscoverEffects()
        {
            var assembly = Assembly.GetExecutingAssembly();
            int registered = _effects.Count;

            Type?[] allTypes;
            try
            {
                allTypes = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                _logger?.LogWarning(ex, "Partial ReflectionTypeLoadException during skill effect discovery; using loaded types.");
                allTypes = ex.Types;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Skill effect reflection discovery skipped; using {Count} statically registered effects.", registered);
                return;
            }

            var effectTypes = allTypes
                .Where(t => t != null && !t.IsAbstract && !t.IsInterface)
                .Where(t => typeof(ISkillVisualEffect).IsAssignableFrom(t))
                .Where(t => t!.GetCustomAttributes<SkillVisualEffectAttribute>().Any());

            foreach (var type in effectTypes)
            {
                if (type == null)
                    continue;

                var attributes = type.GetCustomAttributes<SkillVisualEffectAttribute>().ToArray();
                bool anyMissing = attributes.Any(a => !_effects.ContainsKey(a.SkillId));
                if (!anyMissing)
                    continue;

                try
                {
                    var instance = (ISkillVisualEffect)Activator.CreateInstance(type)!;

                    foreach (var attr in attributes)
                    {
                        if (_effects.TryAdd(attr.SkillId, instance))
                        {
                            registered++;
                            _logger?.LogTrace("Registered skill effect: {SkillId} => {Type}",
                                attr.SkillId, type.Name);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Failed to instantiate skill effect: {Type}", type.Name);
                }
            }

            _logger?.LogInformation("Registered {Count} skill visual effects.", registered);
        }
    }
}
