using System;
using System.IO;
using DummyForge.Content.NPCs;
using DummyForge.Config;
using DummyForge.Systems;
using DummyForge.UI;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace DummyForge;

public sealed class DummyForgeMod : Mod
{
    private enum Packet : byte { Create, Reset, Slot, Result, Snapshot, ConfigReset, ConfigResult, ConfigEdit }

    public override void Load()
    {
        for (int slot = 0; slot < ResidentWorld.Capacity; slot++)
            AddContent(new ResidentNPC(slot));
    }

    internal static void RequestCreate(uint request, Point16 forge, ResidentProfile profile)
    {
        if (Main.netMode == NetmodeID.SinglePlayer)
        {
            ForgeResult result = ResidentWorld.Create(Main.LocalPlayer, forge, profile, out int slot);
            ModContent.GetInstance<ForgeInterface>().OnResult(request, result, slot);
            return;
        }
        ModPacket packet = NewPacket(Packet.Create);
        packet.Write(request);
        WriteForge(packet, forge);
        profile.Write(packet);
        packet.Send();
    }

    internal static void RequestReset(uint request, Point16 forge, int slot, string id)
    {
        if (Main.netMode == NetmodeID.SinglePlayer)
        {
            ForgeResult result = ResidentWorld.Reset(Main.LocalPlayer, forge, slot, id);
            ModContent.GetInstance<ForgeInterface>().OnResult(request, result, slot);
            return;
        }
        ModPacket packet = NewPacket(Packet.Reset);
        packet.Write(request);
        WriteForge(packet, forge);
        packet.Write((ushort)slot);
        packet.Write(id);
        packet.Send();
    }

    internal static void RequestSnapshot()
    {
        if (Main.netMode == NetmodeID.MultiplayerClient)
            NewPacket(Packet.Snapshot).Send();
    }

    internal static void RequestConfigReset(uint request, int slot, string id)
    {
        if (Main.gameMenu || !Main.LocalPlayer.active)
        {
            ResidentConfig.RecordResult(request, ForgeResult.WorldRequired, slot);
            return;
        }
        if (!ResidentWorld.CanManage(Main.LocalPlayer))
        {
            ResidentConfig.RecordResult(request, ForgeResult.NotHost, slot);
            return;
        }
        if (Main.netMode == NetmodeID.SinglePlayer)
        {
            ForgeResult result = ResidentWorld.ResetSlot(Main.LocalPlayer, slot, id);
            ResidentConfig.RecordResult(request, result, slot);
            return;
        }
        ModPacket packet = NewPacket(Packet.ConfigReset);
        packet.Write(request);
        packet.Write((ushort)slot);
        packet.Write(id);
        packet.Send();
    }

    internal static void RequestConfigEdit(uint request, int slot, string id, ResidentProfile profile)
    {
        if (Main.gameMenu || !Main.LocalPlayer.active)
        {
            ResidentConfig.RecordResult(request, ForgeResult.WorldRequired, slot);
            return;
        }
        if (!ResidentWorld.CanManage(Main.LocalPlayer))
        {
            ResidentConfig.RecordResult(request, ForgeResult.NotHost, slot);
            return;
        }
        if (Main.netMode == NetmodeID.SinglePlayer)
        {
            ForgeResult result = ResidentWorld.EditSlot(Main.LocalPlayer, slot, id, profile);
            ResidentConfig.RecordResult(request, result, slot);
            return;
        }
        ModPacket packet = NewPacket(Packet.ConfigEdit);
        packet.Write(request);
        packet.Write((ushort)slot);
        packet.Write(id);
        profile.Write(packet);
        packet.Send();
    }

    internal static void BroadcastSlot(int slot, ResidentProfile profile, int toClient = -1)
    {
        if (Main.netMode != NetmodeID.Server)
            return;
        ModPacket packet = NewPacket(Packet.Slot);
        packet.Write((ushort)slot);
        packet.Write(profile != null);
        profile?.Write(packet);
        packet.Send(toClient);
    }

