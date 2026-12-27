using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Graphics.Shaders;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace DummyForge.Systems;

public sealed class ResidentProfile
{
    public const int NameLimit = 64;
    public const int DialogueLimit = 240;
    // The editor lists at most this many dialogue lines; the resident rotates
    // through them when the player talks.
    public const int DialogueCountLimit = 6;
    // The editor lists at most this many debuff resistance lines in the
    // "Info Bestiario" tab.
    public const int DebuffCountLimit = 8;
    public const int ColorCount = 7;

    public string Id = "";
    public string Name = "";
    public List<string> Dialogues = new();
    // Bestiary info, edited in the "Info Bestiario" tab of the creation
    // screen. All three are optional and empty by default; they feed the
    // resident's bestiary page (description, biome tag) and the profile.
    public string BestiaryBiome = "";
    public string BestiaryDescription = "";
    // Stable buff keys, plus any unrecognized free text from older worlds.
    public List<string> DebuffResistances = new();
    // Optional work chosen in the "Lavoro" tab of the editor. JobNone keeps the
    // generic resident label; any other value switches the name tag and the
    // chat options to that job. Switching or clearing a job is just a field
    // change on the profile, so every job setting stays idempotent.
    public int Job;
    public const int JobNone = 0;
    public const int JobGuide = 1;
    public const int JobNurse = 2;
    public const int JobEngineer = 3;
    public const int JobMerchant = 4;
    // Transient daily stock state for the merchant job. Deliberately not
    // serialized: like the vanilla traveling merchant the list is re-rolled
    // each day (and after a reload), seeded per resident so that two merchant
    // residents never end up with the same shop.
    public int[] MerchantStock = Array.Empty<int>();
    public bool MerchantWasDay;
    public int MerchantGen;
    public int Hair;
    public string HairKey = "";
    public int SkinVariant = PlayerVariantID.MaleStarter;
    public bool Male = true;
    public Color[] Colors =
    {
        new(170, 95, 55), new(225, 175, 125), new(80, 110, 125),
        new(90, 130, 170), new(120, 110, 90), new(65, 75, 110), new(90, 65, 45)
    };

    // Terraria 1.4.4.9, NPC.AI_007_TownEntities: Nurse (8) to close-range
    // Pirate (50). Town NPCs have 250 life and 15 defense, with +6 defense
    // per Advanced Combat Techniques volume. These are pre-world-bonus stats.
    public const int BaseLife = 250;
    public const int MaxRank = 42;
    private int _rank = 12;
    public int Rank
    {
        get => _rank;
        set => _rank = Math.Clamp(value, 0, MaxRank);
    }
    public int BaseAttack => 8 + Rank;
    public int BaseDefense => 15 + (12 * Rank + MaxRank / 2) / MaxRank;

    public Item[] Vanity = EmptyOutfit();
    public Item[] Dyes = EmptyOutfit();
    public Item Weapon = new();
    // Cosmetic accessories. They only affect the appearance of the resident and
    // never contribute defense, matching the "aesthetic only" requirement.
    // Each trinket slot has its own dye, mirroring the vanilla per-slot dyes.
    public Item Wings = new();
    public Item[] Trinkets = EmptyOutfit();
    public Item WingsDye = new();
    public Item[] TrinketDyes = EmptyOutfit();

    private static Item[] EmptyOutfit() => new[] { new Item(), new Item(), new Item() };

    // Accessory equipment slots used to render wings and trinkets on the preview
    // player and the resident NPC. Slots 3-7 are always usable (8/9 need expert/master):
    // wings take slot 3, the three trinkets take slots 4-6.
    public const int WingsArmorSlot = 3;
    public const int TrinketArmorSlot = 4;
    public const int TrinketCount = 3;

    public static bool AcceptsDye(Item item)
    {
        // Dedicated servers do not load armor shader registrations. Clients
        // validate dye items at selection and again when rendering the outfit.
        return item.IsAir || Main.dedServ || GetDyeShader(item) > 0;
    }

    private static int GetDyeShader(Item item)
    {
        if (item.IsAir)
            return 0;
        int registeredShader = GameShaders.Armor.GetShaderIdFromItemId(item.type);
        return registeredShader > 0 ? registeredShader : item.dye;
    }

    public static bool AcceptsVanity(Item item, int slot) => item.IsAir || (slot switch
        {
            0 => item.headSlot >= 0,
            1 => item.bodySlot >= 0,
            2 => item.legSlot >= 0,
            _ => false
        });

