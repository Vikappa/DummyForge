using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DummyForge.Content.NPCs;
using DummyForge.Content.Tiles;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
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
                Slots[slot] = ResidentProfile.Load(entry);
        }
    }

    internal static void ReceiveSlot(int slot, ResidentProfile profile)
    {
        if (slot >= 0 && slot < Capacity)
            Slots[slot] = profile;
    }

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
        int index = NPC.NewNPC(new EntitySource_TileInteraction(player, forge.X, forge.Y),
            home.X * 16 + 8, home.Y * 16, npcType);
        if (index >= Main.maxNPCs || !Main.npc[index].active || Main.npc[index].type != npcType)
        {
            Slots[available] = null;
            return ForgeResult.NoNpcCapacity;
        }

        NPC npc = Main.npc[index];
        npc.GivenName = data.Name;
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

    internal static ForgeResult Reset(Player player, Point16 forge, int slot, string id)
    {
        if (!CanManage(player))
            return ForgeResult.NotHost;
        if (!ForgeTile.CanUse(player, forge))
            return ForgeResult.OutOfRange;
        return ResetSlot(player, slot, id);
    }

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
            npc.GivenName = data.Name;
            if (Main.netMode == NetmodeID.Server)
                NetMessage.SendData(MessageID.SyncNPC, number: i);
        }
        DummyForgeMod.BroadcastSlot(slot, data);
        return ForgeResult.Edited;
    }
}
