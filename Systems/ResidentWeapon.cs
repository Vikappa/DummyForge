using System;
using System.Collections.Generic;
using DummyForge.Content.NPCs;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace DummyForge.Systems;

/// <summary>One actual item and its isolated combat owner, for one resident.</summary>
internal sealed class ResidentWeapon
{
    private readonly HashSet<Projectile> _projectiles = new();
    private int _ammoType;
    private bool _idlePrepared;

    internal Item Item { get; }
    internal Player Owner { get; }
    internal int AttackType { get; }
    internal int AttackTime { get; private set; }
    internal int UseTime { get; private set; }
    internal int Range { get; }
    internal bool Summon { get; }
    internal bool Enabled { get; private set; } = true;
    internal bool HasThreat { get; set; }
    internal int TargetIndex { get; set; } = -1;
    internal Vector2 Aim { get; set; }
    internal int ActiveSummons { get; private set; }
    internal bool HasHeldProjectile { get; private set; }

    internal ResidentWeapon(ResidentProfile profile)
    {
        Item = ResidentProfile.CopyAppearance(profile.Weapon);
        // Vanilla summons read Item.damage directly when caching originalDamage.
        // Set only the resident's private instance, never the linked item.
        Item.damage = profile.BaseAttack;
        Owner = new Player { whoAmI = Main.maxPlayers, active = true };
        Owner.inventory[0] = Item;
        Owner.selectedItem = 0;
        Owner.statMana = Owner.statManaMax2 = 200;
        Owner.statLife = Owner.statLifeMax2 = 250;
        Owner.direction = 1;
        Projectile sample = Item.shoot > ProjectileID.None && ContentSamples.ProjectilesByType.TryGetValue(Item.shoot, out var projectile)
            ? projectile : null;
        bool whip = sample != null && (ProjectileID.Sets.IsAWhip[sample.type] || sample.aiStyle == ProjAIStyleID.Whip);
        Summon = Item.sentry || sample?.minion == true || sample?.sentry == true ||
            (!whip && Item.CountsAsClass(DamageClass.Summon));
        bool contactMelee = !Item.noMelee && (Item.useStyle == ItemUseStyleID.Swing || Item.useStyle == ItemUseStyleID.Thrust);
        AttackType = contactMelee || Item.shoot <= ProjectileID.None && Item.useAmmo == AmmoID.None ? 3 :
            Summon || Item.CountsAsClass(DamageClass.Magic) ? 2 : Item.useStyle == ItemUseStyleID.Shoot ? 1 : 0;
        bool thrust = Item.useStyle is ItemUseStyleID.Thrust or ItemUseStyleID.Rapier || sample?.aiStyle == ProjAIStyleID.Spear || sample?.aiStyle == ProjAIStyleID.ShortSword;
        Range = thrust ? Math.Clamp((int)(Math.Max(Item.width, Item.height) * Item.scale) + 32, 48, 180) :
            whip ? Math.Clamp((int)(Item.shootSpeed * Item.useAnimation), 80, 320) :
            AttackType == 3 && Item.shoot <= ProjectileID.None ? Math.Clamp((int)(Math.Max(Item.width, Item.height) * Item.scale) + 32, 48, 180) : 480;
        AttackTime = Math.Max(1, Item.useAnimation);
        UseTime = Math.Max(1, Item.useTime);
    }

    internal void UpdatePose(NPC npc, int animation)
    {
        Owner.active = npc.active;
        Owner.dead = npc.life <= 0;
        Owner.statLife = npc.life;
        Owner.statLifeMax2 = npc.lifeMax;
        Owner.position = npc.Bottom - new Vector2(Owner.width / 2f, Owner.height);
        Owner.velocity = npc.velocity;
        Owner.gfxOffY = npc.gfxOffY;
        Owner.direction = npc.direction < 0 ? -1 : 1;
        Owner.gravDir = 1f;
        Owner.selectedItem = 0;
        Owner.inventory[0] = Item;
        Owner.MinionAttackTargetNPC = TargetIndex;
        Owner.itemAnimation = Math.Max(0, animation);
        Owner.itemAnimationMax = AttackTime;
        Owner.itemTimeMax = UseTime;
        Owner.itemTime = animation > 0 ? (animation - 1) % UseTime + 1 : 0;
        Owner.controlUseItem = animation > 0 || Item.channel && HasThreat;
        Owner.channel = Item.channel && HasThreat;
        Owner.releaseUseItem = !Owner.controlUseItem;
        Vector2 direction = (Aim - Owner.MountedCenter).SafeNormalize(new Vector2(Owner.direction, 0));
        Owner.itemRotation = MathF.Atan2(direction.Y * Owner.direction, direction.X * Owner.direction);
        Owner.itemLocation = Owner.MountedCenter + direction * 8f;
        Owner.SetCompositeArmFront(true, Player.CompositeArmStretchAmount.Full, direction.ToRotation() - MathHelper.PiOver2);
    }

    internal void Track(Projectile projectile) => _projectiles.Add(projectile);