    public static bool AcceptsWeapon(Item item) => item.IsAir ||
        (item.damage > 0 && !item.accessory && item.useStyle != ItemUseStyleID.None &&
         (!item.noMelee || item.shoot > ProjectileID.None || item.useAmmo != AmmoID.None) &&
         item.pick == 0 && item.axe == 0 && item.hammer == 0);

    public static bool AcceptsWings(Item item) => item.IsAir || item.wingSlot > 0;

    private static bool HasAccessoryVisual(Item item) =>
        item.backSlot > 0 || item.neckSlot > 0 || item.faceSlot > 0 || item.shoeSlot > 0 ||
        item.waistSlot > 0 || item.shieldSlot > 0 || item.frontSlot > 0 || item.handOnSlot > 0 ||
        item.handOffSlot > 0 || item.balloonSlot > 0 || item.beardSlot > 0;

    // Trinkets are decorative accessories (capes such as the Winter Cape, necklaces,
    // shields, ...). Wings are excluded because they own a dedicated slot.
    public static bool AcceptsTrinket(Item item) => item.IsAir ||
        (item.wingSlot <= 0 && (item.accessory || HasAccessoryVisual(item)));

    public static Item CopyAppearance(Item item)
    {
        if (item.IsAir)
            return new Item();

        Item copy = item.Clone();
        copy.stack = 1;
        copy.favorited = false;
        return copy;
    }

    // Deep copy for the configuration editor: the resident in the world is only
    // overwritten when the edited copy is saved back to its slot.
    public ResidentProfile Clone() => new()
    {
        Id = Id,
        Name = Name,
        Dialogues = Dialogues.ToList(),
        BestiaryBiome = BestiaryBiome,
        BestiaryDescription = BestiaryDescription,
        DebuffResistances = DebuffResistances.ToList(),
        Job = Job,
        Hair = Hair,
        HairKey = HairKey,
        SkinVariant = SkinVariant,
        Male = Male,
        Rank = Rank,
        Colors = (Color[])Colors.Clone(),
        Vanity = Vanity.Select(CopyAppearance).ToArray(),
        Dyes = Dyes.Select(CopyAppearance).ToArray(),
        Weapon = CopyAppearance(Weapon),
        Wings = CopyAppearance(Wings),
        WingsDye = CopyAppearance(WingsDye),
        Trinkets = Trinkets.Select(CopyAppearance).ToArray(),
        TrinketDyes = TrinketDyes.Select(CopyAppearance).ToArray()
    };

    public static string CleanText(string value, int limit)
    {
        string clean = new(value.Where(c => !char.IsControl(c)).Take(limit).ToArray());
        return clean.Trim();
    }

    private static List<string> NormalizeResistances(IEnumerable<string> values) =>
        values.Select(value => CleanText(value, NameLimit))
            .Where(value => value.Length > 0)
            .Select(ResidentDebuffs.Canonicalize)
            .Distinct()
            .Take(DebuffCountLimit)
            .ToList();

    public bool Normalize()
    {
        Name = CleanText(Name, NameLimit);
        // Empty lines carry no dialogue: drop them and cap the list length.
        Dialogues = Dialogues.Select(line => CleanText(line, DialogueLimit))
            .Where(line => line.Length > 0)
            .Take(DialogueCountLimit)
            .ToList();
        // Bestiary info is optional; empty entries are dropped like dialogues.
        BestiaryBiome = CleanText(BestiaryBiome, NameLimit);
        BestiaryDescription = CleanText(BestiaryDescription, DialogueLimit);
        DebuffResistances = NormalizeResistances(DebuffResistances);
        Job = Math.Clamp(Job, JobNone, JobMerchant);
        Hair = Math.Clamp(Hair, 0, HairLoader.Count - 1);
        HairKey = HairLoader.GetHair(Hair)?.FullName ?? "";
        SkinVariant = Math.Clamp(SkinVariant, 0, PlayerVariantID.Count - 1);
        if (PlayerVariantID.Sets.Male[SkinVariant] != Male)
            SkinVariant = PlayerVariantID.Sets.AltGenderReference[SkinVariant];
        for (int i = 0; i < Colors.Length; i++)
            Colors[i].A = byte.MaxValue;
        for (int i = 0; i < 3; i++)
        {
            if (!AcceptsVanity(Vanity[i], i) || !AcceptsDye(Dyes[i]))
                return false;
            Vanity[i] = CopyAppearance(Vanity[i]);
            Dyes[i] = CopyAppearance(Dyes[i]);
        }
        if (!AcceptsWings(Wings) || !AcceptsDye(WingsDye))
            return false;
        for (int i = 0; i < TrinketCount; i++)
        {
            if (!AcceptsTrinket(Trinkets[i]) || !AcceptsDye(TrinketDyes[i]))
                return false;
            Trinkets[i] = CopyAppearance(Trinkets[i]);
            TrinketDyes[i] = CopyAppearance(TrinketDyes[i]);
        }
        Wings = CopyAppearance(Wings);
        WingsDye = CopyAppearance(WingsDye);
        if (!AcceptsWeapon(Weapon))
            return false;
        Weapon = CopyAppearance(Weapon);
        return Name.Length > 0;
    }

