using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace DummyForge.Systems;

// Client-side playback of the mannequin turn. For one second the doll stays in
// the world while it brightens: a soft yellow-white glow swells over it, warm
// wood dust peels away and sparkles rise, then the server retires the doll and
// the resident appears in its place. It only runs where dust exists (never on
// a dedicated server); the server broadcasts the position so every client sees
// the same transformation.
public sealed class MannequinTransformVisuals : ModSystem
{
    // One second at 60 ticks per second; the server keeps the mannequin alive
    // for exactly this long before the turn completes.
    public const int Duration = 60;
    private static readonly List<Effect> Active = new();
    private static Texture2D _glowTexture;

    private sealed class Effect
    {
        public Vector2 Center;
        public int Ticks;
        public int NextDust;
        public int NextSparkle;
        public bool Chimed;
    }

    // Must run on the main thread: single player calls this straight from the
    // transform, and the TransformEffect packet is handled through
    // Main.QueueMainThreadAction, so the list is never touched off-thread.
    public static void Play(Point16 mannequin)
    {
        if (Main.dedServ)
            return;
        Active.Add(new Effect
        {
            Center = new Vector2(mannequin.X * 16 + 16f, mannequin.Y * 16 + 24f),
            NextSparkle = 6
        });
    }

    public override void OnWorldUnload()
    {
        Active.Clear();
        _glowTexture = null;
    }

    public override void PostUpdateEverything()
    {
        if (Main.dedServ || Active.Count == 0)
            return;
        for (int i = Active.Count - 1; i >= 0; i--)
        {
            Effect effect = Active[i];
            effect.Ticks++;
            float progress = effect.Ticks / (float)Duration;

            if (!effect.Chimed)
            {
                effect.Chimed = true;
                SoundStyle chime = SoundID.Item4;
                chime.Volume = 0.4f;
                chime.PitchVariance = 0.06f;
                SoundEngine.PlaySound(chime, effect.Center);
            }

            // Wood chips peel off the doll and drift up, denser at the start.
            if (effect.Ticks >= effect.NextDust)
            {
                effect.NextDust = effect.Ticks + 3;
                SpawnDust(effect, progress);
            }
            // A few sparkles rise through the whole brightening.
            if (effect.Ticks >= effect.NextSparkle)
            {
                effect.NextSparkle = effect.Ticks + 8;
                SpawnSparkle(effect);
            }

            float glow = (1f - progress) * 0.9f;
            Lighting.AddLight(effect.Center, new Vector3(0.6f * glow, 0.5f * glow, 0.2f * glow));

            if (effect.Ticks >= Duration)
                Active.RemoveAt(i);
        }
    }

    // The brightening itself: an additive radial glow drawn over the mannequin
    // for the whole second, swelling slightly and fading to nothing.
    public override void PostDrawTiles()
    {
        if (Main.dedServ || Active.Count == 0)
            return;
        Texture2D glow = GetGlowTexture();
        Main.spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp,
            DepthStencilState.None, RasterizerState.CullNone, null, Main.GameViewMatrix.TransformationMatrix);
        foreach (Effect effect in Active)
        {
            float progress = effect.Ticks / (float)Duration;
            float alpha = 1f - progress;
            float scale = 1.4f + progress * 0.5f;
            Main.spriteBatch.Draw(glow, effect.Center, null, new Color(255, 235, 170) * alpha,
                0f, new Vector2(glow.Width / 2f, glow.Height / 2f), scale, SpriteEffects.None, 0f);
        }
        Main.spriteBatch.End();
    }

    // A small radial falloff texture built once in code, so no asset file is
    // needed and it survives world reloads by being recreated on demand.
    private static Texture2D GetGlowTexture()
    {
        if (_glowTexture != null)
            return _glowTexture;
        const int size = 64;
        _glowTexture = new Texture2D(Main.graphics.GraphicsDevice, size, size);
        Color[] data = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - size / 2f + 0.5f) / (size / 2f);
                float dy = (y - size / 2f + 0.5f) / (size / 2f);
                float dist = MathF.Sqrt(dx * dx + dy * dy);
                float falloff = MathHelper.Clamp(1f - dist, 0f, 1f);
                data[y * size + x] = Color.White * (falloff * falloff);
            }
        }
        _glowTexture.SetData(data);
        return _glowTexture;
    }

    private static void SpawnDust(Effect effect, float progress)
    {
        Color tint = new(255, 225, 140);
        int count = progress < 0.5f ? 3 : 2;
        for (int i = 0; i < count; i++)
        {
            Vector2 offset = new(Main.rand.Next(-10, 11), Main.rand.Next(-6, 18));
            Vector2 velocity = new(Main.rand.Next(-22, 23) / 100f, Main.rand.Next(-55, -25) / 100f);
            Dust dust = Dust.NewDustPerfect(effect.Center + offset, DustID.PalmWood, velocity, 0, tint, 0.9f);
            dust.noGravity = true;
            dust.fadeIn = 0.25f;
        }
    }

    private static void SpawnSparkle(Effect effect)
    {
        Vector2 offset = new(Main.rand.Next(-9, 10), Main.rand.Next(-18, 6));
        Vector2 velocity = new(Main.rand.Next(-16, 17) / 100f, Main.rand.Next(-42, -12) / 100f);
        Dust dust = Dust.NewDustPerfect(effect.Center + offset, DustID.TreasureSparkle, velocity, 0,
            new Color(255, 216, 130), 0.8f);
        dust.noGravity = true;
        dust.fadeIn = 0.2f;
    }
}