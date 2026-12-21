using System;
using System.Collections.Generic;
using System.IO;
using DummyForge.Systems;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;

namespace DummyForge.Content.NPCs;

[Autoload(false)]
[AutoloadHead]
public sealed class ResidentNPC : ModNPC
{
    private readonly int _slot;
    private Player _visual;
    private ResidentProfile _visualProfile;
    private int _cooldown;
    private byte _attackTime;
    private Vector2 _attackTarget;
    private bool _rangedAttack;
    private ResidentProfile _combatProfile;
    private int _armorDefense;

    public ResidentNPC(int slot) => _slot = slot;

    public override string Name => SlotName(_slot);
    // Use Terraria's standard humanoid frame dimensions; the actual sprite is rendered as a player.
    public override string Texture => "Terraria/Images/TownNPCs/Guide_Default";
    // Each type needs a distinct registered housing index. Use existing vanilla asset
    // paths to reserve the indices; ResidentHeadSystem supplies each resident's portrait.
    public override string HeadTexture => $"Terraria/Images/Item_{_slot + 1}";
    public override LocalizedText DisplayName => Language.GetOrRegister("Mods.DummyForge.Resident", () => "Resident");
    protected override bool CloneNewInstances => true;
    private ResidentProfile Profile => ResidentWorld.Get(_slot);

    private static string SlotName(int slot) => $"Resident{slot + 1:D2}";
    public static int GetTypeForSlot(int slot) => ModContent.GetInstance<DummyForgeMod>().Find<ModNPC>(SlotName(slot)).Type;

    public override ModNPC Clone(NPC newEntity)
    {
        ResidentNPC clone = (ResidentNPC)base.Clone(newEntity);
        clone._visual = null;
        clone._visualProfile = null;
        clone._cooldown = 0;
        clone._attackTime = 0;
        clone._combatProfile = null;
        clone._armorDefense = 0;
        return clone;
    }

    public override void SetStaticDefaults()
    {
        Main.npcFrameCount[Type] = 25;
        NPCID.Sets.ExtraFramesCount[Type] = 9;
        NPCID.Sets.AttackFrameCount[Type] = 4;
        NPCID.Sets.AttackType[Type] = -1;
        NPCID.Sets.NoTownNPCHappiness[Type] = true;
        NPCID.Sets.CannotSitOnFurniture[Type] = true;
        NPCID.Sets.NPCBestiaryDrawOffset[Type] = new NPCID.Sets.NPCBestiaryDrawModifiers { Hide = true };
    }

    public override void SetDefaults()
    {
        NPC.townNPC = true;
        NPC.friendly = true;
        NPC.width = 18;
        NPC.height = 40;
        NPC.aiStyle = NPCAIStyleID.Passive;
        NPC.damage = 0;
        NPC.defense = 15;
        NPC.lifeMax = 250;
        NPC.knockBackResist = 0.5f;
        NPC.HitSound = SoundID.NPCHit1;
        NPC.DeathSound = SoundID.NPCDeath1;
        AnimationType = NPCID.Guide;
    }

    // A dead resident keeps its profile, so the vanilla town-NPC spawn system can
    // revive it in any free, valid house it finds; when no house is available the
    // spawn stays queued like any other houseless town NPC and is retried later.
    // This does not apply to the initial creation, which requires a house up front
    // and reports NoHouse instead.
    // The slot check also keeps retries quiet while the world sits at Terraria's
    // 200-NPC cap: vanilla SpawnTownNPC does not validate NPC.NewNPC's return and
    // would otherwise write into the unused sentinel slot 200 and broadcast a
    // bogus "has arrived" message on every retry cycle.
    public override bool CanTownNPCSpawn(int numTownNPCs) => Profile != null && ResidentWorld.HasFreeNpcSlot();
    public override List<string> SetNPCNameList() => new() { Profile?.Name ?? $"{DisplayName.Value} {_slot + 1:D2}" };
    public override string GetChat() => string.IsNullOrWhiteSpace(Profile?.Dialogue)
        ? Language.GetTextValue("Mods.DummyForge.DefaultDialogue") : Profile.Dialogue;

    public override void AI()
    {
        if (_attackTime > 0)
            _attackTime--;
        // The server is authoritative for defense and combat. Clients only need the
        // attack timer above: recomputing the armor bonus client-side could double
        // count it on top of the value the server already applies and syncs.
        if (Main.netMode == NetmodeID.MultiplayerClient)
            return;

        ResidentProfile profile = Profile;
        if (profile != _combatProfile)
        {
            int bonus = profile?.ArmorDefense ?? 0;
            int delta = bonus - _armorDefense;
            NPC.defense += delta;
            NPC.defDefense += delta;
            _armorDefense = bonus;
            _combatProfile = profile;
        }

        if (profile == null)
        {
            // A reset slot cannot be resurrected by a stale town-NPC spawn request.
            WorldGen.TownManager.KickOut(NPC);
            NPC.active = false;
            if (Main.netMode == NetmodeID.Server)
                NetMessage.SendData(MessageID.SyncNPC, number: NPC.whoAmI);
            return;
        }

        if (NPC.GivenName != profile.Name)
        {
            NPC.GivenName = profile.Name;
            NPC.netUpdate = true;
        }

        if (_cooldown > 0)
        {
            _cooldown--;
            return;
        }

        Item weapon = profile.Weapon;
        if (weapon.IsAir || !ResidentProfile.AcceptsWeapon(weapon))
            return;

        _cooldown = 12;
        bool ranged = weapon.shoot > ProjectileID.None;
        float range = ranged ? 320f : Math.Clamp(weapon.width + 28f, 50f, 100f);
        NPC target = FindTarget(range);
        if (target == null)
        {
            // No enemy in range: idle residents rescan once per second instead of
            // every 12 ticks, which matters with many armed residents.
            _cooldown = 60;
            return;
        }

        // Use the weapon's basic stats with a bounded attack rate. Avoid running arbitrary
        // player-only item use hooks, projectile AI or ammo logic as a town NPC.
        NPC.direction = target.Center.X >= NPC.Center.X ? 1 : -1;
        NPC.spriteDirection = NPC.direction;
        _attackTime = 15;
        _attackTarget = target.Center;
        _rangedAttack = ranged;
        _cooldown = Math.Clamp(weapon.useTime, 20, 120);
        target.SimpleStrikeNPC(Math.Clamp(weapon.damage, 1, 200), NPC.direction,
            knockBack: Math.Clamp(weapon.knockBack, 0f, 8f), noPlayerInteraction: true);
        NPC.netUpdate = true;
        if (Main.netMode == NetmodeID.SinglePlayer)
            DrawAttackEffect();
    }