    public TagCompound Save(int slot) => new()
    {
        ["slot"] = slot,
        ["id"] = Id,
        ["name"] = Name,
        ["dialogues"] = Dialogues.ToList(),
        ["bestiaryBiome"] = BestiaryBiome,
        ["bestiaryDescription"] = BestiaryDescription,
        ["debuffResistances"] = DebuffResistances.ToList(),
        ["job"] = Job,
        ["hair"] = Hair,
        ["hairKey"] = HairKey,
        ["skinVariant"] = SkinVariant,
        ["male"] = Male,
        ["colors"] = Colors.Select(color => unchecked((int)color.PackedValue)).ToList(),
        ["rank"] = Rank,
        ["vanity"] = Vanity.Select(ItemIO.Save).ToList(),
        ["dyes"] = Dyes.Select(ItemIO.Save).ToList(),
        ["weapon"] = ItemIO.Save(Weapon),
        ["wings"] = ItemIO.Save(Wings),
        ["wingsDye"] = ItemIO.Save(WingsDye),
        ["trinkets"] = Trinkets.Select(ItemIO.Save).ToList(),
        ["trinketDyes"] = TrinketDyes.Select(ItemIO.Save).ToList()
    };

    public static ResidentProfile Load(TagCompound tag)
    {
        ResidentProfile profile = new()
        {
            Id = tag.GetString("id"),
            Name = tag.GetString("name"),
            Hair = Math.Clamp(tag.GetInt("hair"), 0, HairID.Count - 1),
            HairKey = tag.GetString("hairKey"),
            SkinVariant = tag.ContainsKey("skinVariant")
                ? Math.Clamp(tag.GetInt("skinVariant"), 0, PlayerVariantID.Count - 1)
                : tag.GetBool("male") ? PlayerVariantID.MaleStarter : PlayerVariantID.FemaleStarter,
            Rank = tag.GetInt("rank"),
            Male = tag.GetBool("male")
        };
        var dialogues = tag.GetList<string>("dialogues");
        if (dialogues.Count > 0)
            profile.Dialogues = dialogues.ToList();
        else
        {
            // Worlds saved before the multi-dialogue release stored a single line.
            string legacy = tag.GetString("dialogue");
            if (!string.IsNullOrWhiteSpace(legacy))
                profile.Dialogues.Add(legacy);
        }
        if (!string.IsNullOrEmpty(profile.HairKey))
            profile.Hair = ModContent.TryFind<ModHair>(profile.HairKey, out var modHair) ? modHair.Type : 0;
        profile.BestiaryBiome = tag.GetString("bestiaryBiome");
        profile.BestiaryDescription = tag.GetString("bestiaryDescription");
        profile.DebuffResistances = NormalizeResistances(tag.GetList<string>("debuffResistances"));
        // Worlds saved before the work release have no job key: they stay
        // plain residents.
        profile.Job = tag.ContainsKey("job") ? Math.Clamp(tag.GetInt("job"), JobNone, JobMerchant) : JobNone;
        // Worlds saved before the bestiary-info release have no bestiary keys;
        // the description can be seeded from the mod's vanilla flavor text key.
        if (string.IsNullOrWhiteSpace(profile.BestiaryDescription))
        {
            string vanillaKey = $"Bestiary_FlavorText.npc_Mods.DummyForge.{profile.Name}";
            if (Language.Exists(vanillaKey))
                profile.BestiaryDescription = Language.GetText(vanillaKey).Value;
        }
        if (string.IsNullOrEmpty(profile.Id))
            profile.Id = Guid.NewGuid().ToString("N");

        var colors = tag.GetList<int>("colors");
        for (int i = 0; i < Math.Min(colors.Count, ColorCount); i++)
            profile.Colors[i] = new Color { PackedValue = unchecked((uint)colors[i]) };

        var vanity = tag.GetList<TagCompound>("vanity");
        var dyes = tag.GetList<TagCompound>("dyes");
        for (int i = 0; i < 3; i++)
        {
            if (i < vanity.Count)
                profile.Vanity[i] = ItemIO.Load(vanity[i]);
            if (i < dyes.Count)
                profile.Dyes[i] = ItemIO.Load(dyes[i]);
        }
        if (tag.ContainsKey("weapon"))
            profile.Weapon = ItemIO.Load(tag.GetCompound("weapon"));
        // Older worlds predate the accessory slots; keep them empty when missing.
        if (tag.ContainsKey("wings"))
            profile.Wings = ItemIO.Load(tag.GetCompound("wings"));
        if (tag.ContainsKey("wingsDye"))
            profile.WingsDye = ItemIO.Load(tag.GetCompound("wingsDye"));
        var trinkets = tag.GetList<TagCompound>("trinkets");
        var trinketDyes = tag.GetList<TagCompound>("trinketDyes");
        for (int i = 0; i < TrinketCount; i++)
        {
            if (i < trinkets.Count)
                profile.Trinkets[i] = ItemIO.Load(trinkets[i]);
            if (i < trinketDyes.Count)
                profile.TrinketDyes[i] = ItemIO.Load(trinketDyes[i]);
        }
        // Worlds saved with the first accessory release stored a single trinket;
        // migrate it into the first slot.
        if (trinkets.Count == 0 && tag.ContainsKey("trinket"))
            profile.Trinkets[0] = ItemIO.Load(tag.GetCompound("trinket"));
        if (trinketDyes.Count == 0 && tag.ContainsKey("trinketDye"))
            profile.TrinketDyes[0] = ItemIO.Load(tag.GetCompound("trinketDye"));
        return profile;
    }

