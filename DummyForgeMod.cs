using System;
using System.IO;
using DummyForge.Content.NPCs;
using DummyForge.Config;
using DummyForge.Systems;
using DummyForge.UI;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;

namespace DummyForge;

public sealed class DummyForgeMod : Mod
{
    private enum Packet : byte { Create, Reset, Slot, Result, Snapshot, ConfigReset, ConfigResult, Edit, Transform, TransformResult, TransformEffect }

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

    // Mannequin Soul entry point: single player applies the turn directly.
    // Every other mode forwards the request to the server exactly like the
    // forge's Create/Reset/Edit requests. Clients get the outcome back as a
    // TransformResult packet; the host sees the turn take effect locally.
    internal static void RequestMannequinTransform(Point16 mannequin)
    {
        if (Main.netMode == NetmodeID.SinglePlayer)
        {
            ShowMannequinResult(ResidentWorld.TransformMannequin(Main.LocalPlayer, mannequin), mannequin);
            return;
        }
        ModPacket packet = NewPacket(Packet.Transform);
        WriteForge(packet, mannequin);
        packet.Send();
    }

    // The mannequin turn reports through the chat instead of the forge
    // interface, reusing the same result keys; only the range hint is specific
    // to the doll. The visual turn effect is broadcast separately (see
    // NotifyTransformEffect) so every client plays it exactly once.
    internal static void ShowMannequinResult(ForgeResult result, Point16 mannequin)
    {
        string key = result == ForgeResult.OutOfRange
            ? "Mods.DummyForge.UI.MannequinOutOfRange"
            : $"Mods.DummyForge.UI.{result}";
        Color color = result == ForgeResult.Created ? Color.LimeGreen
            : result == ForgeResult.Busy ? Color.Orange
            : Color.OrangeRed;
        Main.NewText(Language.GetTextValue(key), color);
    }

    // Called by the server right after a successful mannequin turn. Single
    // player plays the effect in place; everywhere else the position is
    // broadcast so every connected client (the requester included) sees the
    // same modest transformation at the spot where the doll stood.
    internal static void NotifyTransformEffect(int x, int y)
    {
        if (Main.netMode == NetmodeID.SinglePlayer)
        {
            MannequinTransformVisuals.Play(new Point16(x, y));
            return;
        }
        if (Main.netMode != NetmodeID.Server)
            return;
        ModPacket packet = NewPacket(Packet.TransformEffect);
        packet.Write((short)x);
        packet.Write((short)y);
        packet.Send();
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

    // Saves an in-place edit of an existing resident. Started from the resident
    // chat ("Modifica"), it mirrors RequestCreate: the result comes back through
    // the Result packet and ForgeInterface.OnResult.
    internal static void RequestEdit(uint request, int slot, string id, ResidentProfile profile)
    {
        if (Main.netMode == NetmodeID.SinglePlayer)
        {
            ForgeResult result = ResidentWorld.EditSlot(Main.LocalPlayer, slot, id, profile);
            ModContent.GetInstance<ForgeInterface>().OnResult(request, result, slot);
            return;
        }
        ModPacket packet = NewPacket(Packet.Edit);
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
            else if (kind == Packet.Edit)
            {
                uint request = reader.ReadUInt32();
                int slot = reader.ReadUInt16();
                string id = reader.ReadString();
                ResidentProfile profile = ResidentProfile.Read(reader);
                Main.QueueMainThreadAction(() =>
                {
                    ForgeResult result = ResidentWorld.EditSlot(Main.player[whoAmI], slot, id, profile);
                    SendResult(whoAmI, request, result, slot);
                });
            }
            else if (kind == Packet.Transform)
            {
                Point16 mannequin = ReadForge(reader);
                Main.QueueMainThreadAction(() =>
                    SendMannequinResult(whoAmI, ResidentWorld.TransformMannequin(Main.player[whoAmI], mannequin), mannequin));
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
            else if (kind == Packet.TransformResult)
            {
                ForgeResult result = (ForgeResult)reader.ReadByte();
                Point16 mannequin = ReadForge(reader);
                Main.QueueMainThreadAction(() => ShowMannequinResult(result, mannequin));
            }
            else if (kind == Packet.TransformEffect)
            {
                short x = reader.ReadInt16();
                short y = reader.ReadInt16();
                Main.QueueMainThreadAction(() => MannequinTransformVisuals.Play(new Point16(x, y)));
            }
        }
    }

    private static void SendMannequinResult(int player, ForgeResult result, Point16 mannequin)
    {
        ModPacket packet = NewPacket(Packet.TransformResult);
        packet.Write((byte)result);
        WriteForge(packet, mannequin);
        packet.Send(player);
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
