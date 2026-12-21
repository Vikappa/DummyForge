using DummyForge.Content.Items;
using DummyForge.Systems;
using DummyForge.UI;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.Enums;
using Terraria.GameContent.ObjectInteractions;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ObjectData;

namespace DummyForge.Content.Tiles;

public sealed class ForgeTile : ModTile
{
    public const int Width = 2;
    public const int Height = 4;
    private const int TileStride = 18;

    public override void SetStaticDefaults()
    {
        Main.tileFrameImportant[Type] = true;
        Main.tileNoAttach[Type] = true;
        Main.tileLighted[Type] = true;
        Main.tileLavaDeath[Type] = false;
        TileID.Sets.DisableSmartCursor[Type] = true;
        DustType = DustID.Iron;
        HitSound = SoundID.Tink;

        TileObjectData.newTile.CopyFrom(TileObjectData.Style2x2);
        TileObjectData.newTile.Width = Width;
        TileObjectData.newTile.Height = Height;
        TileObjectData.newTile.Origin = new Point16(0, Height - 1);
        TileObjectData.newTile.CoordinateHeights = new[] { 16, 16, 16, 16 };
        TileObjectData.newTile.AnchorBottom = new AnchorData(
            AnchorType.SolidTile | AnchorType.SolidWithTop | AnchorType.SolidSide, Width, 0);
        TileObjectData.newTile.LavaDeath = false;
        TileObjectData.addTile(Type);

        AnimationFrameHeight = Height * TileStride;
        AddMapEntry(new Color(94, 139, 103), CreateMapEntryName());
        RegisterItemDrop(ModContent.ItemType<ForgeItem>());
    }

    public override void AnimateTile(ref int frame, ref int frameCounter)
    {
        if (++frameCounter >= 12)
        {
            frameCounter = 0;
            frame = (frame + 1) % 4;
        }
    }

    public override void ModifyLight(int i, int j, ref float r, ref float g, ref float b)
    {
        r = 0.12f;
        g = 0.38f;
        b = 0.19f;
    }

    public override bool HasSmartInteract(int i, int j, SmartInteractScanSettings settings)
        => ResidentWorld.CanManage(Main.LocalPlayer);

    public override void MouseOver(int i, int j)
    {
        if (!ResidentWorld.CanManage(Main.LocalPlayer))
            return;
        Main.LocalPlayer.noThrow = 2;
        Main.LocalPlayer.cursorItemIconEnabled = true;
        Main.LocalPlayer.cursorItemIconID = ModContent.ItemType<ForgeItem>();
    }

    public override bool RightClick(int i, int j)
    {
        if (!ResidentWorld.CanManage(Main.LocalPlayer))
        {
            Main.NewText(Language.GetTextValue("Mods.DummyForge.UI.NotHost"), Color.OrangeRed);
            return true;
        }
        Point16 origin = GetOrigin(i, j);
        ModContent.GetInstance<ForgeInterface>().Toggle(origin);
        return true;
    }

    private static Point16 GetOrigin(int i, int j)
    {
        Tile tile = Main.tile[i, j];
        return new Point16(i - tile.TileFrameX / TileStride % Width,
            j - tile.TileFrameY / TileStride % Height);
    }

    public static bool CanUse(Player player, Point16 origin)
    {
        if (!player.active || player.dead || !WorldGen.InWorld(origin.X, origin.Y, 5))
            return false;

        int type = ModContent.TileType<ForgeTile>();
        bool inRange = false;
        for (int x = origin.X; x < origin.X + Width; x++)
        for (int y = origin.Y; y < origin.Y + Height; y++)
        {
            Tile tile = Main.tile[x, y];
            if (!tile.HasTile || tile.TileType != type || GetOrigin(x, y) != origin)
                return false;
            inRange |= player.InInteractionRange(x, y, TileReachCheckSettings.Simple);
        }
        return inRange;
    }
}