    public void Write(BinaryWriter writer)
    {
        writer.Write(Id);
        writer.Write(Name);
        writer.Write(Dialogues.Count);
        foreach (string dialogue in Dialogues)
            writer.Write(dialogue);
        writer.Write(BestiaryBiome);
        writer.Write(BestiaryDescription);
        writer.Write(DebuffResistances.Count);
        foreach (string resistance in DebuffResistances)
            writer.Write(resistance);
        writer.Write(Hair);
        writer.Write(HairKey);
        writer.Write((byte)SkinVariant);
        writer.Write(Male);
        writer.Write((byte)Rank);
        writer.Write((byte)Job);
        foreach (Color color in Colors)
            writer.Write(color.PackedValue);
        for (int i = 0; i < 3; i++)
        {
            ItemIO.Send(Vanity[i], writer);
            ItemIO.Send(Dyes[i], writer);
        }
        ItemIO.Send(Weapon, writer);
        ItemIO.Send(Wings, writer);
        ItemIO.Send(WingsDye, writer);
        foreach (Item trinket in Trinkets)
            ItemIO.Send(trinket, writer);
        foreach (Item dye in TrinketDyes)
            ItemIO.Send(dye, writer);
    }

    public static ResidentProfile Read(BinaryReader reader)
    {
        ResidentProfile profile = new()
        {
            Id = reader.ReadString(),
            Name = reader.ReadString()
        };
        // Must mirror Write(): the line count precedes the lines themselves.
        int dialogueCount = Math.Clamp(reader.ReadInt32(), 0, 64);
        for (int i = 0; i < dialogueCount; i++)
            profile.Dialogues.Add(reader.ReadString());
        profile.BestiaryBiome = reader.ReadString();
        profile.BestiaryDescription = reader.ReadString();
        int debuffCount = Math.Clamp(reader.ReadInt32(), 0, 64);
        for (int i = 0; i < debuffCount; i++)
            profile.DebuffResistances.Add(reader.ReadString());
        profile.DebuffResistances = NormalizeResistances(profile.DebuffResistances);
        profile.Hair = Math.Clamp(reader.ReadInt32(), 0, HairLoader.Count - 1);
        profile.HairKey = reader.ReadString();
        profile.SkinVariant = Math.Clamp((int)reader.ReadByte(), 0, PlayerVariantID.Count - 1);
        profile.Male = reader.ReadBoolean();
        profile.Rank = reader.ReadByte();
        profile.Job = Math.Clamp((int)reader.ReadByte(), JobNone, JobMerchant);
        for (int i = 0; i < ColorCount; i++)
            profile.Colors[i] = new Color { PackedValue = reader.ReadUInt32() };
        for (int i = 0; i < 3; i++)
        {
            profile.Vanity[i] = ItemIO.Receive(reader);
            profile.Dyes[i] = ItemIO.Receive(reader);
        }
        profile.Weapon = ItemIO.Receive(reader);
        profile.Wings = ItemIO.Receive(reader);
        profile.WingsDye = ItemIO.Receive(reader);
        // Must mirror Write(): all trinkets first, then all trinket dyes.
        for (int i = 0; i < TrinketCount; i++)
            profile.Trinkets[i] = ItemIO.Receive(reader);
        for (int i = 0; i < TrinketCount; i++)
            profile.TrinketDyes[i] = ItemIO.Receive(reader);
        return profile;
    }

