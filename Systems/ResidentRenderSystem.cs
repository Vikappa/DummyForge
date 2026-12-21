using DummyForge.Content.NPCs;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ModLoader;

namespace DummyForge.Systems;

public sealed class ResidentRenderSystem : ModSystem
{
    public override void Load()
    {
        if (!Main.dedServ)
            On_Main.DrawPlayers_BehindNPCs += DrawResidents;
    }

    public override void Unload()
    {
        if (!Main.dedServ)
            On_Main.DrawPlayers_BehindNPCs -= DrawResidents;
    }

    private static void DrawResidents(On_Main.orig_DrawPlayers_BehindNPCs orig, Main self)
    {
        orig(self);
        if (Main.gameMenu || ResidentWorld.Used == 0)
            return;

        // The player renderer issues its own indexed draws and applies armor shaders.
        // It requires the immediate, alpha-blended batch used for players and mannequins.
        // Draw in the native player pass, outside the deferred NPC sprite batch.
        Vector2 screen = Main.Camera.ScaledPosition;
        Vector2 size = Main.Camera.ScaledSize;
        Rectangle visible = new((int)screen.X, (int)screen.Y, (int)size.X, (int)size.Y);
        visible.Inflate(128, 128);
        SpriteBatch batch = Main.Camera.SpriteBatch;
        batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, Main.Camera.Sampler,
            DepthStencilState.None, Main.Camera.Rasterizer, null, Main.Camera.GameViewMatrix.TransformationMatrix);
        try
        {
            foreach (NPC npc in Main.ActiveNPCs)
            {
                if (npc.ModNPC is not ResidentNPC resident || !visible.Intersects(npc.Hitbox))
                    continue;
                Point tile = npc.Center.ToTileCoordinates();
                Color light = Lighting.GetColor(tile.X, tile.Y);
                resident.DrawResident(batch, Main.screenPosition, light);
            }
        }
        finally
        {
            batch.End();
        }
    }
}
