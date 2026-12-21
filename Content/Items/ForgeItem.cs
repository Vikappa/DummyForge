using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using DummyForge.Content.Tiles;

namespace DummyForge.Content.Items;

public sealed class ForgeItem : ModItem
{
    public override void SetDefaults()
    {
        Item.DefaultToPlaceableTile(ModContent.TileType<ForgeTile>());
        Item.width = 26;
        Item.height = 46;
        Item.rare = ItemRarityID.Blue;
        Item.value = Item.buyPrice(silver: 50);
    }

    public override void AddRecipes()
    {
        CreateRecipe()
            .AddIngredient(ItemID.SoulofLight, 10)
            .AddIngredient(ItemID.SoulofNight, 10)
            .AddIngredient(ItemID.Mannequin)
            .AddTile(TileID.Hellforge)
            .Register();
    }
}
