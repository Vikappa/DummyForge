using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DummyForge.Content.Items;
using DummyForge.Content.NPCs;
using DummyForge.Content.Tiles;
using DummyForge.UI;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent.Bestiary;
using Terraria.GameContent.Tile_Entities;
using Terraria.GameContent.UI.States;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace DummyForge.Systems;

internal enum ForgeResult : byte
{
    Created, Reset, Edited, Full, NoHouse, NoNpcCapacity, InvalidProfile, OutOfRange, SlotChanged, Busy, MissingName, WorldRequired, NotHost
}

public sealed class ResidentWorld : ModSystem
{
    public const int Capacity = 150;
    private static readonly ResidentProfile[] Slots = new ResidentProfile[Capacity];
    private static readonly uint[] LastRequest = new uint[Main.maxPlayers];
    private static readonly bool[] HasRequested = new bool[Main.maxPlayers];
    // Mannequin turns waiting for their one-second brightening to finish; the
    // doll stays in the world until its countdown reaches zero.
    private static readonly List<PendingTransform> Pending = new();

    private struct PendingTransform
    {
        public Point16 Position;
        public int Slot;
        public ResidentProfile Profile;
        public Player Player;
        public int Ticks;
    }

    public static ResidentProfile Get(int slot) => slot >= 0 && slot < Capacity ? Slots[slot] : null;
    public static int Used => Slots.Count(slot => slot != null);

    // True when at least one of Terraria's 200 NPC slots is free. NPC.NewNPC only
    // ever scans slots 0..199 and returns the sentinel 200 when full, so this is
    // exactly the condition under which a new NPC cannot be created.
    public static bool HasFreeNpcSlot()
    {
        for (int i = 0; i < Main.maxNPCs; i++)
        {
            if (!Main.npc[i].active)
                return true;
        }
        return false;
    }

    public static bool CanManage(Player player)
    {
        if (!player.active || player.whoAmI < 0 || player.whoAmI >= Main.maxPlayers)
            return false;

        // Use Terraria's host identity. The server verifies the connected socket,
        // while the client uses the host flag sent by Terraria itself.
        return Main.netMode switch
        {
            NetmodeID.SinglePlayer => true,
            NetmodeID.Server => NetMessage.DoesPlayerSlotCountAsAHost(player.whoAmI),
            NetmodeID.MultiplayerClient => player.whoAmI == Main.myPlayer && Main.countsAsHostForGameplay[player.whoAmI],
            _ => false
        };
    }

    public override void ClearWorld()
    {
        Array.Clear(Slots);
        Array.Clear(LastRequest);
        Array.Clear(HasRequested);
        Pending.Clear();
        for (int slot = 0; slot < Capacity; slot++)
            NPCBestiaryVisibility(slot, false);
        SyncBestiaryVisibility();
        if (!Main.dedServ)
            ModContent.GetInstance<UI.ForgeInterface>().Close();
    }

    public override void SaveWorldData(TagCompound tag)
    {
        List<TagCompound> profiles = new();
        for (int i = 0; i < Capacity; i++)
            if (Slots[i] != null)
                profiles.Add(Slots[i].Save(i));
        tag["residents"] = profiles;
    }

    public override void LoadWorldData(TagCompound tag)
    {
        Array.Clear(Slots);
        foreach (TagCompound entry in tag.GetList<TagCompound>("residents"))
        {
            int slot = entry.GetInt("slot");
            if (slot >= 0 && slot < Capacity)
            {
                Slots[slot] = ResidentProfile.Load(entry);
                NPCBestiaryVisibility(slot, true);
            }
        }
        // Saved NPCs can already be present before world profiles are loaded.
        foreach (NPC npc in Main.ActiveNPCs)
            if (npc.ModNPC is ResidentNPC resident)
                resident.ApplyDebuffResistances();
        SyncBestiaryVisibility();
    }

