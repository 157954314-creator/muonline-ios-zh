using System;
using System.Threading.Tasks;
using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Graphics;
using Client.Main.Models;
using Client.Main.Objects.Player;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Objects.Effects
{
    /// <summary>
    /// Mobile Plan B visual for the Skeleton Transformation Ring (13:122):
    /// surrounds the transformed spectral Skeleton Warrior (both local PlayerObject and remote
    /// SkeletonTransformation) with a vivid ghostly-cyan and dark-violet soul-flame ring,
    /// rising spiral wisps, and upper-torso spectral embers.
    /// </summary>
    public sealed class SkeletonSoulAuraEffect : ItemEffect
    {
        private const string GlowTexturePath = "Effect/flare01.jpg";
        private const int RingEmberCount = 14;
        private const int WispCount = 18;
        private const int CrestEmberCount = 4;
        private const int TotalQuads = RingEmberCount + WispCount + CrestEmberCount;

        private static readonly short[] QuadIndices = QuadIndexCache.Get(TotalQuads);
        private static BasicEffect s_effect;
        private static Texture2D s_fallbackGlow;

        private VertexPositionColorTexture[] _vertices;
        private Texture2D _glowTexture;
        private Task _texturePrepTask;
        private volatile bool _texturePrepared;
        private bool _active;
        private float _time;

        public bool IsActive
        {
            get => _active;
            set
            {
                if (_active == value)
                    return;
                _active = value;
                if (value)
                {
                    _vertices ??= new VertexPositionColorTexture[TotalQuads * 4];
                    _texturePrepTask ??= PrepareTextureAsync();
                }
            }
        }

        private async Task PrepareTextureAsync()
        {
            try
            {
                await TextureLoader.Instance.Prepare(GlowTexturePath).ConfigureAwait(false);
                _texturePrepared = true;
            }
            catch
            {
                // Fallback radial glow texture will be created on the render thread if needed.
            }
        }

        internal override void TickEffect(GameTime gameTime)
        {
            if (IsDisposed || !_active)
                return;

            float dt = MathHelper.Clamp((float)gameTime.ElapsedGameTime.TotalSeconds, 0f, 0.05f);
            _time += dt;
        }

        internal override void RenderEffect()
        {
            if (IsDisposed || !_active || _vertices == null)
                return;

            if (Owner is not WalkerObject walker || walker.Hidden || walker.Status != GameControlStatus.Ready)
                return;

            if (walker is PlayerObject player && player.IsCloaked)
                return;

            var gd = GraphicsDevice;
            var cam = Camera.Instance;
            if (gd == null || cam == null)
                return;

            float parentAlpha = MathHelper.Clamp(walker.TotalAlpha, 0f, 1f);
            if (parentAlpha <= 0.05f)
                return;

            // Resolve GPU Texture2D on the graphics/render thread (Android GL requires main thread).
            if (_texturePrepared && (_glowTexture == null || _glowTexture.IsDisposed))
            {
                _glowTexture = TextureLoader.Instance.GetTexture2D(GlowTexturePath);
            }

            Texture2D tex = (_glowTexture != null && !_glowTexture.IsDisposed)
                ? _glowTexture
                : EnsureFallbackTexture(gd);
            if (tex == null || tex.IsDisposed)
                return;

            Vector3 origin = walker.WorldPosition.Translation;
            float scale = MathHelper.Clamp(walker.TotalScale, 0.7f, 1.35f);
            Vector3 right = cam.Right;
            Vector3 up = cam.Up;

            int quad = 0;

            // 1. Orbiting ghostly soul-flame ground rune ring around feet
            float ringBaseRadius = 48f * scale;
            float ringAngleBase = _time * 1.45f;
            for (int i = 0; i < RingEmberCount; i++)
            {
                float frac = (float)i / RingEmberCount;
                float angle = ringAngleBase + frac * MathHelper.TwoPi;
                float pulse = 0.80f + 0.20f * MathF.Sin(_time * 4.4f + i * 1.1f);
                float radius = ringBaseRadius + MathF.Sin(_time * 2.6f + i * 0.9f) * 4f * scale;
                float height = (12f + 5f * MathF.Sin(_time * 3.5f + i * 1.7f)) * scale;

                Vector3 pos = origin + new Vector3(
                    MathF.Cos(angle) * radius,
                    MathF.Sin(angle) * radius,
                    height);

                bool cyanTone = (i & 1) == 0;
                Vector3 rgb = cyanTone
                    ? new Vector3(0.28f, 0.90f, 1.00f)
                    : new Vector3(0.72f, 0.30f, 1.00f);

                float halfSize = (22f + 5f * pulse) * scale;
                WriteQuad(quad++, pos, right * halfSize, up * halfSize, ToColor(rgb * (0.92f * pulse * parentAlpha)));
            }

            // 2. Spiraling rising ghostly soul-flame wisps (feet -> shoulders/head)
            for (int i = 0; i < WispCount; i++)
            {
                float phaseOffset = (float)i / WispCount;
                float life = (_time * 0.45f + phaseOffset) % 1f;
                float fadeIn = MathHelper.Clamp(life / 0.16f, 0f, 1f);
                float fadeOut = MathHelper.Clamp((1f - life) / 0.28f, 0f, 1f);
                float alphaEnv = fadeIn * fadeOut;
                if (alphaEnv <= 0.01f)
                {
                    WriteQuad(quad++, origin, Vector3.Zero, Vector3.Zero, Color.Transparent);
                    continue;
                }

                float spiralDir = (i & 1) == 0 ? 1f : -1f;
                float angle = phaseOffset * MathHelper.TwoPi + spiralDir * (life * MathHelper.TwoPi * 0.90f + _time * 0.72f);
                float radius = MathHelper.Lerp(46f, 28f, life) * scale + MathF.Sin(life * 9f + i) * 4.5f * scale;
                float height = MathHelper.Lerp(14f, 154f, life) * scale;

                Vector3 pos = origin + new Vector3(
                    MathF.Cos(angle) * radius,
                    MathF.Sin(angle) * radius,
                    height);

                Vector3 violet = new(0.68f, 0.26f, 1.00f);
                Vector3 cyan = new(0.26f, 0.94f, 1.00f);
                Vector3 rgb = Vector3.Lerp(violet, cyan, MathHelper.Clamp(life * 1.15f, 0f, 1f));

                float halfSize = MathHelper.Lerp(21f, 13f, life) * scale;
                WriteQuad(quad++, pos, right * halfSize, up * halfSize, ToColor(rgb * (0.95f * alphaEnv * parentAlpha)));
            }

            // 3. Orbiting upper-torso/shoulder spectral soul embers to frame the skeleton silhouette
            for (int i = 0; i < CrestEmberCount; i++)
            {
                float angle = -_time * 1.85f + i * (MathHelper.TwoPi / CrestEmberCount);
                float pulse = 0.76f + 0.24f * MathF.Sin(_time * 5.0f + i * 1.6f);
                float radius = 26f * scale;
                float height = (118f + 16f * MathF.Sin(_time * 2.8f + i * 1.9f)) * scale;

                Vector3 pos = origin + new Vector3(
                    MathF.Cos(angle) * radius,
                    MathF.Sin(angle) * radius,
                    height);

                Vector3 rgb = new(0.32f, 0.95f, 1.00f);
                float halfSize = (18f + 4f * pulse) * scale;
                WriteQuad(quad++, pos, right * halfSize, up * halfSize, ToColor(rgb * (0.85f * pulse * parentAlpha)));
            }

            BlendState prevBlend = gd.BlendState;
            DepthStencilState prevDepth = gd.DepthStencilState;
            RasterizerState prevRaster = gd.RasterizerState;
            SamplerState prevSampler = gd.SamplerStates[0];
            try
            {
                s_effect ??= new BasicEffect(gd)
                {
                    VertexColorEnabled = true,
                    TextureEnabled = true,
                    LightingEnabled = false,
                    World = Matrix.Identity,
                };
                s_effect.View = cam.View;
                s_effect.Projection = cam.Projection;
                s_effect.Texture = tex;

                gd.BlendState = Blendings.OneOneAdditive;
                gd.DepthStencilState = DepthStencilState.DepthRead;
                gd.RasterizerState = RasterizerState.CullNone;
                gd.SamplerStates[0] = SamplerState.LinearClamp;

                s_effect.CurrentTechnique.Passes[0].Apply();
                gd.DrawUserIndexedPrimitives(
                    PrimitiveType.TriangleList,
                    _vertices,
                    0,
                    quad * 4,
                    QuadIndices,
                    0,
                    quad * 2);
            }
            finally
            {
                gd.BlendState = prevBlend;
                gd.DepthStencilState = prevDepth;
                gd.RasterizerState = prevRaster;
                gd.SamplerStates[0] = prevSampler;
            }
        }

        private void WriteQuad(int quadIndex, Vector3 center, Vector3 rightOffset, Vector3 upOffset, Color color)
        {
            int v = quadIndex * 4;
            _vertices[v] = new VertexPositionColorTexture(center - rightOffset + upOffset, color, new Vector2(0f, 0f));
            _vertices[v + 1] = new VertexPositionColorTexture(center + rightOffset + upOffset, color, new Vector2(1f, 0f));
            _vertices[v + 2] = new VertexPositionColorTexture(center + rightOffset - upOffset, color, new Vector2(1f, 1f));
            _vertices[v + 3] = new VertexPositionColorTexture(center - rightOffset - upOffset, color, new Vector2(0f, 1f));
        }

        private static Color ToColor(Vector3 rgb)
        {
            byte r = (byte)Math.Clamp((int)(rgb.X * 255f), 0, 255);
            byte g = (byte)Math.Clamp((int)(rgb.Y * 255f), 0, 255);
            byte b = (byte)Math.Clamp((int)(rgb.Z * 255f), 0, 255);
            return new Color(r, g, b, (byte)255);
        }

        private static Texture2D EnsureFallbackTexture(GraphicsDevice gd)
        {
            if (s_fallbackGlow != null && !s_fallbackGlow.IsDisposed)
                return s_fallbackGlow;

            const int size = 64;
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float d = MathF.Sqrt(dx * dx + dy * dy);
                    float v = MathF.Pow(Math.Clamp(1f - d, 0f, 1f), 2.2f);
                    byte c = (byte)(v * 255f);
                    pixels[y * size + x] = new Color(c, c, c, c);
                }
            }

            s_fallbackGlow = new Texture2D(gd, size, size);
            s_fallbackGlow.SetData(pixels);
            return s_fallbackGlow;
        }
    }
}