    public void ApplyAppearance(Player player)
    {
        player.hair = Hair;
        player.skinVariant = SkinVariant;
        player.Male = Male;
        player.hairColor = Colors[0];
        player.skinColor = Colors[1];
        player.eyeColor = Colors[2];
        player.shirtColor = Colors[3];
        player.underShirtColor = Colors[4];
        player.pantsColor = Colors[5];
        player.shoeColor = Colors[6];

        ApplyOutfit(player);
    }

    public void CaptureAppearance(Player player)
    {
        Hair = player.hair;
        HairKey = HairLoader.GetHair(Hair)?.FullName ?? "";
        SkinVariant = player.skinVariant;
        Male = player.Male;
        Colors[0] = player.hairColor;
        Colors[1] = player.skinColor;
        Colors[2] = player.eyeColor;
        Colors[3] = player.shirtColor;
        Colors[4] = player.underShirtColor;
        Colors[5] = player.pantsColor;
        Colors[6] = player.shoeColor;
    }

    public void ApplyOutfit(Player player, bool showHead = true, bool showClothes = true)
    {
        for (int i = 0; i < 3; i++)
        {
            bool visible = showClothes && (i != 0 || showHead);
            // Missing modded equipment stays in the save but is skipped until available again.
            if (!player.armor[i].IsAir)
                player.armor[i] = new Item();
            if (visible && AcceptsVanity(Vanity[i], i))
                player.armor[i + 10] = Vanity[i];
            else if (!player.armor[i + 10].IsAir)
                player.armor[i + 10] = new Item();
            ApplyDye(player, visible ? Dyes[i] : new Item(), i);
        }
        // Cosmetic accessories render from the accessory slots via the vanilla
        // UpdateVisibleAccessories pipeline. They add no defense to the resident.
        // Like armor, they are hidden while a clothing category is being browsed.
        ApplyAccessory(player, showClothes ? Wings : new Item(), showClothes ? WingsDye : new Item(),
            WingsArmorSlot, AcceptsWings);
        for (int i = 0; i < TrinketCount; i++)
            ApplyAccessory(player, showClothes ? Trinkets[i] : new Item(), showClothes ? TrinketDyes[i] : new Item(),
                TrinketArmorSlot + i, AcceptsTrinket);
    }

    private static void ApplyDye(Player player, Item dye, int slot)
    {
        if (AcceptsDye(dye))
        {
            Item dyeItem = dye;
            if (!Main.dedServ && !dyeItem.IsAir)
            {
                int shader = GetDyeShader(dyeItem);
                if (dyeItem.dye != shader)
                {
                    // Modded shader IDs are registered locally by each client.
                    // Resolve the explicitly chosen dye without changing saved items.
                    dyeItem = dyeItem.Clone();
                    dyeItem.dye = shader;
                }
            }
            player.dye[slot] = dyeItem;
        }
        else if (!player.dye[slot].IsAir)
            player.dye[slot] = new Item();
    }

    private static void ApplyAccessory(Player player, Item item, Item dye, int slot, Func<Item, bool> accepts)
    {
        if (accepts(item))
            player.armor[slot] = item;
        else if (!player.armor[slot].IsAir)
            player.armor[slot] = new Item();
        ApplyDye(player, dye, slot);
    }
}