    internal static void ReceiveSlot(int slot, ResidentProfile profile)
    {
        if (slot >= 0 && slot < Capacity)
        {
            Slots[slot] = profile;
            foreach (NPC npc in Main.ActiveNPCs)
                if (npc.ModNPC is ResidentNPC resident && resident.Slot == slot)
                    resident.ApplyDebuffResistances();
            NPCBestiaryVisibility(slot, profile != null);
            SyncBestiaryVisibility();
        }
    }

    internal static void NPCBestiaryVisibility(int slot, bool occupied)
    {
        // Resident entries stay visible in the bestiary even when the slot is
        // unused: removing or hiding them made entries vanish from the grid
        // after world reloads (the database rebuild dropped them for good).
        // The sync below only ever adds the entries of occupied slots.
    }

    // The bestiary database is built once per game launch: tModLoader generates
    // an entry for every registered ModNPC type, so all 150 resident types get
    // one automatically (doll icon + our tags). Slots without a profile must
    // not show up, so the sync removes those ghost entries; occupied slots keep
    // their entry and are only patched in place — removing and re-adding an
    // entry made the resident vanish from the grid. The rarity stars follow the
    // rank ("weak-strong" slider): they are captured into the portrait element
    // when the entry is created, so a rank change replaces that element with a
    // fresh one carrying the new star count. _rankAtRegister starts at -1 so
    // the first sync always refreshes the stars the auto-generated entry
    // captured from the default rarity table.
    private static readonly int[] _rankAtRegister = NewRankTracker();

    private static int[] NewRankTracker()
    {
        int[] tracker = new int[Capacity];
        Array.Fill(tracker, -1);
        return tracker;
    }

    private static void SyncBestiaryVisibility()
    {
        if (Main.dedServ || Main.BestiaryDB == null)
            return;
        bool changed = false;
        for (int slot = 0; slot < Capacity; slot++)
        {
            ResidentProfile profile = Slots[slot];
            int index = -1;
            for (int i = 0; i < Main.BestiaryDB.Entries.Count; i++)
            {
                if (Main.BestiaryDB.Entries[i].Icon is ResidentDollEntryIcon icon && icon.Slot == slot)
                {
                    index = i;
                    break;
                }
            }
            if (profile == null)
            {
                // Empty slot: drop the auto-generated ghost entry so the grid
                // does not fill up with blank boxes. Unlock progress is keyed
                // by NPC net id, never by the entry object, so nothing is lost
                // should the slot be occupied again later.
                if (index >= 0)
                {
                    Main.BestiaryDB.Entries.RemoveAt(index);
                    _rankAtRegister[slot] = -1;
                    changed = true;
                }
                continue;
            }
            int rank = profile.Rank;
            int stars = ResidentNPC.BestiaryStars(rank);
            ContentSamples.NpcBestiaryRarityStars[ResidentNPC.GetTypeForSlot(slot)] = stars;
            if (index < 0)
            {
                // Occupied slot without an entry (e.g. created after its ghost
                // was removed): register it exactly like the auto-generator
                // does, source tag first so the page order matches.
                BestiaryEntry entry = BestiaryEntry.TownNPC(ResidentNPC.GetTypeForSlot(slot));
                entry.Info.Add(ModContent.GetInstance<DummyForgeMod>().ModSourceBestiaryInfoElement);
                ResidentNPC.GetModNPCForSlot(slot).SetBestiary(Main.BestiaryDB, entry);
                Main.BestiaryDB.Register(entry);
                _rankAtRegister[slot] = rank;
                changed = true;
                continue;
            }
            if (_rankAtRegister[slot] != rank)
            {
                _rankAtRegister[slot] = rank;
                BestiaryEntry entry = Main.BestiaryDB.Entries[index];
                for (int i = 0; i < entry.Info.Count; i++)
                {
                    if (entry.Info[i] is NPCPortraitInfoElement)
                    {
                        entry.Info[i] = new NPCPortraitInfoElement(stars);
                        changed = true;
                        break;
                    }
                }
            }
        }
        if (changed)
            _bestiaryUiDirty = true;
    }

    // Set when SyncBestiaryVisibility changed the database; the bestiary UI is
    // rebuilt once per frame instead of once per slot change (a joining client
    // receives one packet per occupied slot).
    private static bool _bestiaryUiDirty;

