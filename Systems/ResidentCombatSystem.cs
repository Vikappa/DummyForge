using System;
using System.Collections.Generic;
using System.Reflection;
using DummyForge.Content.NPCs;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;

namespace DummyForge.Systems;

/// <summary>
/// Adapts the native town-NPC attack event to Terraria's item shooting pipeline.
/// The final player slot (255) is reserved by Terraria for NPC projectiles. Each
/// resident has its own private Player instance temporarily bound to that slot
/// while its weapon or projectiles execute. Real player slots are never replaced.
/// </summary>
public sealed class ResidentCombatSystem : ModSystem
{
    private const int VirtualOwner = Main.maxPlayers;
    private static readonly HashSet<Projectile> Projectiles = new();
    private static Action<Player, int, Item, int> _shoot;
    private static Action<Player, Item, Rectangle, int, float, int, int, int> _onHitEffects;
    private static ModPlayer _calamityPlayer;
    private static FieldInfo _calamityMouseWorld;
    [ThreadStatic] private static ResidentNPC _currentResident;
    [ThreadStatic] private static Player _currentOwner;
    [ThreadStatic] private static bool _firing;
    [ThreadStatic] private static int _firstShot;
    [ThreadStatic] private static NPC _meleeTarget;
    [ThreadStatic] private static int? _skippedHit;

    internal static ResidentNPC CurrentResident => _currentResident;
    internal static bool IsVirtualOwner(Player player) => ReferenceEquals(player, _currentOwner);
    internal static void Track(Projectile projectile) => Projectiles.Add(projectile);
    internal static void Untrack(Projectile projectile) => Projectiles.Remove(projectile);

    public override void Load()
    {
        // tML exposes the town-NPC hooks publicly, but the complete vanilla
        // firing routine (shotgun patterns, launchers, minions, spears, etc.) is
        // private. Bind its exact 1.4.4 signature once, rather than duplicating it.
        MethodInfo method = typeof(Player).GetMethod("ItemCheck_Shoot", BindingFlags.Instance | BindingFlags.NonPublic,
            null, new[] { typeof(int), typeof(Item), typeof(int) }, null);
        _shoot = method?.CreateDelegate<Action<Player, int, Item, int>>();
        MethodInfo hitEffects = typeof(Player).GetMethod("ApplyNPCOnHitEffects", BindingFlags.Instance | BindingFlags.NonPublic,
            null, new[] { typeof(Item), typeof(Rectangle), typeof(int), typeof(float), typeof(int), typeof(int), typeof(int) }, null);
        _onHitEffects = hitEffects?.CreateDelegate<Action<Player, Item, Rectangle, int, float, int, int, int>>();
        if (_shoot == null)
            Mod.Logger.Warn("Native item shooting routine unavailable. Residents will use the public item shooting hooks.");
        On_Projectile.NewProjectile_IEntitySource_float_float_float_float_int_int_float_int_float_float_float += NewProjectile;
        On_Projectile.Update += UpdateProjectile;
        On_Projectile.Kill += KillProjectile;
        On_Projectile.Damage += DamageProjectile;
        On_Projectile.TryGetOwner += TryGetProjectileOwner;
        On_Projectile.ExplodeTiles += ExplodeTiles;
        On_NetMessage.SendData += SendData;
        On_NPC.AI_007_TownEntities += TownAI;
        On_NPC.StrikeNPCNoInteraction += StrikeNPC;
        On_NPC.GetIncomingStrikeModifiers += StrikeModifiers;
        On_NPC.StrikeNPC_HitInfo_bool_bool += HitNPC;
        if (!Main.dedServ)
        {
            On_Main.DrawProj += DrawProjectile;
            On_Main.DrawProjDirect += DrawProjectileDirect;
        }
    }