    internal void UpdateCounts(ResidentNPC resident)
    {
        Array.Clear(Owner.ownedProjectileCounts);
        ActiveSummons = 0;
        HasHeldProjectile = false;
        Owner.numMinions = 0;
        Owner.slotsMinions = 0f;
        _projectiles.RemoveWhere(p => !p.active || !p.GetGlobalProjectile<ResidentProjectile>().BelongsTo(resident));
        foreach (Projectile p in _projectiles)
        {
            if (p.type >= 0 && p.type < Owner.ownedProjectileCounts.Length)
            {
                Owner.ownedProjectileCounts[p.type]++;
            }
            if (p.minion || p.sentry)
                ActiveSummons++;
            if (p.minion)
            {
                Owner.numMinions++;
                Owner.slotsMinions += p.minionSlots;
            }
            if (p.type == Item.shoot && (Item.channel || Item.noUseGraphic) || p.ownerHitCheck)
                HasHeldProjectile = true;
        }
    }

    internal bool NeedsUpdate(NPC npc, bool attacking)
    {
        if (HasThreat || attacking || _projectiles.Count > 0 ||
            Array.Exists(npc.buffTime, time => time > 0) || Array.Exists(Owner.buffTime, time => time > 0))
        {
            _idlePrepared = false;
            return true;
        }
        if (_idlePrepared)
            return false;
        _idlePrepared = true;
        return true;
    }

    internal void Prepare(ResidentNPC resident)
    {
        // Run only buff processing on the private owner, never Player.Update or
        // ItemCheck, which also process movement, inventory, blocks and networking.
        Owner.ResetEffects();
        UpdateCounts(resident);
        NPC npc = resident.NPC;
        for (int i = 0; i < npc.buffType.Length; i++)
        {
            int buff = npc.buffType[i];
            if (buff > 0 && npc.buffTime[i] > 0)
                Owner.AddBuff(buff, npc.buffTime[i], quiet: true);
        }
        if (Summon && Item.buffType > 0 && (HasThreat || ActiveSummons > 0))
            Owner.AddBuff(Item.buffType, 2, quiet: true);
        PlayerLoader.PreUpdateBuffs(Owner);
        Owner.UpdateBuffs(Main.maxPlayers);
        PlayerLoader.PostUpdateBuffs(Owner);
        // Projectile.Update counts each minion as it runs, just as the real
        // player update does. Starting with existing totals would kill a full
        // minion slot a second time on the next projectile update.
        Owner.numMinions = 0;
        Owner.slotsMinions = 0f;
    }

    internal void UpdateTiming()
    {
        AttackTime = Math.Max(1, CombinedHooks.TotalAnimationTime(Item.useAnimation, Owner, Item));
        UseTime = Math.Max(1, CombinedHooks.TotalUseTime(Item.useTime, Owner, Item));
    }

    internal void ApplyTiming(int animation, int useTime)
    {
        AttackTime = Math.Max(1, animation);
        UseTime = Math.Max(1, useTime);
    }

    internal bool EnsureAmmo()
    {
        if (Item.useAmmo == AmmoID.None)
            return true;
        if (_ammoType > 0 && Owner.inventory[54].type == _ammoType && Owner.inventory[54].stack > 0)
            return true;

        // AmmoID generally points at the standard ammunition item. For a modded
        // ammo category, use the first compatible registered ammo sample instead.
        if (ContentSamples.ItemsByType.TryGetValue(Item.useAmmo, out Item defaultAmmo) && TryAmmo(defaultAmmo))
            return true;
        foreach (var (_, sample) in ContentSamples.ItemsByType)
            if (TryAmmo(sample))
                return true;
        return !ItemLoader.NeedsAmmo(Item, Owner);
    }

    private bool TryAmmo(Item ammo)
    {
        if (ammo.IsAir || ammo.ammo != Item.useAmmo || !ItemLoader.CanChooseAmmo(Item, ammo, Owner))
            return false;
        Item copy = ammo.Clone();
        copy.damage = 0; // PickAmmo adds ammo damage on top of the selected base attack.
        copy.stack = Math.Max(1, copy.maxStack);
        Owner.inventory[54] = copy;
        _ammoType = copy.type;
        return true;
    }

    internal bool CanFire => HasThreat && Enabled && (!Summon || ActiveSummons == 0) && !HasHeldProjectile && !Owner.noItems &&
        !Owner.CCed && (Item.mana <= 0 || !Owner.silence);

    internal void ApplyOwnerBuffsTo(NPC npc)
    {
        // Weapon effects which add buffs to their user also reach the real NPC.
        // Summoning buffs belong to the isolated owner which maintains its minions.
        for (int i = 0; i < Owner.buffType.Length; i++)
        {
            int buff = Owner.buffType[i];
            if (buff <= 0 || Owner.buffTime[i] <= 0 || Summon && buff == Item.buffType)
                continue;
            int existing = npc.FindBuffIndex(buff);
            if (existing < 0 || npc.buffTime[existing] + 1 < Owner.buffTime[i])
                npc.AddBuff(buff, Owner.buffTime[i]);
        }
    }

    internal void Disable() => Enabled = false;
}
