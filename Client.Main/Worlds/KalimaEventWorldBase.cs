using Client.Main.Controls;
using Client.Main.Controllers;
using Client.Main.Core.Utilities;
using Client.Main.Objects.Worlds.Kalima;
using Microsoft.Xna.Framework;
using System.Threading.Tasks;

namespace Client.Main.Worlds
{
    /// <summary>
    /// Base for all Kalima levels (WD_24HELLAS..HELLAS_7): registers the GMHellas
    /// water-shell object behaviours and the ambient Bahamut boid manager.
    /// </summary>
    public abstract class KalimaEventWorldBase : S6EventWorldBase
    {
        // Gameplay colour grade / atmosphere (World Glow, height fog).
        private protected override void ConfigureWorldGlow(Client.Main.Graphics.SceneBloom glow)
        {
            glow.Tint = new Microsoft.Xna.Framework.Vector3(0.850f, 1.000f, 0.950f);
            glow.Saturation = 0.95f;
            glow.Contrast = 1.06f;
            glow.Lift = new Microsoft.Xna.Framework.Vector3(0.000f, 0.010f, 0.010f);
            glow.Vignette = 0.3f;
        }

        public override Client.Main.Graphics.HeightFogPreset HeightFog { get; } =
            new(new Microsoft.Xna.Framework.Vector3(0.120f, 0.180f, 0.180f), 0.45f);

        private KalimaAmbientManager _ambientManager;
        private static double _lastAmbientSoundMs;
        private static double _lastStoneSoundMs;

        protected KalimaEventWorldBase(short worldIndex, string name)
            : base(worldIndex, name)
        {
            // World25/TileWater01.OZJ is a leftover bright yellow sand-ripple texture (SourceMain
            // renders Kalima's tex-5 basin via CSWaterTerrain instead). Use the seamless dark-teal
            // terrain water tile so Kalima's flooded basin renders as deep underwater temple water.
            Terrain.TextureMappingFiles[5] = "World1/TileWater01.OZJ";

            // World25/TerrainLight.OZB already averages ~(188,190,191) with cyan temple highlights;
            // disable the extra +0.25 (+64) white ambient wash so terrain tones stay crisp and deep.
            Terrain.AmbientLight = 0f;
        }

        public override Task Load()
        {
            _ambientManager = new KalimaAmbientManager(this);
            return base.Load();
        }

        public override void AfterLoad()
        {
            // SourceMain (InHellas / WD_24HELLAS): TerrainGrassEnable=false.
            // World25/TileGrass01.OZJ (Layer1=0) is underwater stone brickwork, not grass;
            // disable grass sprites so leftover World25/TileGrass01.OZT never covers the temple floor.
            Terrain.ConfigureGrass(0f, 255);
            Terrain.WaterSpeed = 0.05f;
            Terrain.DistortionAmplitude = 0.20f;
            Terrain.DistortionFrequency = 1.0f;
            base.AfterLoad();
        }

        public override void Update(GameTime time)
        {
            base.Update(time);
            _ambientManager?.Update(time);

            // GMHellas.cpp MoveHellasObjectSetting uses a shared four-second timer.
            double nowMs = time.TotalGameTime.TotalMilliseconds;
            if (Status == Models.GameControlStatus.Ready && Visible && nowMs - _lastAmbientSoundMs > 4000.0)
            {
                _lastAmbientSoundMs = nowMs;
                SoundController.Instance.PlayBuffer(MuGame.Random.Next(2) == 0
                    ? "Sound/aKalima01.wav"
                    : "Sound/aKalima02.wav");
            }

            if (Status == Models.GameControlStatus.Ready && Visible && nowMs - _lastStoneSoundMs > 20000.0)
            {
                _lastStoneSoundMs = nowMs;
                SoundController.Instance.PlayBuffer("Sound/aKalimaStone.wav");
            }
        }

        public override Color SceneClearColor => new(30, 40, 40);

        // SourceMain: WD_24HELLAS.. clear color (30/256, 40/256, 40/256)
        public override void Draw(GameTime time)
        {
            GraphicsDevice.Clear(new Color(30, 40, 40));
            base.Draw(time);
        }

        protected override void CreateMapTileObjects()
        {
            var kalimaDefault = typeof(KalimaObject);
            for (int i = 0; i < MapTileObjects.Length; i++)
                MapTileObjects[i] = kalimaDefault;
        }

        public override void Dispose()
        {
            _ambientManager?.Clear();
            _ambientManager = null;
            base.Dispose();
        }
    }
}
