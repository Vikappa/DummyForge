using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace DummyForge.Content.Items;

// Accessory with no effect on players: when equipped on a mannequin and the
// dress-up panel is closed, the server turns the doll into a resident.
public sealed class MannequinSoul : ModItem
{
    public override void SetDefaults()
    {
        Item.width = 40;
        Item.height = 40;
        Item.accessory = true;
        Item.rare = ItemRarityID.Purple;
        Item.value = Item.buyPrice(gold: 2);
    }

    public override void AddRecipes()
    {
        CreateRecipe()
            .AddIngredient(ItemID.Daybloom)
            .AddIngredient(ItemID.SoulofNight)
            .AddIngredient(ItemID.SoulofLight)
            .AddTile(TileID.Hellforge)
            .Register();
    }
}