    private static bool RateLimited(int player)
    {
        if (Main.netMode != NetmodeID.Server)
            return false;
        uint now = Main.GameUpdateCount;
        if (HasRequested[player] && unchecked(now - LastRequest[player]) < 30u)
            return true;
        HasRequested[player] = true;
        LastRequest[player] = now;
        return false;
    }

    public int Type => ResidentNPC.GetTypeForSlot(0);

    internal static ForgeResult Create(Player player, Point16 forge, ResidentProfile data, out int slot)
    {
        slot = -1;
        if (!CanManage(player))
            return ForgeResult.NotHost;
        if (!ForgeTile.CanUse(player, forge))
            return ForgeResult.OutOfRange;
        if (RateLimited(player.whoAmI))
            return ForgeResult.Busy;
        if (string.IsNullOrWhiteSpace(ResidentProfile.CleanText(data.Name, ResidentProfile.NameLimit)))
            return ForgeResult.MissingName;
        if (!data.Normalize())
            return ForgeResult.InvalidProfile;

        int available = Array.FindIndex(Slots, entry => entry == null);
        if (available < 0)
            return ForgeResult.Full;
        if (!HasFreeNpcSlot())
            return ForgeResult.NoNpcCapacity;

        int npcType = ResidentNPC.GetTypeForSlot(available);
        if (!HousingSearch.TryFind(new Point(forge.X, forge.Y), npcType, out Point home))
            return ForgeResult.NoHouse;

        data.Id = Guid.NewGuid().ToString("N");
        Slots[available] = data;
        NPCBestiaryVisibility(available, true);
        SyncBestiaryVisibility();
        // The house is only assigned, not entered: the resident appears on the
        // ground beside the forge the player is standing at, and walks in from
        // there like any other town NPC.
        Point spawn = FindSpawnNearForge(forge);
        int index = NPC.NewNPC(new EntitySource_TileInteraction(player, forge.X, forge.Y),
            spawn.X * 16 + 8, spawn.Y * 16, npcType);
        if (index >= Main.maxNPCs || !Main.npc[index].active || Main.npc[index].type != npcType)
        {
            Slots[available] = null;
            return ForgeResult.NoNpcCapacity;
        }

        NPC npc = Main.npc[index];
        npc.GivenName = "";
        npc.homeTileX = home.X;
        npc.homeTileY = home.Y;
        npc.homeless = false;
        WorldGen.TownManager.SetRoom(npc.type, home.X, home.Y);
        slot = available;
        DummyForgeMod.BroadcastSlot(slot, data);
        if (Main.netMode == NetmodeID.Server)
            NetMessage.SendData(MessageID.SyncNPC, number: index);
        return ForgeResult.Created;
    }

    // Where a normally created resident appears: solid ground beside the forge,
    // never inside the house it was just assigned. The search starts at the two
    // tiles flanking the forge and widens outward; every candidate needs a solid
    // floor, clear headroom for the 18x40 body, no overlap with the forge itself
    // and no player standing in the spot.
    private static Point FindSpawnNearForge(Point16 forge)
    {
        int groundY = forge.Y + ForgeTile.Height;
        for (int radius = 0; radius <= 14; radius++)
        {
            Point spot = TryStandingSpot(forge.X - 1 - radius, groundY, forge);
            if (spot != default)
                return spot;
            spot = TryStandingSpot(forge.X + ForgeTile.Width + radius, groundY, forge);
            if (spot != default)
                return spot;
        }
        // The forge sits on a ledge or island: broaden the search around it,
        // still outside the forge's own tiles.
        for (int y = groundY - 8; y <= groundY + 8; y++)
        for (int x = forge.X - 8; x <= forge.X + ForgeTile.Width + 7; x++)
        {
            Point spot = TryStandingSpot(x, y, forge);
            if (spot != default)
                return spot;
        }
        // Last resort: the ground under the forge, which its anchor guarantees.
        return new Point(forge.X, groundY);
    }