    private NPC FindTarget(float range)
    {
        NPC target = null;
        float bestDistance = range * range;
        for (int i = 0; i < Main.maxNPCs; i++)
        {
            NPC other = Main.npc[i];
            if (!other.active || other.friendly || other.townNPC || other.dontTakeDamage ||
                !other.CanBeChasedBy(NPC) || other.damage <= 0)
                continue;
            float distance = Vector2.DistanceSquared(NPC.Center, other.Center);
            if (distance < bestDistance && Collision.CanHitLine(NPC.position, NPC.width, NPC.height,
                other.position, other.width, other.height))
            {
                bestDistance = distance;
                target = other;
            }
        }
        return target;
    }

    public override void SendExtraAI(BinaryWriter writer)
    {
        writer.Write(_attackTime);
        writer.Write(_attackTarget.X);
        writer.Write(_attackTarget.Y);
        writer.Write(_rangedAttack);
    }

    public override void ReceiveExtraAI(BinaryReader reader)
    {
        byte previous = _attackTime;
        _attackTime = reader.ReadByte();
        _attackTarget = new Vector2(reader.ReadSingle(), reader.ReadSingle());
        _rangedAttack = reader.ReadBoolean();
        if (_attackTime > previous)
            DrawAttackEffect();
    }

    private void DrawAttackEffect()
    {
        if (!_rangedAttack || _attackTime == 0)
            return;
        Vector2 start = NPC.Center;
        int steps = Math.Clamp((int)(Vector2.Distance(start, _attackTarget) / 16f), 1, 20);
        for (int i = 1; i <= steps; i++)
        {
            Dust dust = Dust.NewDustPerfect(Vector2.Lerp(start, _attackTarget, i / (float)steps),
                DustID.SilverCoin, Vector2.Zero, Scale: 0.7f);
            dust.noGravity = true;
        }
    }

    // Residents are never drawn as NPC sprites: DrawResident (the player-doll
    // pipeline) owns the visuals. Cancelling unconditionally also hides any
    // transient client-side NPC that arrives before its profile snapshot.
    public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        => false;

    internal void DrawResident(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
    {
        ResidentProfile profile = Profile;
        if (profile == null)
            return;
        if (_visual == null || _visualProfile != profile)
        {
            _visual = new Player { isDisplayDollOrInanimate = true };
            _visualProfile = profile;
        }
        profile.ApplyAppearance(_visual);

        _visual.direction = NPC.direction == 0 ? 1 : NPC.direction;
        _visual.position = NPC.Bottom - new Vector2(_visual.width / 2f, _visual.height);
        _visual.velocity = NPC.velocity;
        _visual.gfxOffY = NPC.gfxOffY;
        using (new Main.CurrentPlayerOverride(_visual))
        {
            _visual.ResetEffects();
            _visual.ResetVisibleAccessories();
            _visual.UpdateDyes();
            _visual.DisplayDollUpdate();
            _visual.UpdateSocialShadow();
            _visual.PlayerFrame();
            Main.PlayerRenderer.DrawPlayer(Main.Camera, _visual, _visual.position + new Vector2(0, NPC.gfxOffY),
                0f, _visual.fullRotationOrigin);
        }

        if (!profile.Weapon.IsAir && ResidentProfile.AcceptsWeapon(profile.Weapon))
            DrawWeapon(spriteBatch, profile.Weapon, NPC.Center - screenPos + new Vector2(_visual.direction * 9, 5 + NPC.gfxOffY),
                _visual.direction, _attackTime, drawColor);
    }

    internal static void DrawWeapon(SpriteBatch spriteBatch, Item weapon, Vector2 position, int direction,
        int attackTime, Color color, float scale = 1f)
    {
        if (weapon.IsAir || !ResidentProfile.AcceptsWeapon(weapon))
            return;
        Main.instance.LoadItem(weapon.type);
        Main.GetItemDrawFrame(weapon.type, out Texture2D texture, out Rectangle frame);
        float itemScale = Math.Min(1f, 32f / Math.Max(frame.Width, frame.Height)) * scale;
        float swing = attackTime > 0 ? MathHelper.Lerp(-0.75f, 0.8f, attackTime / 15f) : 0.2f;
        float rotation = swing * direction;
        SpriteEffects effects = direction < 0 ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
        spriteBatch.Draw(texture, position, frame, color, rotation, frame.Size() * 0.5f,
            itemScale, effects, 0f);
    }
}
