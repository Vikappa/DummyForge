using System;
using System.Reflection;
using DummyForge.Systems;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Graphics.Light;

namespace DummyForge.UI;

// Draws a resident's player-doll appearance inside the bestiary UI. The player
// renderer bakes every layer position against Main.screenPosition, so passing
// the desired UI-space anchor plus the current screen position lands the doll
// correctly in the UI-scaled batch the bestiary pages draw with.
internal static class ResidentDollRenderer
{
    private static readonly System.Collections.Generic.Dictionary<int, (ResidentProfile Profile, Player Doll)> _cache = new();

    // Per-slot walk-cycle phase. The grid icon and the detail portrait share
    // the same cached doll, and the icon's idle update resets the doll's
    // internal leg counter every frame, so the vanilla cycle can never
    // accumulate in the bestiary. This phase is advanced once per walking
    // draw and is immune to those resets.
    private static readonly System.Collections.Generic.Dictionary<int, double> _walkPhase = new();

    // The player renderer tints every layer with the world light sampled at
    // the draw position (Lighting.GetColorClamped). In UI space that sample
    // is a random world tile, often dark, which made the doll look dim and
    // muddy next to the vanilla NPC icons. Swapping the lighting engine for
    // a white one for the duration of the draw keeps the doll at full color;
    // the real engine is restored right after, so nothing else is affected.
    private static readonly FieldInfo _engineField = typeof(Lighting).GetField("_activeEngine",
        BindingFlags.NonPublic | BindingFlags.Static);
    private static readonly ILightingEngine _whiteLight = new WhiteLightEngine();

    // The doll of the given resident slot, rebuilt when the profile changes.
    public static Player Get(int slot)
    {
        ResidentProfile profile = ResidentWorld.Get(slot);
        if (profile == null)
            return null;
        if (!_cache.TryGetValue(slot, out (ResidentProfile Profile, Player Doll) entry) || entry.Profile != profile)
        {
            Player doll = new() { isDisplayDollOrInanimate = true };
            profile.ApplyAppearance(doll);
            entry = (profile, doll);
            _cache[slot] = entry;
        }
        return entry.Doll;
    }

    // Draws the doll bottom-centered at the given UI-space point, scaled to
    // fit. When walking, the legs cycle through the vanilla walk frames while
    // the doll stays in place; the caller passes the anchor and the facing
    // direction.
    public static void Draw(int slot, Vector2 bottomCenter, float scale, bool walk, int direction = 1)
    {
        Player doll = Get(slot);
        if (doll == null)
            return;
        doll.direction = direction;
        using (new Main.CurrentPlayerOverride(doll))
        {
            // PlayerFrame returns early while the game is paused (opening the
            // bestiary pauses single-player), which skipped the frame logic
            // entirely. Run the update unpaused and restore the flag right
            // after, so nothing else in the frame is affected.
            bool paused = Main.gamePaused;
            Main.gamePaused = false;
            try
            {
                doll.ResetEffects();
                doll.ResetVisibleAccessories();
                doll.UpdateDyes();
                doll.DisplayDollUpdate();
                // Set the march velocity right before the frame update so the
                // internal leg logic sees it regardless of earlier resets.
                doll.velocity = walk ? new Vector2(2f * direction, 0f) : Vector2.Zero;
                doll.PlayerFrame();
                if (walk)
                {
                    // Drive the vanilla walk cycle from our own phase: one leg
                    // row per 8 counter units at |velocity.X| * 1.3 per frame,
                    // rows 7-19 wrapping, torso mirroring the legs like the
                    // game does. The doll's internal counter cannot be used
                    // here: the grid icon shares this doll and its idle update
                    // resets the counter every frame, which froze the legs on
                    // a single row while the doll slid across the scene.
                    _walkPhase.TryGetValue(slot, out double phase);
                    phase += Math.Abs(doll.velocity.X) * 1.3;
                    if (phase >= 104.0)
                        phase -= 104.0;
                    _walkPhase[slot] = phase;
                    doll.legFrame.Y = (7 + (int)(_walkPhase[slot] / 8.0) % 13) * doll.legFrame.Height;
                    doll.bodyFrame.Y = doll.legFrame.Y;
                }
                else
                {
                    // Standing pose: rows 0 for legs and torso, in case the
                    // shared doll was left mid-stride by the portrait.
                    doll.legFrameCounter = 0.0;
                    doll.legFrame.Y = 0;
                    doll.bodyFrame.Y = 0;
                }
            }
            finally
            {
                Main.gamePaused = paused;
            }
            Vector2 anchor = new(bottomCenter.X - doll.width / 2f, bottomCenter.Y - doll.height - 4f);
            ILightingEngine real = _engineField?.GetValue(null) as ILightingEngine;
            _engineField?.SetValue(null, _whiteLight);
            try
            {
                Main.PlayerRenderer.DrawPlayer(Main.Camera, doll, anchor + Main.screenPosition,
                    0f, doll.fullRotationOrigin, 0f, scale);
            }
            finally
            {
                _engineField?.SetValue(null, real);
            }
        }
    }

    private sealed class WhiteLightEngine : ILightingEngine
    {
        public void Rebuild()
        {
        }

        public void AddLight(int x, int y, Vector3 color)
        {
        }

        public void ProcessArea(Rectangle area)
        {
        }

        public Vector3 GetColor(int x, int y) => Vector3.One;

        public void Clear()
        {
        }
    }
}