    private static Point TryStandingSpot(int x, int y, Point16 forge)
    {
        if (!WorldGen.InWorld(x, y, 5) || OverlapsForge(x, y, forge))
            return default;
        Tile tile = Framing.GetTileSafely(x, y);
        if (!tile.HasTile || !WorldGen.SolidTile(x, y))
            return default;
        // An 18x40 resident needs about three clear tiles above the floor.
        if (Collision.SolidTiles(x - 1, x + 1, y - 3, y - 1))
            return default;
        Rectangle body = new(x * 16 - 1, y * 16 - 40, 18, 40);
        for (int i = 0; i < Main.maxPlayers; i++)
        {
            Player other = Main.player[i];
            if (!other.active || other.dead)
                continue;
            Rectangle otherBody = new((int)other.position.X, (int)other.position.Y, other.width, other.height);
            if (Overlaps(body, otherBody))
                return default;
        }
        return new Point(x, y);
    }

    private static bool OverlapsForge(int x, int y, Point16 forge)
    {
        Rectangle body = new(x * 16 - 1, y * 16 - 40, 18, 40);
        Rectangle forgeRect = new(forge.X * 16, forge.Y * 16, ForgeTile.Width * 16, ForgeTile.Height * 16);
        return Overlaps(body, forgeRect);
    }

    private static bool Overlaps(Rectangle a, Rectangle b)
        => a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;

    internal static ForgeResult Reset(Player player, Point16 forge, int slot, string id)
    {
        if (!CanManage(player))
            return ForgeResult.NotHost;
        if (!ForgeTile.CanUse(player, forge))
            return ForgeResult.OutOfRange;
        return ResetSlot(player, slot, id);
    }

    // The Mannequin Soul turn: reads the outfit the mannequin wore, builds an
    // average resident around it and schedules the turn to complete one second
    // later, so every failed check leaves the mannequin untouched. Server-
    // authoritative like Create; the client requests it when the dress-up panel
    // closes. The doll stays in the world while it brightens (see
    // MannequinTransformVisuals) and is only retired when the countdown ends.
    internal static ForgeResult TransformMannequin(Player player, Point16 mannequin)
    {
        if (!CanManage(player))
            return ForgeResult.NotHost;
        int ox = mannequin.X;
        int oy = mannequin.Y;
        if (!player.active || player.dead || !WorldGen.InWorld(ox, oy, 5) ||
            !player.InInteractionRange(ox, oy, TileReachCheckSettings.Simple) ||
            !TileEntity.TryGet<TEDisplayDoll>(ox, oy, out TEDisplayDoll doll))
            return ForgeResult.OutOfRange;
        if (!HasMannequinSoul(doll))
            return ForgeResult.InvalidProfile;
        // The doll may already be mid-brightening from an earlier request.
        if (Pending.Exists(entry => entry.Position == mannequin))
            return ForgeResult.Busy;
        if (RateLimited(player.whoAmI))
            return ForgeResult.Busy;

        int available = Array.FindIndex(Slots, entry => entry == null);
        if (available < 0)
            return ForgeResult.Full;
        if (!HasFreeNpcSlot())
            return ForgeResult.NoNpcCapacity;

        ResidentProfile profile = AutoProfile(player, doll, available);
        if (!profile.Normalize())
            return ForgeResult.InvalidProfile;

        int npcType = ResidentNPC.GetTypeForSlot(available);
        if (!HousingSearch.TryFind(new Point(ox, oy), npcType, out Point home))
            return ForgeResult.NoHouse;

        profile.Id = Guid.NewGuid().ToString("N");
        Slots[available] = profile;
        NPCBestiaryVisibility(available, true);
        SyncBestiaryVisibility();
        // The resident slot is taken right away; the NPC itself appears when the
        // one-second brightening ends. The effect broadcast starts the client
        // animation in the same instant the countdown begins.
        Pending.Add(new PendingTransform
        {
            Position = mannequin,
            Slot = available,
            Profile = profile,
            Player = player,
            Ticks = MannequinTransformVisuals.Duration
        });
        DummyForgeMod.NotifyTransformEffect(ox, oy);
        return ForgeResult.Created;
    }

