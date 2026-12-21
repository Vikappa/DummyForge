using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace DummyForge.Systems;

internal static class HousingSearch
{
    // Search near the forge before making a single pass over the rest of the world.
    // Every suitable house contains a chair-type tile, so only check rooms containing one.
    public static bool TryFind(Point origin, int npcType, out Point home)
    {
        HashSet<int> chairs = new(TileID.Sets.RoomNeeds.CountsAsChair);
        HashSet<Point> tested = new();
        const int radius = 150;
        Rectangle nearby = new(
            Math.Max(10, origin.X - radius), Math.Max(10, origin.Y - radius), 0, 0);
        nearby.Width = Math.Min(Main.maxTilesX - 10, origin.X + radius + 1) - nearby.X;
        nearby.Height = Math.Min(Main.maxTilesY - 10, origin.Y + radius + 1) - nearby.Y;
        Rectangle world = new(10, 10, Main.maxTilesX - 20, Main.maxTilesY - 20);

        return Search(nearby, Rectangle.Empty, chairs, tested, npcType, out home) ||
            Search(world, nearby, chairs, tested, npcType, out home);
    }

    private static bool Search(Rectangle area, Rectangle skip, HashSet<int> chairs,
        HashSet<Point> tested, int npcType, out Point home)
    {
        for (int x = area.Left; x < area.Right; x++)
        for (int y = area.Top; y < area.Bottom; y++)
        {
            if (skip.Contains(x, y))
                continue;
            Tile tile = Main.tile[x, y];
            if (!tile.HasUnactuatedTile || !chairs.Contains(tile.TileType))
                continue;
            if (tested.Contains(new Point(x, y)))
                continue;

            // Vanilla chairs are non-solid. Also allow adjacent interiors for modded solid seats.
            if (TryRoom(x, y, tested, npcType, out home) ||
                TryRoom(x, y - 1, tested, npcType, out home) ||
                TryRoom(x - 1, y, tested, npcType, out home) ||
                TryRoom(x + 1, y, tested, npcType, out home))
                return true;
        }
        home = Point.Zero;
        return false;
    }

    private static bool TryRoom(int x, int y, HashSet<Point> tested, int npcType, out Point home)
    {
        home = Point.Zero;
        if (!tested.Add(new Point(x, y)) || !WorldGen.StartRoomCheck(x, y))
            return false;

        for (int i = 0; i < WorldGen.numRoomTiles; i++)
            tested.Add(new Point(WorldGen.roomX[i], WorldGen.roomY[i]));

        if (!WorldGen.RoomNeeds(npcType) ||
            WorldGen.houseTile[TileID.StinkbugHousingBlocker] ||
            WorldGen.houseTile[TileID.StinkbugHousingBlockerEcho] ||
            !WorldGen.CheckSpecialTownNPCSpawningConditions(npcType))
            return false;

        WorldGen.ScoreRoom(-1, npcType);
        if (WorldGen.hiScore <= 0)
            return false;

        // The vanilla scoring method checks active NPCs. Also respect saved housing
        // reservations for residents that are temporarily absent or awaiting respawn.
        for (int type = 0; type < NPCLoader.NPCCount; type++)
        {
            if (type == npcType || !WorldGen.TownManager.HasRoom(type, out Point reserved))
                continue;
            for (int i = 0; i < WorldGen.numRoomTiles; i++)
            {
                if (WorldGen.roomX[i] == reserved.X && WorldGen.roomY[i] == reserved.Y)
                    return false;
            }
        }

        home = new Point(WorldGen.bestX, WorldGen.bestY);
        return true;
    }
}