    public override void HandlePacket(BinaryReader reader, int whoAmI)
    {
        Packet kind = (Packet)reader.ReadByte();
        if (Main.netMode == NetmodeID.Server && whoAmI >= 0 && whoAmI < Main.maxPlayers)
        {
            if (kind == Packet.Snapshot && Main.player[whoAmI].active)
            {
                Main.QueueMainThreadAction(() =>
                {
                    for (int slot = 0; slot < ResidentWorld.Capacity; slot++)
                    {
                        ResidentProfile profile = ResidentWorld.Get(slot);
                        // Joining clients start with empty slots, so only occupied
                        // ones need a packet.
                        if (profile != null)
                            BroadcastSlot(slot, profile, whoAmI);
                    }
                });
            }
            else if (kind == Packet.Create)
            {
                uint request = reader.ReadUInt32();
                Point16 forge = ReadForge(reader);
                ResidentProfile profile = ResidentProfile.Read(reader);
                Main.QueueMainThreadAction(() =>
                {
                    ForgeResult result = ResidentWorld.Create(Main.player[whoAmI], forge, profile, out int slot);
                    SendResult(whoAmI, request, result, slot);
                });
            }
            else if (kind == Packet.Reset)
            {
                uint request = reader.ReadUInt32();
                Point16 forge = ReadForge(reader);
                int slot = reader.ReadUInt16();
                string id = reader.ReadString();
                Main.QueueMainThreadAction(() =>
                {
                    ForgeResult result = ResidentWorld.Reset(Main.player[whoAmI], forge, slot, id);
                    SendResult(whoAmI, request, result, slot);
                });
            }
            else if (kind == Packet.ConfigReset)
            {
                uint request = reader.ReadUInt32();
                int slot = reader.ReadUInt16();
                string id = reader.ReadString();
                Main.QueueMainThreadAction(() =>
                {
                    ForgeResult result = ResidentWorld.ResetSlot(Main.player[whoAmI], slot, id);
                    SendResult(whoAmI, request, result, slot, Packet.ConfigResult);
                });
            }
            else if (kind == Packet.ConfigEdit)
            {
                uint request = reader.ReadUInt32();
                int slot = reader.ReadUInt16();
                string id = reader.ReadString();
                ResidentProfile profile = ResidentProfile.Read(reader);
                Main.QueueMainThreadAction(() =>
                {
                    ForgeResult result = ResidentWorld.EditSlot(Main.player[whoAmI], slot, id, profile);
                    SendResult(whoAmI, request, result, slot, Packet.ConfigResult);
                });
            }
        }
        else if (Main.netMode == NetmodeID.MultiplayerClient)
        {
            if (kind == Packet.Slot)
            {
                int slot = reader.ReadUInt16();
                ResidentProfile profile = reader.ReadBoolean() ? ResidentProfile.Read(reader) : null;
                Main.QueueMainThreadAction(() => ResidentWorld.ReceiveSlot(slot, profile));
            }
            else if (kind == Packet.Result)
            {
                uint request = reader.ReadUInt32();
                ForgeResult result = (ForgeResult)reader.ReadByte();
                int slot = reader.ReadInt16();
                Main.QueueMainThreadAction(() => ModContent.GetInstance<ForgeInterface>().OnResult(request, result, slot));
            }
            else if (kind == Packet.ConfigResult)
            {
                uint request = reader.ReadUInt32();
                ForgeResult result = (ForgeResult)reader.ReadByte();
                int slot = reader.ReadInt16();
                Main.QueueMainThreadAction(() => ResidentConfig.RecordResult(request, result, slot));
            }
        }
    }

    private static void SendResult(int player, uint request, ForgeResult result, int slot, Packet kind = Packet.Result)
    {
        ModPacket packet = NewPacket(kind);
        packet.Write(request);
        packet.Write((byte)result);
        packet.Write((short)slot);
        packet.Send(player);
    }

    private static ModPacket NewPacket(Packet kind)
    {
        ModPacket packet = ModContent.GetInstance<DummyForgeMod>().GetPacket();
        packet.Write((byte)kind);
        return packet;
    }

    private static void WriteForge(BinaryWriter writer, Point16 forge)
    {
        writer.Write(forge.X);
        writer.Write(forge.Y);
    }

    private static Point16 ReadForge(BinaryReader reader) => new(reader.ReadInt16(), reader.ReadInt16());
}