    public override void PostUpdateNPCs()
    {
        if (_bestiaryUiDirty)
        {
            _bestiaryUiDirty = false;
            Main.BestiaryUI = new UIBestiaryTest(Main.BestiaryDB);
        }
        // Fix housing for residents: if they are homeless but have an assigned home, force it back
        for (int i = 0; i < Main.maxNPCs; i++)
        {
            NPC npc = Main.npc[i];
            if (!npc.active || npc.type != Type)
                continue;

            ResidentNPC resident = npc.ModNPC as ResidentNPC;
            // Residents keep their house when they die and respawn: the NPC itself
            // tracks homeTileX/Y, and this restores it if the NPC is homeless.
            if (resident?.Profile != null && npc.homeless)
            {
                npc.homeless = false;
                WorldGen.TownManager.SetRoom(npc.type, npc.homeTileX, npc.homeTileY);
            }
        }
    }

    // Counts down the scheduled turns and completes each one when its second is
    // up: the resident NPC appears where the doll stood and the doll is retired
    // for good. Runs on the main thread like every world update hook.
    public override void PostUpdateEverything()
    {
        if (Pending.Count == 0)
            return;
        for (int i = Pending.Count - 1; i >= 0; i--)
        {
            PendingTransform entry = Pending[i];
            entry.Ticks--;
            if (entry.Ticks > 0)
            {
                Pending[i] = entry;
                continue;
            }
            Pending.RemoveAt(i);
            CompleteTransform(entry);
        }
    }

    private static void CompleteTransform(PendingTransform entry)
    {
        int ox = entry.Position.X;
        int oy = entry.Position.Y;
        int npcType = ResidentNPC.GetTypeForSlot(entry.Slot);
        // This is the one creation that places the resident where the doll
        // stood: feet on the floor below the 2x3 mannequin, centred on it.
        int index = NPC.NewNPC(new EntitySource_TileInteraction(entry.Player, ox, oy),
            ox * 16 + 16, (oy + 3) * 16, npcType);
        if (index >= Main.maxNPCs || !Main.npc[index].active || Main.npc[index].type != npcType)
        {
            Slots[entry.Slot] = null;
            return;
        }

        NPC npc = Main.npc[index];
        npc.GivenName = "";
        npc.homeless = false;
        WorldGen.TownManager.SetRoom(npc.type, npc.homeTileX, npc.homeTileY);
        DummyForgeMod.BroadcastSlot(entry.Slot, entry.Profile);
        if (Main.netMode == NetmodeID.Server)
            NetMessage.SendData(MessageID.SyncNPC, number: index);

        // The resident exists: retire the doll for good. Nothing it wore, the
        // Mannequin Soul included, comes back as an item.
        RetireMannequin(ox, oy);
    }

    // Removes the sacrificed mannequin without returning anything to the world.
    // The worn items, dyes and the soul live only in the entity's arrays, so
    // they are cleared first; TEDisplayDoll.Kill then unregisters the entity.
    // The six tiles are destroyed under WorldGen.destroyObject: that guard makes
    // TEDisplayDoll.Framing_CheckTile return early instead of respawning the
    // mannequin item (a path that ignores noItem), and KillTile's noItem keeps
    // the ordinary tile drop off as well. Finally the tile square and the entity
    // removal are broadcast so clients see the doll gone.
    private static void RetireMannequin(int ox, int oy)
    {
        if (!TileEntity.TryGet<TEDisplayDoll>(ox, oy, out TEDisplayDoll doll))
            return;
        int dollId = doll.ID;
        if (DollItems?.GetValue(doll) is Item[] items)
            for (int i = 0; i < items.Length; i++)
                items[i]?.TurnToAir(fullReset: true);
        if (DollDyes?.GetValue(doll) is Item[] dyes)
            for (int i = 0; i < dyes.Length; i++)
                dyes[i]?.TurnToAir(fullReset: true);
        TEDisplayDoll.Kill(ox, oy);

        bool previous = WorldGen.destroyObject;
        WorldGen.destroyObject = true;
        try
        {
            for (int x = ox; x < ox + 2; x++)
            for (int y = oy; y < oy + 3; y++)
            {
                Tile tile = Framing.GetTileSafely(x, y);
                if (tile.HasTile && tile.TileType == TileID.DisplayDoll)
                    WorldGen.KillTile(x, y, fail: false, effectOnly: false, noItem: true);
            }
        }
        finally
        {
            WorldGen.destroyObject = previous;
        }

        if (Main.netMode == NetmodeID.Server)
        {
            NetMessage.SendTileSquare(-1, ox, oy, 2, 3);
            NetMessage.SendData(MessageID.TileEntitySharing, -1, -1, null, dollId);
        }
    }

