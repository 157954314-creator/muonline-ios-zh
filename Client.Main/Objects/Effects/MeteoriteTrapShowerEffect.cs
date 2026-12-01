#nullable enable
using System;
using System.Threading.Tasks;
using Client.Data.ATT;
using Client.Main.Controllers;
using Client.Main.Controls;
using Client.Main.Graphics;
using Client.Main.Models;
using Client.Main.Objects.Effects.Joints;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Objects.Effects
{
    /// <summary>
    /// Authentic Season 6 multi-meteorite trap rain (SourceMain5.2 ZzzCharacter.cpp:2028-2035 &amp; ZzzEffect.cpp:2547-2557):
    /// MONSTER_METEORITE_TRAP spawns MODEL_FIRE sub 0 every 25 Hz tick during AttackTime across a 1024x1024
    /// (+/-512 world units = 10x10 tiles) zone around the trap, bursting into stones and explosions on impact.
    /// Batched into a single EffectObject for zero per-meteor WorldObject churn.
    /// </summary>
    internal sealed class MeteoriteTrapShowerEffect : SourceSkillEffectBase
    {
        private const string FireModelPath = "Skill/Fire01.bmd";              // MODEL_FIRE
        private const string FireTexturePath = "Effect/Fire01.jpg";           // BITMAP_FIRE (4x1)
        private const string ExplosionTexturePath = "Effect/Explotion01.jpg"; // BITMAP_EXPLOTION (4x4)
        private const string MeteorSoundPath = "Sound/eMeteorite.wav";        // SOUND_METEORITE01
        private const string ExplosionSoundPath = "Sound/eExplosion.wav";     // SOUND_EXPLOTION01
        private static readonly string[] StonePaths = { "Skill/Stone01.bmd", "Skill/Stone02.bmd" };
        private static readonly Vector3 FireLightColor = new(1f, 0.45f, 0.15f);

        private const int MaxMeteors = 16;
        private const int MaxExplosions = 16;
        private const int MaxStones = 56;
        private const int MaxFires = 192;
        private const float ModelVelocity = 0.3f;
        private const float SpawnIntervalTicks = 1.15f; // ~1 meteor per 25 Hz tick

        private struct MeteorBall
        {
            public bool Live;
            public Vector3 Position;
            public Vector3 Angle;
            public Vector3 Step;
            public float Scale;
            public float LifeTime;
            public float Frame;
            public float BlendMeshLight;
        }

        private struct Explosion
        {
            public bool Live;
            public Vector3 Position;
            public float LifeTime;
        }

        private struct Stone
        {
            public bool Live;
            public int Model;
            public Vector3 Position;
            public Vector3 Angle;
            public Vector3 Direction;
            public float Scale;
            public float Gravity;
            public float LifeTime;
        }

        private struct FireParticle
        {
            public bool Live;
            public int SubType;
            public Vector3 Position;
            public Vector3 Angle;
            public Vector3 Velocity;
            public Vector3 Light;
            public float Scale;
            public float Gravity;
            public float Rotation;
            public float LifeTime;
        }

        private readonly Vector3 _trapCenter;
        private readonly Vector3? _primaryTarget;
        private readonly int _totalMeteorsToSpawn;
        private int _spawnedMeteors;
        private float _spawnTickCooldown;

        private readonly MeteorBall[] _meteors = new MeteorBall[MaxMeteors];
        private readonly Explosion[] _explosions = new Explosion[MaxExplosions];
        private readonly Stone[] _stones = new Stone[MaxStones];
        private readonly FireParticle[] _fires = new FireParticle[MaxFires];
        private readonly SourceModelRenderer?[] _stoneRenderers = new SourceModelRenderer?[2];
        private SourceModelRenderer? _fireModel;
        private Texture2D? _fireTexture;
        private Texture2D? _explosionTexture;

        private float _stoneFrame;
        private float _lightTime;
        private Vector3 _lastImpactPos;
        private float _impactFlashAge = 99f;
        private double _lastMeteorSoundSec = -10.0;
        private double _lastExplosionSoundSec = -10.0;

        public MeteoriteTrapShowerEffect(
            WalkerObject trapCaster,
            Vector3 trapCenter,
            int meteorCount = 12,
            Vector3? primaryTarget = null)
            : base(trapCaster, triggerFrame: 0f, triggerTimeoutSeconds: 0f, maxQuads: 256)
        {
            _trapCenter = trapCenter;
            _primaryTarget = primaryTarget;
            _totalMeteorsToSpawn = Math.Clamp(meteorCount, 1, MaxMeteors);
            ReleaseImmediately();
            Position = trapCenter;
            BoundingBoxLocal = new BoundingBox(
                new Vector3(-900f, -900f, -250f),
                new Vector3(900f, 900f, 900f));
        }

        protected override async Task LoadEffectContent()
        {
            _fireTexture = await LoadTexture(FireTexturePath);
            _explosionTexture = await LoadTexture(ExplosionTexturePath);
            _fireModel = await LoadModel(FireModelPath, 1);
            if (_fireModel != null)
            {
                _fireModel.AnimationSpeed = 0f;
                _fireModel.UseNormalBlend();
            }

            for (int i = 0; i < 2; i++)
            {
                var stone = await LoadModel(StonePaths[i], -1);
                if (stone == null)
                    continue;
                stone.AnimationSpeed = 0f;
                stone.UseNormalBlend();
                _stoneRenderers[i] = stone;
            }
        }

        protected override void OnStart()
        {
            _spawnedMeteors = 0;
            _spawnTickCooldown = 0f;
            SpawnNextMeteor();
        }

        private Vector3 PickLandingPoint(int index)
        {
            if (index == 0 && _primaryTarget.HasValue)
            {
                Vector3 t = _primaryTarget.Value;
                float ground = TerrainHeight(t);
                return new Vector3(t.X, t.Y, ground);
            }

            var terrain = World?.Terrain;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                // Exact SourceMain5.2 range: rand() % 1024 - 512 around o->Position
                float x = _trapCenter.X + (MuGame.Random.Next(1024) - 512f);
                float y = _trapCenter.Y + (MuGame.Random.Next(1024) - 512f);
                if (terrain != null)
                {
                    int tx = Math.Clamp((int)(x / Constants.TERRAIN_SCALE), 0, Constants.TERRAIN_SIZE - 1);
                    int ty = Math.Clamp((int)(y / Constants.TERRAIN_SCALE), 0, Constants.TERRAIN_SIZE - 1);
                    TWFlags flags = terrain.RequestTerrainFlag(tx, ty);
                    if ((flags & (TWFlags.NoGround | TWFlags.NoMove)) != 0 && attempt < 3)
                        continue;

                    return new Vector3(x, y, terrain.RequestTerrainHeight(x, y));
                }

                return new Vector3(x, y, _trapCenter.Z);
            }

            return _trapCenter;
        }

        private void SpawnNextMeteor()
        {
            if (_spawnedMeteors >= _totalMeteorsToSpawn)
                return;

            for (int i = 0; i < _meteors.Length; i++)
            {
                ref MeteorBall m = ref _meteors[i];
                if (m.Live)
                    continue;

                Vector3 landing = PickLandingPoint(_spawnedMeteors);
                Vector3 angle = new(0f, 20f, 0f);
                m.Live = true;
                m.Angle = angle;
                m.Step = SourceJointMath.Rotate(new Vector3(0f, 0f, -46f), angle);
                m.Position = landing + new Vector3(130f + MuGame.Random.Next(32), MuGame.Random.Next(25) - 12f, 420f + MuGame.Random.Next(80));
                m.Scale = (MuGame.Random.Next(8) + 10) * 0.1f;
                m.LifeTime = 40f;
                m.Frame = (float)MuGame.Random.NextDouble() * 4f;
                m.BlendMeshLight = (MuGame.Random.Next(4) + 5) * 0.1f;

                _spawnedMeteors++;
                PlayThrottledSpatialSound(MeteorSoundPath, landing, isExplosion: false);
                return;
            }
        }

        private void PlayThrottledSpatialSound(string path, Vector3 sourcePos, bool isExplosion)
        {
            double now = LastGameTime.TotalGameTime.TotalSeconds;
            ref double lastSec = ref (isExplosion ? ref _lastExplosionSoundSec : ref _lastMeteorSoundSec);
            double minGap = isExplosion ? 0.22 : 0.18;
            if (now - lastSec < minGap)
                return;

            lastSec = now;
            if (World is WalkableWorldControl walkable && walkable.Walker != null)
            {
                SoundController.Instance.PlayCombatSound(path, walkable, sourcePos, walkable.Walker.Position);
            }
        }

        protected override void OnTick(float factor)
        {
            if (_spawnedMeteors < _totalMeteorsToSpawn)
            {
                _spawnTickCooldown -= factor;
                while (_spawnTickCooldown <= 0f && _spawnedMeteors < _totalMeteorsToSpawn)
                {
                    SpawnNextMeteor();
                    _spawnTickCooldown += SpawnIntervalTicks;
                }
            }

            Vector3 activeBallLightPos = Vector3.Zero;
            bool hasActiveBall = false;

            for (int i = 0; i < _meteors.Length; i++)
            {
                ref MeteorBall m = ref _meteors[i];
                if (!m.Live)
                    continue;

                float ground = TerrainHeight(m.Position);
                if (m.Position.Z <= ground)
                {
                    m.Position.Z = ground;
                    m.Live = false;
                    _lastImpactPos = m.Position + new Vector3(0f, 0f, 60f);
                    _impactFlashAge = 0f;

                    for (int s = 0; s < 4; s++)
                        SpawnStone(m.Position, m.Angle);

                    SpawnExplosion(m.Position + new Vector3(0f, 0f, 75f));
                    PlayThrottledSpatialSound(ExplosionSoundPath, m.Position, isExplosion: true);
                    continue;
                }

                float luminosity = (MuGame.Random.Next(4) + 7) * 0.1f;
                if (FpsCheck(1, factor))
                    SpawnFire(5, m.Position, m.Angle, new Vector3(luminosity, luminosity * 0.12f, 0f));

                m.BlendMeshLight = (MuGame.Random.Next(4) + 4) * 0.1f;
                m.Frame += ModelVelocity * factor;
                m.Position += m.Step * factor;
                m.LifeTime -= factor;
                if (m.LifeTime <= 0f)
                {
                    m.Live = false;
                    continue;
                }

                if (!hasActiveBall)
                {
                    hasActiveBall = true;
                    activeBallLightPos = m.Position;
                }
            }

            for (int i = 0; i < _explosions.Length; i++)
            {
                ref Explosion ex = ref _explosions[i];
                if (!ex.Live)
                    continue;

                ex.LifeTime -= factor;
                if (ex.LifeTime <= 0f)
                    ex.Live = false;
            }

            bool anyStone = false;
            for (int i = 0; i < _stones.Length; i++)
            {
                ref Stone s = ref _stones[i];
                if (!s.Live)
                    continue;

                anyStone = true;
                s.Position += s.Direction * factor;
                s.Direction *= 0.9f;
                s.Position.Z += s.Gravity * factor;
                s.Gravity -= 3f * factor;

                float height = TerrainHeight(s.Position);
                if (s.Position.Z < height)
                {
                    s.Position.Z = height;
                    s.Gravity = -s.Gravity * 0.5f;
                    s.LifeTime -= 4f * factor;
                    s.Angle.X -= s.Scale * 128f * factor;
                }
                else
                {
                    s.Angle.X -= s.Scale * 32f * factor;
                }

                if (FpsCheck(12, factor) && FpsCheck(1, factor))
                    SpawnFire(1 + MuGame.Random.Next(3), s.Position, s.Angle, Vector3.One);

                s.LifeTime -= factor;
                if (s.LifeTime <= 0f)
                    s.Live = false;
            }
            if (anyStone)
                _stoneFrame += ModelVelocity * factor;

            MoveFires(factor);
            UpdateLights(factor, hasActiveBall, activeBallLightPos);
        }

        private void UpdateLights(float factor, bool hasActiveBall, Vector3 activeBallPos)
        {
            float dt = factor * 0.04f;
            _lightTime += dt;

            if (hasActiveBall)
            {
                float intensity = 1.15f * EffectLights.Flicker(_lightTime, 1.7f, 0.12f);
                Lights.Set(0, activeBallPos, FireLightColor, 320f, intensity);
            }
            else
            {
                Lights.Hide(0);
            }

            if (_impactFlashAge < 0.55f)
            {
                _impactFlashAge += dt;
                float k = EffectLights.Flash(_impactFlashAge, 0.55f, 1.5f);
                if (k > 0f)
                    Lights.Set(1, _lastImpactPos, FireLightColor, 280f + 180f * k, 2.0f * k);
                else
                    Lights.Hide(1);
            }
            else
            {
                Lights.Hide(1);
            }
        }

        private void SpawnExplosion(Vector3 position)
        {
            for (int i = 0; i < _explosions.Length; i++)
            {
                ref Explosion ex = ref _explosions[i];
                if (ex.Live)
                    continue;

                ex.Live = true;
                ex.Position = position;
                ex.LifeTime = 20f;
                return;
            }
        }

        private void SpawnStone(Vector3 position, Vector3 angle)
        {
            for (int i = 0; i < _stones.Length; i++)
            {
                ref Stone s = ref _stones[i];
                if (s.Live)
                    continue;

                s.Live = true;
                s.Model = MuGame.Random.Next(2);
                s.Position = position;
                s.Angle = angle;
                s.LifeTime = MuGame.Random.Next(14) + 26;
                s.Scale = (MuGame.Random.Next(4) + 7) * 0.1f;
                s.Angle.Z = MuGame.Random.Next(360);
                s.Direction = SourceJointMath.Rotate(new Vector3(0f, (MuGame.Random.Next(220) + 60) * 0.1f, 0f), s.Angle);
                s.Gravity = MuGame.Random.Next(14) + 7;
                return;
            }
        }

        private void SpawnFire(int subType, Vector3 position, Vector3 angle, Vector3 light)
        {
            for (int i = 0; i < _fires.Length; i++)
            {
                ref FireParticle p = ref _fires[i];
                if (p.Live)
                    continue;

                p = default;
                p.Live = true;
                p.SubType = subType;
                p.Position = position;
                p.Angle = angle;
                p.Light = light;
                p.LifeTime = 22f;
                p.Rotation = MuGame.Random.Next(360);
                if (subType == 5)
                {
                    p.Velocity = new Vector3(0f, -(MuGame.Random.Next(16) + 32) * 0.1f, 0f);
                    p.Scale = (MuGame.Random.Next(64) + 120) * 0.01f;
                }
                else
                {
                    p.Velocity = new Vector3(0f, -(MuGame.Random.Next(16) + 24) * 0.1f, 0f);
                    p.Scale = (MuGame.Random.Next(4) + 10) * 0.01f;
                }
                return;
            }
        }

        private void MoveFires(float factor)
        {
            for (int i = 0; i < _fires.Length; i++)
            {
                ref FireParticle p = ref _fires[i];
                if (!p.Live)
                    continue;

                p.LifeTime -= factor;
                if (p.LifeTime <= 0f)
                {
                    p.Live = false;
                    continue;
                }

                p.Position += SourceJointMath.Rotate(p.Velocity, p.Angle) * factor;
                p.Gravity += 0.004f * factor;
                if (p.SubType == 5)
                {
                    p.Scale = MathF.Max(0.02f, p.Scale - 0.04f * factor);
                    p.Rotation += 5f * factor;
                }
                else
                {
                    p.Scale += p.Gravity * factor;
                    p.Velocity *= 0.98f;
                }
                p.Position.Z += p.Gravity * 10f * factor;
            }
        }

        protected override bool HasActiveContent()
        {
            if (_spawnedMeteors < _totalMeteorsToSpawn)
                return true;
            for (int i = 0; i < _meteors.Length; i++) if (_meteors[i].Live) return true;
            for (int i = 0; i < _explosions.Length; i++) if (_explosions[i].Live) return true;
            for (int i = 0; i < _stones.Length; i++) if (_stones[i].Live) return true;
            for (int i = 0; i < _fires.Length; i++) if (_fires[i].Live) return true;
            return false;
        }

        protected override void OnDraw()
        {
            var terrain = World?.Terrain;

            if (_fireModel != null)
            {
                for (int i = 0; i < _meteors.Length; i++)
                {
                    ref MeteorBall m = ref _meteors[i];
                    if (!m.Live)
                        continue;

                    _fireModel.SetAnimationTime(m.Frame);
                    _fireModel.Update(LastGameTime);
                    Vector3 light = terrain?.EvaluateTerrainLight(m.Position.X, m.Position.Y) ?? Vector3.One;
                    Vector3 angle = new(0f, MathHelper.ToRadians(m.Angle.Y), MathHelper.ToRadians(m.Angle.Z));
                    _fireModel.DrawInstance(m.Position, angle, m.Scale, light, MathF.Max(m.BlendMeshLight, 0.003f));
                }
            }

            for (int modelIdx = 0; modelIdx < 2; modelIdx++)
            {
                SourceModelRenderer? renderer = _stoneRenderers[modelIdx];
                if (renderer == null)
                    continue;

                bool updated = false;
                for (int i = 0; i < _stones.Length; i++)
                {
                    ref Stone s = ref _stones[i];
                    if (!s.Live || s.Model != modelIdx)
                        continue;

                    if (!updated)
                    {
                        renderer.SetAnimationTime(_stoneFrame);
                        renderer.Update(LastGameTime);
                        updated = true;
                    }

                    Vector3 light = terrain?.EvaluateTerrainLight(s.Position.X, s.Position.Y) ?? Vector3.One;
                    renderer.DrawInstance(
                        s.Position,
                        new Vector3(MathHelper.ToRadians(s.Angle.X), MathHelper.ToRadians(s.Angle.Y), MathHelper.ToRadians(s.Angle.Z)),
                        s.Scale,
                        light,
                        1f);
                }
            }

            if (_explosionTexture != null &&
                Batch.Begin(_explosionTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int i = 0; i < _explosions.Length; i++)
                {
                    ref Explosion ex = ref _explosions[i];
                    if (!ex.Live)
                        continue;

                    int frame = Math.Clamp((int)((20f - ex.LifeTime) / 2f), 0, 15);
                    Batch.AddSpriteRegion(
                        ex.Position,
                        _explosionTexture.Width,
                        _explosionTexture.Height,
                        Vector3.One,
                        0f,
                        frame % 4 * 0.25f + 0.005f,
                        frame / 4 * 0.25f + 0.005f,
                        0.25f - 0.01f,
                        0.25f - 0.01f);
                }
                Batch.End();
            }

            if (_fireTexture != null &&
                Batch.Begin(_fireTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int i = 0; i < _fires.Length; i++)
                {
                    ref FireParticle p = ref _fires[i];
                    if (!p.Live)
                        continue;

                    int frame = Math.Clamp((int)((21f - p.LifeTime) / 5.5f), 0, 3);
                    float rotation = p.SubType == 5 ? p.Rotation : p.Angle.X;
                    Batch.AddSpriteRegion(
                        p.Position,
                        _fireTexture.Width * p.Scale * 0.25f,
                        _fireTexture.Height * p.Scale,
                        p.Light,
                        rotation,
                        frame * 0.25f,
                        0f,
                        0.25f,
                        1f);
                }
                Batch.End();
            }
        }

        protected override void DisposeEffect()
        {
            _fireModel?.Dispose();
            _stoneRenderers[0]?.Dispose();
            _stoneRenderers[1]?.Dispose();
        }
    }
}