    public override void PostSetupContent()
    {
        // Calamity's weapon frame/shot hooks use a per-player mouseWorld field.
        // Set it on the private owner only when the optional mod is present.
        if (ModContent.TryFind<ModPlayer>("CalamityMod/CalamityPlayer", out var player))
        {
            FieldInfo field = player.GetType().GetField("mouseWorld", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (field?.FieldType == typeof(Vector2))
            {
                _calamityPlayer = player;
                _calamityMouseWorld = field;
            }
        }
    }

    public override void ClearWorld() => Projectiles.Clear();

    public override void PreUpdateNPCs() => Projectiles.RemoveWhere(p => !p.active || ResidentProjectile.From(p) == null);

    public override void Unload()
    {
        On_Projectile.NewProjectile_IEntitySource_float_float_float_float_int_int_float_int_float_float_float -= NewProjectile;
        On_Projectile.Update -= UpdateProjectile;
        On_Projectile.Kill -= KillProjectile;
        On_Projectile.Damage -= DamageProjectile;
        On_Projectile.TryGetOwner -= TryGetProjectileOwner;
        On_Projectile.ExplodeTiles -= ExplodeTiles;
        On_NetMessage.SendData -= SendData;
        On_NPC.AI_007_TownEntities -= TownAI;
        On_NPC.StrikeNPCNoInteraction -= StrikeNPC;
        On_NPC.GetIncomingStrikeModifiers -= StrikeModifiers;
        On_NPC.StrikeNPC_HitInfo_bool_bool -= HitNPC;
        if (!Main.dedServ)
        {
            On_Main.DrawProj -= DrawProjectile;
            On_Main.DrawProjDirect -= DrawProjectileDirect;
        }
        Projectiles.Clear();
        _shoot = null;
        _onHitEffects = null;
        _calamityPlayer = null;
        _calamityMouseWorld = null;
    }

    internal static void AimPlayer(Player player, Vector2 target)
    {
        if (_calamityPlayer != null && player.TryGetModPlayer(_calamityPlayer, out ModPlayer local))
            _calamityMouseWorld.SetValue(local, target);
    }

    /// <summary>Bind only the reserved NPC slot and restore all globals in finally.</summary>
    internal ref struct OwnerScope
    {
        private readonly ResidentNPC _previousResident;
        private readonly Player _previousOwner;
        private readonly Player _previousSlot;
        private readonly int _previousLocal, _mouseX, _mouseY, _previousLife;
        private readonly int _tileRangeX, _tileRangeY;
        private readonly ResidentNPC _resident;
        private readonly Player _owner;
        private readonly Main.CurrentPlayerOverride _override;
        private readonly List<(Projectile Projectile, int Owner, int Identity)> _aliases;
        private bool _active;

        internal OwnerScope(ResidentNPC resident, Player owner = null, bool isolate = false)
        {
            owner ??= resident.CombatWeapon.Owner;
            _resident = resident;
            _owner = owner;
            _previousLife = owner.statLife;
            _previousResident = _currentResident;
            _previousOwner = _currentOwner;
            _previousSlot = Main.player[VirtualOwner];
            _previousLocal = Main.myPlayer;
            // ResetEffects resets the local player's global building reach.
            _tileRangeX = Player.tileRangeX;
            _tileRangeY = Player.tileRangeY;
            _mouseX = Main.mouseX;
            _mouseY = Main.mouseY;
            _override = new Main.CurrentPlayerOverride(owner);
            _active = true;
            try
            {
                _currentResident = resident;
                _currentOwner = owner;
                owner.whoAmI = VirtualOwner;
                Main.player[VirtualOwner] = owner;
                if (Main.netMode == NetmodeID.SinglePlayer)
                    Main.myPlayer = VirtualOwner;
                Vector2 aim = resident.CombatWeapon.Aim;
                Main.mouseX = (int)(aim.X - Main.screenPosition.X);
                Main.mouseY = (int)(aim.Y - Main.screenPosition.Y);
                AimPlayer(owner, aim);

                // Native routines group minions and holdouts by projectile owner.
                // Isolate this resident during those searches and restore owners
                // immediately afterwards. Sync still uses the real NPC owner.
                if (isolate && _previousResident != resident)
                {
                    int alias = VirtualOwner - 1;
                    while (alias > 0 && Main.player[alias]?.active == true)
                        alias--;
                    foreach (Projectile p in Projectiles)
                    {
                        if (!p.active || ResidentProjectile.From(p) is not { } marker)
                            continue;
                        bool own = marker.BelongsTo(resident);
                        int desired = own ? VirtualOwner : alias;
                        if (p.owner == desired)
                            continue;
                        _aliases ??= new();
                        _aliases.Add((p, p.owner, p.identity));
                        p.owner = desired;
                    }
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            if (!_active)
                return;
            _active = false;
            if (_aliases != null)
                foreach (var (projectile, owner, identity) in _aliases)
                    if (projectile.identity == identity && ResidentProjectile.From(projectile) != null)
                        projectile.owner = owner;
            Main.mouseX = _mouseX;
            Main.mouseY = _mouseY;
            Main.player[VirtualOwner] = _previousSlot;
            Main.myPlayer = _previousLocal;
            Player.tileRangeX = _tileRangeX;
            Player.tileRangeY = _tileRangeY;
            _currentOwner = _previousOwner;
            _currentResident = _previousResident;
            _override.Dispose();
            // A native lifesteal projectile heals its virtual owner. Transfer
            // the actual healing to the town NPC once, after restoring globals.
            if (Main.netMode != NetmodeID.MultiplayerClient && _previousResident != _resident &&
                _resident.NPC.active && ReferenceEquals(_resident.CombatWeapon?.Owner, _owner) && _owner.statLife > _previousLife)
            {
                int healed = Math.Min(_owner.statLife - _previousLife, _resident.NPC.lifeMax - _resident.NPC.life);
                if (healed > 0)
                {
                    _resident.NPC.life += healed;
                    _resident.NPC.HealEffect(healed);
                    _resident.NPC.netUpdate = true;
                }
            }
        }
    }

    private static int NewProjectile(On_Projectile.orig_NewProjectile_IEntitySource_float_float_float_float_int_int_float_int_float_float_float orig,
        IEntitySource source, float x, float y, float vx, float vy, int type, int damage, float knockback, int owner,
        float ai0, float ai1, float ai2)
    {
        // The native town AI chose this aim, damage, firing tick and attack state.
        // Replace just its firing operation with the actual item firing routine.
        if (!_firing && source is EntitySource_Parent { Entity: NPC npc } && npc.ModNPC is ResidentNPC resident &&
            resident.CombatWeapon != null && resident.IsAttacking && Main.netMode != NetmodeID.MultiplayerClient)
            return Fire(resident, damage);

        ResidentNPC sourceResident = _currentResident;
        if (sourceResident != null && source is EntitySource_Parent { Entity: NPC unrelated } && unrelated != sourceResident.NPC)
            return orig(source, x, y, vx, vy, type, damage, knockback, owner, ai0, ai1, ai2);
        if (sourceResident == null && source is EntitySource_Parent { Entity: Projectile parent })
            sourceResident = ResidentProjectile.From(parent)?.Resolve();
        if (sourceResident == null)
            return orig(source, x, y, vx, vy, type, damage, knockback, owner, ai0, ai1, ai2);

        // Never evict another projectile when the shared projectile pool is full.
        bool free = false;
        for (int i = 0; i < Main.maxProjectiles; i++)
            if (!Main.projectile[i].active) { free = true; break; }
        if (!free || type <= ProjectileID.None || type >= ProjectileLoader.ProjectileCount)
            return Main.maxProjectiles;
        using var scope = _currentResident == sourceResident ? default(OwnerScope) : new OwnerScope(sourceResident);
        // Projectile.OnSpawn marks it before the native projectile sync runs.
        int index = orig(source, x, y, vx, vy, type, damage, knockback, VirtualOwner, ai0, ai1, ai2);
        if (_firing && _firstShot == Main.maxProjectiles && index >= 0 && index < Main.maxProjectiles)
            _firstShot = index;
        return index;
    }

    internal static int Fire(ResidentNPC resident, int damage)
    {
        ResidentWeapon weapon = resident.CombatWeapon;
        if (Main.netMode == NetmodeID.MultiplayerClient || weapon == null || !weapon.CanFire)
            return Main.maxProjectiles;
        if (!resident.TryAimAtEnemy())
            return Main.maxProjectiles;
        using var scope = new OwnerScope(resident, isolate: true);
        bool previousFiring = _firing;
        int previousFirstShot = _firstShot;
        _firing = true;
        _firstShot = Main.maxProjectiles;
        try
        {
            if (!weapon.EnsureAmmo() || weapon.AttackType != 3 && !CombinedHooks.CanUseItem(weapon.Owner, weapon.Item))
                return Main.maxProjectiles;
            if (weapon.AttackType != 3)
                ItemLoader.UseItem(weapon.Item, weapon.Owner);
            if (_shoot != null)
                _shoot(weapon.Owner, VirtualOwner, weapon.Item, damage);
            else
                FallbackShoot(weapon, weapon.Aim - weapon.Owner.MountedCenter, damage);
            if (_firstShot < Main.maxProjectiles)
                resident.NotifyWeaponUse();
            return _firstShot;
        }
        catch (Exception ex)
        {
            resident.Mod.Logger.Warn($"Resident could not use {weapon.Item.Name}; the weapon is disabled for this resident's current life.", ex);
            weapon.Disable();
            return _firstShot;
        }
        finally
        {
            _firing = previousFiring;
            _firstShot = previousFirstShot;
        }
    }

    private static void FallbackShoot(ResidentWeapon weapon, Vector2 velocity, int damage)
    {
        Item item = weapon.Item;
        Player owner = weapon.Owner;
        int type = item.shoot, ammo = 0;
        float speed = item.shootSpeed, knockback = item.knockBack;
        if (item.useAmmo > 0 && !owner.PickAmmo(item, out type, out speed, out damage, out knockback, out ammo, dontConsume: true))
            return;
        Vector2 position = owner.MountedCenter;
        velocity = velocity.SafeNormalize(new Vector2(owner.direction, 0)) * speed;
        CombinedHooks.ModifyShootStats(owner, item, ref position, ref velocity, ref type, ref damage, ref knockback);
        var source = new EntitySource_ItemUse_WithAmmo(owner, item, ammo);
        if (CombinedHooks.Shoot(owner, item, source, position, velocity, type, damage, knockback))
            Projectile.NewProjectile(source, position, velocity, type, damage, knockback, VirtualOwner);
    }

    private static bool TryResident(Projectile projectile, out ResidentNPC resident)
    {
        resident = null;
        if (!projectile.npcProj || ResidentProjectile.From(projectile) is not { } marker)
            return false;
        resident = marker.Resolve();
        if (resident?.CombatWeapon != null)
        {
            resident.CombatWeapon.Track(projectile);
            Track(projectile);
        }
        return true;
    }

    private static bool IsBasicShot(Projectile projectile) =>
        projectile.type is ProjectileID.Bullet or ProjectileID.WoodenArrowFriendly;

    private static bool OwnerDependent(Projectile projectile, ResidentWeapon weapon) =>
        projectile.minion || projectile.sentry || weapon.Item.channel || weapon.Item.noUseGraphic || projectile.ModProjectile != null;

    private static void Retire(Projectile projectile)
    {
        if (Main.netMode == NetmodeID.MultiplayerClient)
            return;
        projectile.active = false;
        Untrack(projectile);
        if (Main.netMode == NetmodeID.Server)
            NetMessage.SendData(MessageID.KillProjectile, number: projectile.identity, number2: VirtualOwner);
    }

    private static void UpdateProjectile(On_Projectile.orig_Update orig, Projectile projectile, int index)
    {
        // Terraria calls Update for every slot, even before SetDefaults.
        // Leave the common ballistic AI to vanilla. Damage still runs under
        // the correct owner in single player, where Terraria checks myPlayer.
        if (!projectile.active || !projectile.npcProj || IsBasicShot(projectile) ||
            !TryResident(projectile, out ResidentNPC resident))
        {
            orig(projectile, index);
            return;
        }
        if (resident?.CombatWeapon is not { } weapon)
        {
            Retire(projectile);
            return;
        }
        if (Main.netMode != NetmodeID.MultiplayerClient && (projectile.minion || projectile.sentry || weapon.Item.channel) && !weapon.HasThreat)
        {
            Retire(projectile);
            return;
        }
        using var scope = new OwnerScope(resident, isolate: OwnerDependent(projectile, weapon));
        try { orig(projectile, index); }
        catch (Exception ex)
        {
            resident.Mod.Logger.Warn($"Resident projectile {projectile.type} could not run its AI.", ex);
            Retire(projectile);
        }
    }

    private static void KillProjectile(On_Projectile.orig_Kill orig, Projectile projectile)
    {
        if (!TryResident(projectile, out ResidentNPC resident)) { orig(projectile); return; }
        if (resident?.CombatWeapon == null) { Retire(projectile); return; }
        using var scope = _currentResident == resident ? default(OwnerScope) : new OwnerScope(resident, isolate: true);
        orig(projectile);
    }

    private static bool TryGetProjectileOwner(On_Projectile.orig_TryGetOwner orig, Projectile projectile, out Player player)
    {
        // tML normally excludes town projectiles from player-specific hooks.
        // The private owner is valid while this particular resident is executing.
        if (_currentResident != null && ResidentProjectile.From(projectile)?.BelongsTo(_currentResident) == true)
        {
            player = _currentOwner;
            return true;
        }
        return orig(projectile, out player);
    }

    private static void DamageProjectile(On_Projectile.orig_Damage orig, Projectile projectile)
    {
        if (!TryResident(projectile, out ResidentNPC resident)) { orig(projectile); return; }
        if (resident?.CombatWeapon == null) { Retire(projectile); return; }
        using var scope = _currentResident == resident ? default(OwnerScope) : new OwnerScope(resident, isolate: true);
        orig(projectile);
    }

    private static void ExplodeTiles(On_Projectile.orig_ExplodeTiles orig, Projectile projectile, Vector2 compareSpot,
        int radius, int minI, int maxI, int minJ, int maxJ, bool wallSplode)
    {
        if (ResidentProjectile.From(projectile) == null)
            orig(projectile, compareSpot, radius, minI, maxI, minJ, maxJ, wallSplode);
    }

    private static void DrawProjectile(On_Main.orig_DrawProj orig, Main self, int index)
    {
        Projectile projectile = Main.projectile[index];
        if (IsBasicShot(projectile) || !TryResident(projectile, out ResidentNPC resident)) { orig(self, index); return; }
        if (resident?.CombatWeapon == null) return;
        using var scope = _currentResident == resident ? default(OwnerScope) : new OwnerScope(resident);
        orig(self, index);
    }

    private static void DrawProjectileDirect(On_Main.orig_DrawProjDirect orig, Main self, Projectile projectile)
    {
        if (IsBasicShot(projectile) || !TryResident(projectile, out ResidentNPC resident)) { orig(self, projectile); return; }
        if (resident?.CombatWeapon == null) return;
        using var scope = _currentResident == resident ? default(OwnerScope) : new OwnerScope(resident);
        orig(self, projectile);
    }

    private static void SendData(On_NetMessage.orig_SendData orig, int msgType, int remoteClient, int ignoreClient,
        NetworkText text, int number, float number2, float number3, float number4, int number5, int number6, int number7)
    {
        // ItemCheck_Shoot also sends real-player control and animation packets.
        // Slot 255 is not a real player; only NPC/projectile updates belong on the wire.
        if (_currentResident != null && number == VirtualOwner && msgType is 4 or 5 or 12 or 13 or 14 or 16 or 30 or 36 or 41 or 42 or 45 or 50)
            return;
        if (_currentResident != null && msgType == MessageID.DamageNPC && number == _skippedHit)
        {
            _skippedHit = null;
            return;
        }
        if (msgType == MessageID.SyncProjectile && number >= 0 && number < Main.maxProjectiles &&
            Main.projectile[number] is { npcProj: true } p && p.owner != VirtualOwner && ResidentProjectile.From(p) != null)
        {
            int previous = p.owner;
            p.owner = VirtualOwner;
            try { orig(msgType, remoteClient, ignoreClient, text, number, number2, number3, number4, number5, number6, number7); }
            finally { p.owner = previous; }
            return;
        }
        orig(msgType, remoteClient, ignoreClient, text, number, number2, number3, number4, number5, number6, number7);
    }

    private static void TownAI(On_NPC.orig_AI_007_TownEntities orig, NPC npc)
    {
        if (Main.netMode != NetmodeID.MultiplayerClient && npc.ModNPC is ResidentNPC resident &&
            resident.CombatWeapon != null && npc.ai[0] == 15f)
        {
            using var scope = new OwnerScope(resident, isolate: true);
            _skippedHit = null;
            try { orig(npc); }
            finally { _skippedHit = null; }
        }
        else orig(npc);
    }

    private static int StrikeNPC(On_NPC.orig_StrikeNPCNoInteraction orig, NPC target, int damage, float knockback, int direction)
    {
        ResidentWeapon weapon = _currentResident?.CombatWeapon;
        if (weapon == null || _currentResident.NPC.ai[0] != 15f || target.friendly || damage == 9999 || _meleeTarget != null)
            return orig(target, damage, knockback, direction);
        if (CombinedHooks.CanPlayerHitNPCWithItem(weapon.Owner, weapon.Item, target) == false)
        {
            _skippedHit = target.whoAmI;
            return 0;
        }
        _meleeTarget = target;
        try { return orig(target, damage, knockback, direction); }
        finally { _meleeTarget = null; }
    }

    private static NPC.HitModifiers StrikeModifiers(On_NPC.orig_GetIncomingStrikeModifiers orig, NPC target, DamageClass type,
        int direction, bool ignoreArmorDebuffs)
    {
        if (_meleeTarget != target || _currentResident?.CombatWeapon is not { } weapon)
            return orig(target, type, direction, ignoreArmorDebuffs);
        NPC.HitModifiers modifiers = orig(target, weapon.Item.DamageType, direction, false);
        weapon.Owner.StatusToNPC(weapon.Item.type, target.whoAmI);
        modifiers.ArmorPenetration += weapon.Owner.GetWeaponArmorPenetration(weapon.Item);
        CombinedHooks.ModifyPlayerHitNPCWithItem(weapon.Owner, weapon.Item, target, ref modifiers);
        if (Main.rand.Next(100) < weapon.Owner.GetWeaponCrit(weapon.Item))
            modifiers.SetCrit();
        return modifiers;
    }

    private static int HitNPC(On_NPC.orig_StrikeNPC_HitInfo_bool_bool orig, NPC target, NPC.HitInfo hit, bool fromNet, bool noInteraction)
    {
        int dealt = orig(target, hit, fromNet, noInteraction);
        if (_meleeTarget == target && _currentResident?.CombatWeapon is { } weapon)
        {
            _meleeTarget = null;
            CombinedHooks.OnPlayerHitNPCWithItem(weapon.Owner, weapon.Item, target, in hit, dealt);
            _onHitEffects?.Invoke(weapon.Owner, weapon.Item, target.Hitbox, hit.SourceDamage, hit.Knockback,
                target.whoAmI, hit.SourceDamage, dealt);
        }
        return dealt;
    }
}
