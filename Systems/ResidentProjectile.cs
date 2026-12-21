using System.IO;
using DummyForge.Content.NPCs;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace DummyForge.Systems;

/// <summary>Networked provenance for projectiles fired by a resident rather than a real player.</summary>
public sealed class ResidentProjectile : GlobalProjectile
{
    private int _npcIndex = -1;
    private string _profileId = "";
    internal bool IsResident => _npcIndex >= 0;
    public override bool InstancePerEntity => true;

    // Empty slots and partially initialized projectiles have no global instances.
    internal static ResidentProjectile From(Projectile projectile)
    {
        if (projectile.type <= ProjectileID.None || !projectile.TryGetGlobalProjectile(out ResidentProjectile marker))
            return null;
        return marker.IsResident ? marker : null;
    }

    public override void SetDefaults(Projectile projectile)
    {
        _npcIndex = -1;
        _profileId = "";
    }

    public override void OnSpawn(Projectile projectile, IEntitySource source)
    {
        ResidentNPC resident = ResidentCombatSystem.CurrentResident;
        if (resident == null && source is EntitySource_Parent parent)
        {
            if (parent.Entity is NPC npc)
                resident = npc.ModNPC as ResidentNPC;
            else if (parent.Entity is Projectile previous)
                resident = From(previous)?.Resolve();
        }
        if (resident == null || projectile.owner != Main.maxPlayers || resident.CombatWeapon == null)
            return;
        _npcIndex = resident.NPC.whoAmI;
        _profileId = resident.ProfileId;
        Mark(projectile);
        resident.CombatWeapon.Track(projectile);
        ResidentCombatSystem.Track(projectile);
    }

    private static void Mark(Projectile projectile)
    {
        projectile.npcProj = true;
        projectile.noDropItem = true;
        projectile.hostile = false;
    }

    internal bool BelongsTo(ResidentNPC resident) => IsResident && resident.NPC.whoAmI == _npcIndex &&
        resident.ProfileId == _profileId;

    internal ResidentNPC Resolve()
    {
        if (_npcIndex < 0 || _npcIndex >= Main.maxNPCs)
            return null;
        NPC npc = Main.npc[_npcIndex];
        if (!npc.active || npc.ModNPC is not ResidentNPC resident || !BelongsTo(resident))
            return null;
        return resident;
    }

    public override void SendExtraAI(Projectile projectile, BitWriter bitWriter, BinaryWriter binaryWriter)
    {
        bitWriter.WriteBit(IsResident);
        if (IsResident)
        {
            binaryWriter.Write((ushort)_npcIndex);
            binaryWriter.Write(_profileId);
        }
    }

    public override void ReceiveExtraAI(Projectile projectile, BitReader bitReader, BinaryReader binaryReader)
    {
        if (!bitReader.ReadBit())
        {
            _npcIndex = -1;
            _profileId = "";
            return;
        }
        _npcIndex = binaryReader.ReadUInt16();
        _profileId = binaryReader.ReadString();
        Mark(projectile);
        // The network receiver can run off the game thread. The next update
        // registers this projectile with its owner's main-thread collections.
    }

    public override bool? CanHitNPC(Projectile projectile, NPC target) =>
        IsResident && (target.friendly || target.townNPC) ? false : null;
    public override bool CanHitPvp(Projectile projectile, Player target) => !IsResident;
    public override bool CanHitPlayer(Projectile projectile, Player target) => !IsResident;

    public override void ModifyHitNPC(Projectile projectile, NPC target, ref NPC.HitModifiers modifiers)
    {
        if (IsResident && projectile.DamageType.UseStandardCritCalcs && Main.rand.Next(100) < projectile.CritChance)
            modifiers.SetCrit();
    }

    public override void OnKill(Projectile projectile, int timeLeft)
    {
        if (IsResident)
            ResidentCombatSystem.Untrack(projectile);
    }
}

public sealed class ResidentUnlimitedAmmo : GlobalItem
{
    public override bool CanConsumeAmmo(Item weapon, Item ammo, Player player) =>
        !ResidentCombatSystem.IsVirtualOwner(player);
}
