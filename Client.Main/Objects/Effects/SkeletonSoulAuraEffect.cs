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
    /// Mobile Plan A visual for the Skeleton Transformation Ring (13:122):
    /// preserves the player's equipped armor and wings while surrounding them with a
    /// dark-violet and ghostly cyan soul-flame ground ring and rising spiral wisps.
    /// </summary>
    public sealed class SkeletonSoulAuraEffect : ItemEffect
    {
        private const string GlowTexturePath = "Effect/flare01.jpg";
        private const int RingEmberCount = 12;
        private const int WispCount = 16;
        private const int TotalQuads = RingEmberCount + WispCount;

        private static readonly short[] QuadIndices = QuadIndexCache.Get(TotalQuads);
        private static BasicEffect s_effect;
        private static Texture2D s_fallbackGlow;

        private VertexPositionColorTexture[] _vertices;
        private Texture2D _glowTexture;
        private Task _texturePrepTask;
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
                if (!IsDisposed)
                {
                    _glowTexture = TextureLoader.Instance.GetTexture2D(GlowTexturePath);
                }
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

            if (Owner is not PlayerObject player || player.Hidden || player.Status != GameControlStatus.Ready)
                return;

            if (player.IsCloaked)
                return;

            var gd = GraphicsDevice;
            var cam = Camera.Instance;
            if (gd == null || cam == null)
                return;

            float parentAlpha = MathHelper.Clamp(player.TotalAlpha, 0f, 1f);
            if (parentAlpha <= 0.05f)
                return;

            Texture2D tex = (_glowTexture != null && !_glowTexture.IsDisposed)
                ? _glowTexture
                : EnsureFallbackTexture(gd);
            if (tex == null || tex.IsDisposed)
                return;

            Vector3 origin = player.WorldPosition.Translation;
            float scale = MathHelper.Clamp(player.TotalScale, 0.7f, 1.35f);
            Vector3 right = cam.Right;
            Vector3 up = cam.Up;

            int quad = 0;

            // 1. Orbiting arcane soul-flame ground ring around feet
            float ringBaseRadius = 46f * scale;
            float ringAngleBase = _time * 1.35f;
            for (int i = 0; i < RingEmberCount; i++)
            {
                float frac = (float)i / RingEmberCount;
                float angle = ringAngleBase + frac * MathHelper.TwoPi;
                float pulse = 0.78f + 0.22f * MathF.Sin(_time * 4.2f + i * 1.1f);
                float radius = ringBaseRadius + MathF.Sin(_time * 2.5f + i * 0.9f) * 3.5f * scale;
                float height = (10f + 4.5f * MathF.Sin(_time * 3.4f + i * 1.7f)) * scale;

                Vector3 pos = origin + new Vector3(
                    MathF.Cos(angle) * radius,
                    MathF.Sin(angle) * radius,
                    height);

                bool cyanTone = (i & 1) == 0;
                Vector3 rgb = cyanTone
                    ? new Vector3(0.26f, 0.84f, 1.00f)
                    : new Vector3(0.66f, 0.26f, 1.00f);

                float halfSize = (18f + 4f * pulse) * scale;
                WriteQuad(quad++, pos, right * halfSize, up * halfSize, ToColor(rgb * (0.72f * pulse * parentAlpha)));
            }

            // 2. Spiraling rising ghostly soul-flame wisps (feet -> shoulders)
            for (int i = 0; i < WispCount; i++)
            {
                float phaseOffset = (float)i / WispCount;
                float life = (_time * 0.42f + phaseOffset) % 1f;
                float fadeIn = MathHelper.Clamp(life / 0.18f, 0f, 1f);
                float fadeOut = MathHelper.Clamp((1f - life) / 0.30f, 0f, 1f);
                float alphaEnv = fadeIn * fadeOut;
                if (alphaEnv <= 0.01f)
                {
                    WriteQuad(quad++, origin, Vector3.Zero, Vector3.Zero, Color.Transparent);
                    continue;
                }

                float spiralDir = (i & 1) == 0 ? 1f : -1f;
                float angle = phaseOffset * MathHelper.TwoPi + spiralDir * (life * MathHelper.TwoPi * 0.85f + _time * 0.65f);
                float radius = MathHelper.Lerp(44f, 30f, life) * scale + MathF.Sin(life * 9f + i) * 4f * scale;
                float height = MathHelper.Lerp(14f, 146f, life) * scale;

                Vector3 pos = origin + new Vector3(
                    MathF.Cos(angle) * radius,
                    MathF.Sin(angle) * radius,
                    height);

                // Shift from arcane violet near feet toward spectral blue-cyan near shoulders
                Vector3 violet = new(0.62f, 0.22f, 1.00f);
                Vector3 cyan = new(0.24f, 0.88f, 1.00f);
                Vector3 rgb = Vector3.Lerp(violet, cyan, MathHelper.Clamp(life * 1.15f, 0f, 1f));

                float halfSize = MathHelper.Lerp(17f, 11f, life) * scale;
                WriteQuad(quad++, pos, right * halfSize, up * halfSize, ToColor(rgb * (0.78f * alphaEnv * parentAlpha)));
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

                gd.BlendState = BlendState.Additive;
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