    private static readonly FieldInfo DollItems =
        typeof(TEDisplayDoll).GetField("_items", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo DollDyes =
        typeof(TEDisplayDoll).GetField("_dyes", BindingFlags.Instance | BindingFlags.NonPublic);

    // The soul only works from the mannequin's five accessory slots (3..7).
    // It fuels the turn and is consumed with the doll, never copied over.
    internal static bool HasMannequinSoul(TEDisplayDoll doll)
    {
        if (DollItems?.GetValue(doll) is not Item[] items)
            return false;
        int soulType = ModContent.ItemType<MannequinSoul>();
        for (int i = 3; i < 8 && i < items.Length; i++)
            if (!items[i].IsAir && items[i].type == soulType)
                return true;
        return false;
    }

    // Curated palettes for the generated resident: the stats stay at the mod's
    // default rank, the skin comes from the player and the eyes plus the basic
    // clothing are random; the outfit is the one the mannequin wore.
    private static readonly Color[] HairPalette =
    {
        new(170, 95, 55), new(95, 65, 45), new(45, 35, 30), new(185, 155, 95), new(120, 120, 120)
    };
    private static readonly Color[] EyePalette =
    {
        new(80, 110, 125), new(95, 65, 45), new(65, 105, 75), new(105, 80, 115), new(115, 90, 55)
    };
    private static readonly Color[] ShirtPalette =
    {
        new(90, 130, 170), new(140, 95, 85), new(100, 120, 95), new(150, 140, 120), new(120, 95, 135)
    };
    private static readonly Color[] UnderPalette = { new(120, 110, 95), new(150, 150, 140), new(110, 100, 115) };
    private static readonly Color[] PantsPalette = { new(65, 75, 110), new(90, 70, 60), new(70, 90, 75) };
    private static readonly Color[] ShoePalette = { new(90, 65, 45), new(60, 50, 45), new(100, 100, 100) };

    private static ResidentProfile AutoProfile(Player player, TEDisplayDoll doll, int slot)
    {
        ResidentProfile profile = new()
        {
            Name = $"{Language.GetTextValue("Mods.DummyForge.Resident")} {slot + 1:D2}",
            SkinVariant = player.skinVariant,
            Male = player.Male
        };
        profile.Colors[0] = Pick(HairPalette);
        profile.Colors[1] = player.skinColor;
        profile.Colors[2] = Pick(EyePalette);
        profile.Colors[3] = Pick(ShirtPalette);
        profile.Colors[4] = Pick(UnderPalette);
        profile.Colors[5] = Pick(PantsPalette);
        profile.Colors[6] = Pick(ShoePalette);

        // The doll stores eight items: head, torso, legs and five accessory
        // slots. The first three become the resident's outfit; the accessories
        // map onto the wings and trinket slots, skipping the Mannequin Soul
        // that triggered the turn. Anything that does not fit is dropped with
        // the doll, as the mannequin's items are: the resident only ever wears
        // a cosmetic copy.
        Item[] worn = DollItems?.GetValue(doll) as Item[] ?? [];
        Item[] dyes = DollDyes?.GetValue(doll) as Item[] ?? [];
        for (int i = 0; i < 3 && i < worn.Length; i++)
        {
            profile.Vanity[i] = ResidentProfile.CopyAppearance(worn[i]);
            profile.Dyes[i] = i < dyes.Length ? ResidentProfile.CopyAppearance(dyes[i]) : new Item();
        }
        int soulType = ModContent.ItemType<MannequinSoul>();
        for (int i = 3; i < worn.Length; i++)
        {
            Item item = worn[i];
            if (item.IsAir || item.type == soulType)
                continue;
            Item dye = i < dyes.Length ? dyes[i] : new Item();
            int free = Array.FindIndex(profile.Trinkets, trinket => trinket.IsAir);
            if (item.wingSlot > 0 && profile.Wings.IsAir)
            {
                profile.Wings = ResidentProfile.CopyAppearance(item);
                profile.WingsDye = ResidentProfile.CopyAppearance(dye);
            }
            else if (free >= 0)
            {
                profile.Trinkets[free] = ResidentProfile.CopyAppearance(item);
                profile.TrinketDyes[free] = ResidentProfile.CopyAppearance(dye);
            }
        }
        return profile;
    }

    private static Color Pick(Color[] palette) => palette[Main.rand.Next(palette.Length)];

    internal static ForgeResult ResetSlot(Player player, int slot, string id)
    {
        if (!player.active)
            return ForgeResult.WorldRequired;
        if (!CanManage(player))
            return ForgeResult.NotHost;
        if (RateLimited(player.whoAmI))
            return ForgeResult.Busy;
        if (slot < 0 || slot >= Capacity || Slots[slot]?.Id != id)
            return ForgeResult.SlotChanged;

        int npcType = ResidentNPC.GetTypeForSlot(slot);
        Slots[slot] = null;
        NPCBestiaryVisibility(slot, false);
        SyncBestiaryVisibility();
        Main.townNPCCanSpawn[npcType] = false;
        if (WorldGen.prioritizedTownNPCType == npcType)
            WorldGen.prioritizedTownNPCType = 0;
        for (int i = 0; i < Main.maxNPCs; i++)
        {
            NPC npc = Main.npc[i];
            if (!npc.active || npc.type != npcType)
                continue;
            WorldGen.TownManager.KickOut(npc);
            npc.active = false;
            if (Main.netMode == NetmodeID.Server)
                NetMessage.SendData(MessageID.SyncNPC, number: i);
        }
        WorldGen.TownManager.KickOut(ContentSamples.NpcsByNetId[npcType]);
        DummyForgeMod.BroadcastSlot(slot, null);
        return ForgeResult.Reset;
    }

    // Overwrites an existing resident in place: the slot index, the spawned NPC
    // and its house are kept; only the profile data is replaced. The NPC picks
    // up the new profile object through its reference checks (looks, defense,
    // weapon), and the new name reaches clients via the slot broadcast.
    internal static ForgeResult EditSlot(Player player, int slot, string id, ResidentProfile data)
    {
        if (!player.active)
            return ForgeResult.WorldRequired;
        if (!CanManage(player))
            return ForgeResult.NotHost;
        if (RateLimited(player.whoAmI))
            return ForgeResult.Busy;
        if (slot < 0 || slot >= Capacity || Slots[slot]?.Id != id)
            return ForgeResult.SlotChanged;
        if (string.IsNullOrWhiteSpace(ResidentProfile.CleanText(data.Name, ResidentProfile.NameLimit)))
            return ForgeResult.MissingName;
        if (!data.Normalize())
            return ForgeResult.InvalidProfile;

        data.Id = id;
        Slots[slot] = data;
        int npcType = ResidentNPC.GetTypeForSlot(slot);
        for (int i = 0; i < Main.maxNPCs; i++)
        {
            NPC npc = Main.npc[i];
            if (!npc.active || npc.type != npcType || npc.ModNPC is not ResidentNPC resident || resident.ProfileId != id)
                continue;
            npc.GivenName = "";
            resident.ApplyDebuffResistances();
            if (Main.netMode == NetmodeID.Server)
                NetMessage.SendData(MessageID.SyncNPC, number: i);
        }
        DummyForgeMod.BroadcastSlot(slot, data);
        // The bestiary entry of the slot is kept in place, but its rarity stars
        // follow the rank slider: sync now so the change shows without waiting
        // for a world reload or another slot operation.
        SyncBestiaryVisibility();
        return ForgeResult.Edited;
    }
}
