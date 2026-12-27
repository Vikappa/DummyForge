using System.Collections.Generic;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace DummyForge.Systems;

// The shop of a resident working as a traveling merchant: one shop instance
// per slot (registered in the tModLoader shop database under the resident's
// NPC type), filled with that resident's independent daily stock.
internal sealed class ResidentMerchantShop : AbstractNPCShop
{
    public const string ShopName = "ResidentMerchant";

    private readonly int _slot;

    private ResidentMerchantShop(int npcType, int slot) : base(npcType, ShopName) => _slot = slot;

    // Called from the NPC's AddShops hook on every world load, so the instance
    // always matches the freshly cleared shop database.
    public static void RegisterForSlot(int slot)
        => new ResidentMerchantShop(Content.NPCs.ResidentNPC.GetTypeForSlot(slot), slot).Register();

    public override IEnumerable<Entry> ActiveEntries => System.Array.Empty<Entry>();

    // Fixed-array variant used by the vanilla shop setup: copy the stock in
    // and report anything that does not fit.
    public override void FillShop(Item[] items, NPC npc, out bool overflow)
    {
        List<Item> stock = new();
        FillShop(stock, npc);
        overflow = stock.Count > items.Length;
        for (int i = 0; i < stock.Count && i < items.Length; i++)
            items[i] = stock[i];
    }

    public override void FillShop(ICollection<Item> items, NPC npc)
    {
        ResidentProfile profile = ResidentWorld.Get(_slot);
        if (profile == null)
            return;
        ResidentMerchantStock.Refresh(profile);
        foreach (int type in profile.MerchantStock)
        {
            if (type != 0)
                items.Add(new Item(type));
        }
    }
}