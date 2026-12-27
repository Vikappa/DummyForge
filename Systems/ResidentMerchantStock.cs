using System;
using Terraria;
using Terraria.Utilities;

namespace DummyForge.Systems;

// Daily stock of a resident working as a traveling merchant. The generation
// reuses the vanilla traveling-merchant algorithm verbatim (Main.SetupTravelShop
// with its pool, rarity slots and luck rolls), run against a private stock
// array and a private RNG seeded from the resident id plus a per-day counter,
// so every resident rolls an independent list that refreshes once per day.
internal static class ResidentMerchantStock
{
    public const int StockSize = 40;

    public static void Refresh(ResidentProfile profile)
    {
        bool newDay = Main.dayTime && !profile.MerchantWasDay;
        if (profile.MerchantStock.Length == StockSize && !newDay)
            return;
        profile.MerchantWasDay = Main.dayTime;
        int[] vanillaStock = Main.travelShop;
        UnifiedRandom vanillaRand = Main.rand;
        int[] stock = new int[StockSize];
        Main.travelShop = stock;
        Main.rand = new UnifiedRandom(StableHash(profile.Id) + profile.MerchantGen * 7919);
        try
        {
            Chest.SetupTravelShop();
        }
        finally
        {
            Main.travelShop = vanillaStock;
            Main.rand = vanillaRand;
        }
        profile.MerchantStock = stock;
        profile.MerchantGen++;
    }

    // FNV-1a over the resident id: stable across sessions, different per resident.
    private static int StableHash(string value)
    {
        unchecked
        {
            uint hash = 2166136261;
            foreach (char c in value ?? "")
            {
                hash ^= c;
                hash *= 16777619;
            }
            return (int)hash;
        }
    }
}