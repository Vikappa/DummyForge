using System;
using System.Collections.Generic;
using System.IO;
using DummyForge.Systems;
using DummyForge.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent.Achievements;
using Terraria.GameContent.Bestiary;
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
    private ResidentProfile _combatProfile;
    private ResidentWeapon _combatWeapon;
    private int _threatScan;
    private ushort _useSerial;
    private int _chatRotation;
    private bool _wasAttacking;
    private int _lastHybridShot = -1;
    private sealed record CombatSync(string ProfileId, int Animation, int UseTime, bool Enabled,
        bool Threat, int Target, Vector2 Aim, ushort Serial);
    private volatile CombatSync _receivedCombat;
    private static readonly Item EmptyHand = new();

    internal ResidentWeapon CombatWeapon => _combatWeapon;
    internal int Slot => _slot;
    internal string ProfileId => Profile?.Id ?? "";
    internal bool IsAttacking => NPC.ai[0] is 10f or 12f or 14f or 15f;

    public ResidentNPC(int slot) => _slot = slot;

    public override string Name => SlotName(_slot);
    // Use Terraria's standard humanoid frame dimensions; the actual sprite is rendered as a player.
    public override string Texture => "Terraria/Images/TownNPCs/Guide_Default";
    // Each type needs a distinct registered housing index. Use existing vanilla asset
    // paths to reserve the indices; ResidentHeadSystem supplies each resident's portrait.
    public override string HeadTexture => $"Terraria/Images/Item_{_slot + 1}";
    public override LocalizedText DisplayName => JobLabel(Profile?.Job ?? ResidentProfile.JobNone);

    // The name tag above the resident ("Abitante" by default, or the job name
    // while a job is selected). Resolved from the live profile so switching or
    // clearing a job in the editor changes the tag immediately.
    internal static LocalizedText JobLabel(int job) => job switch
    {
        ResidentProfile.JobGuide => Language.GetOrRegister("Mods.DummyForge.UI.JobGuide", () => "Guide"),
        ResidentProfile.JobNurse => Language.GetOrRegister("Mods.DummyForge.UI.JobNurse", () => "Nurse"),
        ResidentProfile.JobEngineer => Language.GetOrRegister("Mods.DummyForge.UI.JobEngineer", () => "Engineer"),
        ResidentProfile.JobMerchant => Language.GetOrRegister("Mods.DummyForge.UI.JobMerchant", () => "Traveling Merchant"),
        _ => Language.GetOrRegister("Mods.DummyForge.Resident", () => "Resident")
    };

    // The full display string every vanilla name surface shows for a resident
    // ("Ignazio (Mercante Ambulante)", or "Ignazio (Abitante)" with no job):
    // the given name is cleared so hover and map labels fall through to the
    // job-aware type name, and the bestiary nameplate uses the same string.
    internal static string DisplayNameString(ResidentProfile profile)
        => $"{profile?.Name ?? ""} ({JobLabel(profile?.Job ?? ResidentProfile.JobNone).Value})";

    // Vanilla name surfaces (mouse hover text, map and minimap labels) read
    // TypeName or GivenOrTypeName. With the given name cleared they resolve to
    // the display string above, live after every job change.
    public override void ModifyTypeName(ref string typeName) => typeName = DisplayNameString(Profile);
    protected override bool CloneNewInstances => true;
    internal ResidentProfile _profile => ResidentWorld.Get(_slot);
    internal ResidentProfile Profile => _profile;

    // The bestiary page of a resident, in column order: the name plate with
    // the resident's actual name, the portrait box (preferred biome artwork
    // filling it with the doll marching inside, or just the doll when no
    // biome is set), the flavor text description, the debuff resistances with
    // their icons, the DummyForge source tag added by tModLoader, and the
    // preferred biome tag with artwork. The icon of the entry is the
    // full-body doll, since the default NPC-sprite icon would draw nothing
    // (PreDraw returns false).
    public override void SetBestiary(BestiaryDatabase database, BestiaryEntry bestiaryEntry)
    {
        int slot = _slot;
        bestiaryEntry.AddTags(
            new ResidentDescriptionTag(() => ResidentWorld.Get(slot)?.BestiaryDescription ?? ""),
            new ResidentDebuffTag(() => ResidentWorld.Get(slot)?.DebuffResistances ?? new List<string>()),
            new ResidentBiomeTag(() => ResidentWorld.Get(slot)?.BestiaryBiome ?? ""));
        bestiaryEntry.Icon = new ResidentDollEntryIcon(slot);
        for (int i = 0; i < bestiaryEntry.Info.Count; i++)
        {
            if (bestiaryEntry.Info[i] is NamePlateInfoElement)
            {
                bestiaryEntry.Info[i] = new ResidentNameElement(() => ResidentWorld.Get(slot) is ResidentProfile p ? DisplayNameString(p) : "");
                break;
            }
        }
    }

    // OnSpawn runs after the other mods' SetDefaults. Track only immunities
    // that were absent before we applied this resident's profile.
    private ResidentProfile _resistanceProfile;
    private List<int> _grantedImmunities;

    public override void OnSpawn(IEntitySource source) => ApplyDebuffResistances();

    // Loaded NPCs and multiplayer clients can receive the profile later.
    // ResetEffects precedes Terraria's buff flags and damage-over-time pass.
    public override void ResetEffects() => ApplyDebuffResistances();

    internal void ApplyDebuffResistances()
    {
        ResidentProfile profile = Profile;
        if (profile == _resistanceProfile)
            return;
        _resistanceProfile = profile;
        if (_grantedImmunities != null)
        {
            foreach (int id in _grantedImmunities)
                NPC.buffImmune[id] = false;
            _grantedImmunities.Clear();
        }
        if (profile == null)
            return;
        foreach (string resistance in profile.DebuffResistances)
        {
            int id = ResidentDebuffs.Resolve(resistance);
            if (id < 0 || id >= NPC.buffImmune.Length)
                continue;
            if (!NPC.buffImmune[id])
            {
                NPC.buffImmune[id] = true;
                (_grantedImmunities ??= new()).Add(id);
            }

            // FindBuffIndex hides immune buffs. DelBuff shifts slots and
            // synchronizes the remaining effects from the server.
            if (Main.netMode != NetmodeID.MultiplayerClient)
                for (int i = NPC.maxBuffs - 1; i >= 0; i--)
                    if (NPC.buffType[i] == id)
                        NPC.DelBuff(i);
        }
    }

    private static string SlotName(int slot) => $"Resident{slot + 1:D2}";
    public static int GetTypeForSlot(int slot) => GetModNPCForSlot(slot).Type;

    // The bestiary rarity stars of a resident follow the rank set with the
    // "weak-strong" slider: 0..MaxRank maps to 0..5 filled stars.
    internal static int BestiaryStars(int rank)
        => Math.Clamp((rank * 5 + ResidentProfile.MaxRank / 2) / ResidentProfile.MaxRank, 0, 5);
    internal static ModNPC GetModNPCForSlot(int slot) => ModContent.GetInstance<DummyForgeMod>().Find<ModNPC>(SlotName(slot));

    public override ModNPC Clone(NPC newEntity)
    {
        ResidentNPC clone = (ResidentNPC)base.Clone(newEntity);
        clone._visual = null;
        clone._visualProfile = null;
        clone._combatProfile = null;
        clone._combatWeapon = null;
        clone._threatScan = 0;
        clone._useSerial = 0;
        clone._chatRotation = 0;
        clone._wasAttacking = false;
        clone._resistanceProfile = null;
        clone._grantedImmunities = null;
        clone._lastHybridShot = -1;
        clone._receivedCombat = null;
        return clone;
    }

    public override void SetStaticDefaults()
    {
        Main.npcFrameCount[Type] = 25;
        NPCID.Sets.ExtraFramesCount[Type] = 9;
        NPCID.Sets.AttackFrameCount[Type] = 4;
        NPCID.Sets.AttackType[Type] = -1;
        NPCID.Sets.AttackTime[Type] = 20;
        NPCID.Sets.AttackAverageChance[Type] = 1;
        NPCID.Sets.DangerDetectRange[Type] = 200;
        NPCID.Sets.PrettySafe[Type] = 0;
        NPCID.Sets.NoTownNPCHappiness[Type] = true;
        NPCID.Sets.CannotSitOnFurniture[Type] = true;
    }

    public override void SetDefaults()
    {
        NPC.townNPC = true;
        NPC.friendly = true;
        NPC.width = 18;
        NPC.height = 40;
        NPC.aiStyle = NPCAIStyleID.Passive;
        NPC.damage = 0;
        NPC.defense = Profile?.BaseDefense ?? 15;
        NPC.lifeMax = ResidentProfile.BaseLife;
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
    // The resident rotates through its saved dialogue lines, one per conversation.
    // GetChat runs on the local client only, right after the player opens the chat,
    // so the counter advances exactly once per talk.
    public override string GetChat()
    {
        List<string> lines = Profile?.Dialogues;
        if (lines is { Count: > 0 })
        {
            int index = _chatRotation % lines.Count;
            _chatRotation = index + 1;
            string line = lines[index];
            if (!string.IsNullOrWhiteSpace(line))
                return line;
        }
        return Language.GetTextValue("Mods.DummyForge.DefaultDialogue");
    }

    // Host-only "Modifica" option shown beside the resident's dialogue in the
    // native chat window. It opens the same wardrobe/designer flow used for the
    // first creation, pre-filled with this resident; saving overwrites the slot
    // in place. Guests only see the dialogue. With a job selected the job
    // action takes the first button and the editor moves to the second.
    public override void SetChatButtons(ref string button, ref string button2)
    {
        bool canManage = ResidentWorld.CanManage(Main.LocalPlayer);
        int job = Profile?.Job ?? ResidentProfile.JobNone;
        if (job != ResidentProfile.JobNone)
        {
            button = job switch
            {
                ResidentProfile.JobGuide => Lang.inter[25].Value,
                ResidentProfile.JobNurse => NurseButtonLabel(),
                ResidentProfile.JobEngineer => Lang.inter[19].Value,
                ResidentProfile.JobMerchant => Lang.inter[28].Value,
                _ => ""
            };
            button2 = canManage ? Language.GetTextValue("Mods.DummyForge.UI.EditResident") : "";
            return;
        }
        if (canManage)
        {
            button = Language.GetTextValue("Mods.DummyForge.UI.EditResident");
            button2 = "";
        }
    }

    public override void OnChatButtonClicked(bool firstButton, ref string shopName)
    {
        int job = Profile?.Job ?? ResidentProfile.JobNone;
        if (!firstButton)
        {
            // With a job selected the editor sits on the second button.
            if (job != ResidentProfile.JobNone && ResidentWorld.CanManage(Main.LocalPlayer))
                OpenEditor();
            return;
        }
        switch (job)
        {
            case ResidentProfile.JobGuide:
                // The same recipe inspection the vanilla guide opens. The
                // wall-of-flesh death the guide suffers is a vanilla type-22
                // script and never touches residents.
                Main.playerInventory = true;
                Main.npcChatText = "";
                Main.InGuideCraftMenu = true;
                SoundEngine.PlaySound(in SoundID.MenuOpen);
                break;
            case ResidentProfile.JobNurse:
                HealAsNurse();
                break;
            case ResidentProfile.JobEngineer:
                // The reforge menu is flag-driven; the vanilla type check in
                // the click handler only gates the goblin itself.
                Main.playerInventory = true;
                Main.npcChatText = "";
                Main.InReforgeMenu = true;
                SoundEngine.PlaySound(in SoundID.MenuOpen);
                break;
            case ResidentProfile.JobMerchant:
                // Returning a shop name makes the loader bridge open the shop
                // UI for this resident's own daily stock.
                shopName = ResidentMerchantShop.ShopName;
                break;
            default:
                if (ResidentWorld.CanManage(Main.LocalPlayer))
                    OpenEditor();
                break;
        }
    }

    // The vanilla click handler keeps reading talkNPC after this callback
    // returns, so close the chat and open the editor on a later main-thread
    // action instead of mutating the chat state re-entrantly.
    private void OpenEditor()
    {
        int slot = _slot;
        Main.QueueMainThreadAction(() =>
        {
            Main.LocalPlayer.SetTalkNPC(-1);
            Main.npcChatText = "";
            ModContent.GetInstance<ForgeInterface>().OpenEdit(slot);
        });
    }

    // The merchant shop of this slot joins the tModLoader shop database once
    // per world load, like any other NPC shop.
    public override void AddShops() => ResidentMerchantShop.RegisterForSlot(_slot);

    // Vanilla nurse button label: "Heal" plus the price split into coins and
    // named exactly like the vanilla chat window does.
    private static string NurseButtonLabel()
    {
        int price = NursePrice(Main.LocalPlayer);
        int gold = 0, silver = 0, middle = 0, copper = 0;
        if (price >= 1000000)
        {
            gold = price / 1000000;
            price -= gold * 1000000;
        }
        if (price >= 10000)
        {
            silver = price / 10000;
            price -= silver * 10000;
        }
        if (price >= 100)
        {
            middle = price / 100;
            price -= middle * 100;
        }
        if (price >= 1)
            copper = price;
        string coins = "";
        if (gold > 0)
            coins += gold + " " + Lang.inter[15].Value + " ";
        if (silver > 0)
            coins += silver + " " + Lang.inter[16].Value + " ";
        if (middle > 0)
            coins += middle + " " + Lang.inter[17].Value + " ";
        if (copper > 0)
            coins += copper + " " + Lang.inter[18].Value + " ";
        string label = Lang.inter[54].Value;
        return coins == "" ? label : label + " (" + coins.Substring(0, coins.Length - 1) + ")";
    }

    // Vanilla nurse pricing (GUIChatDrawInner): missing health plus 100 per
    // curable debuff, scaled by world progress, expert mode and the player's
    // shopping discount.
    private static int NursePrice(Player player)
    {
        int price = player.statLifeMax2 - player.statLife;
        for (int i = 0; i < player.buffType.Length; i++)
        {
            int buff = player.buffType[i];
            if (buff >= 0 && buff < Main.debuff.Length && Main.debuff[buff] && player.buffTime[i] > 60 &&
                !BuffID.Sets.NurseCannotRemoveDebuff[buff])
                price += 100;
        }
        if (NPC.downedGolemBoss)
            price *= 200;
        else if (NPC.downedPlantBoss)
            price *= 150;
        else if (NPC.downedMechBossAny)
            price *= 100;
        else if (Main.hardMode)
            price *= 60;
        else if (NPC.downedBoss3 || NPC.downedQueenBee)
            price *= 25;
        else if (NPC.downedBoss2)
            price *= 10;
        else if (NPC.downedBoss1)
            price *= 3;
        if (Main.expertMode)
            price *= 2;
        price = (int)(price * player.currentShoppingSettings.PriceAdjustment);
        return Math.Max(price, 0);
    }

    // Vanilla nurse click: pay the price, heal the missing health, clear the
    // curable debuffs and answer with the vanilla nurse lines.
    private static void HealAsNurse()
    {
        Player player = Main.LocalPlayer;
        int health = player.statLifeMax2 - player.statLife;
        int price = NursePrice(player);
        if (price <= 0)
        {
            // Vanilla "nothing to heal" answer.
            Main.npcChatText = Lang.dialog(55 + Main.rand.Next(3));
            return;
        }
        if (!player.BuyItem(price))
        {
            Main.npcChatText = Lang.dialog(52 + Main.rand.Next(3));
            return;
        }
        AchievementsHelper.HandleNurseService(price);
        SoundEngine.PlaySound(in SoundID.Item4);
        player.HealEffect(health);
        if (player.statLife < player.statLifeMax2 * 0.25)
            Main.npcChatText = Lang.dialog(227);
        else if (player.statLife < player.statLifeMax2 * 0.5)
            Main.npcChatText = Lang.dialog(228);
        else if (player.statLife < player.statLifeMax2 * 0.75)
            Main.npcChatText = Lang.dialog(229);
        else
            Main.npcChatText = Lang.dialog(230);
        player.statLife += health;
        for (int i = 0; i < player.buffType.Length; i++)
        {
            int buff = player.buffType[i];
            if (buff >= 0 && buff < Main.debuff.Length && Main.debuff[buff] && player.buffTime[i] > 0 &&
                !BuffID.Sets.NurseCannotRemoveDebuff[buff])
            {
                player.DelBuff(i);
                i = -1;
            }
        }
    }

    private void EnsureCombatProfile()
    {
        ResidentProfile profile = Profile;
        if (ReferenceEquals(profile, _combatProfile))
            return;

        // A joining client can receive the slot after the NPC. Preserve any
        // temporary defense modifiers when applying the profile on either side.
        if (profile != null)
        {
            NPC.defense += profile.BaseDefense - NPC.defDefense;
            NPC.defDefense = profile.BaseDefense;
        }
        _combatProfile = profile;
        _combatWeapon = null;
        if (profile != null && !profile.Weapon.IsAir && ResidentProfile.AcceptsWeapon(profile.Weapon))
        {
            try { _combatWeapon = new ResidentWeapon(profile); }
            catch (Exception ex) { Mod.Logger.Warn($"Could not initialize weapon for resident {profile.Name}.", ex); }
        }
        _threatScan = 0;
        _wasAttacking = false;
        _lastHybridShot = -1;
    }

    public override bool PreAI()
    {
        EnsureCombatProfile();
        if (Profile == null)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                WorldGen.TownManager.KickOut(NPC);
                NPC.active = false;
                if (Main.netMode == NetmodeID.Server)
                    NetMessage.SendData(MessageID.SyncNPC, number: NPC.whoAmI);
            }
            // A joining client may receive the NPC before the profile snapshot.
            return false;
        }

        ResidentWeapon weapon = _combatWeapon;
        if (Main.netMode == NetmodeID.MultiplayerClient && weapon != null && _receivedCombat is { } sync && sync.ProfileId == ProfileId)
        {
            weapon.ApplyTiming(sync.Animation, sync.UseTime);
            weapon.HasThreat = sync.Threat;
            weapon.TargetIndex = sync.Target;
            weapon.Aim = sync.Aim;
            if (!sync.Enabled)
                weapon.Disable();
            if (sync.Serial != _useSerial && IsAttacking && weapon.Item.UseSound is { } sound)
                SoundEngine.PlaySound(sound, NPC.Center);
            _useSerial = sync.Serial;
            _receivedCombat = null;
        }
        if (weapon == null || !weapon.Enabled)
        {
            NPCID.Sets.AttackType[Type] = -1;
            NPCID.Sets.DangerDetectRange[Type] = 200;
            if (IsAttacking)
            {
                NPC.ai[0] = 0;
                NPC.ai[1] = 0;
                NPC.netUpdate = true;
            }
            return true;
        }

        if (Main.netMode != NetmodeID.MultiplayerClient)
        {
            if (--_threatScan <= 0 || weapon.HasThreat && (weapon.TargetIndex < 0 || !Main.npc[weapon.TargetIndex].active))
            {
                NPC target = FindTarget(weapon.Range);
                bool previous = weapon.HasThreat;
                int previousTarget = weapon.TargetIndex;
                weapon.HasThreat = target != null;
                weapon.TargetIndex = target?.whoAmI ?? -1;
                weapon.Aim = target?.Center ?? NPC.Center + new Vector2(NPC.direction * 32, 0);
                _threatScan = 10;
                if (weapon.HasThreat != previous || weapon.TargetIndex != previousTarget)
                    NPC.netUpdate = true;
            }
        }
        try
        {
            if (weapon.NeedsUpdate(IsAttacking))
            {
                weapon.UpdatePose(NPC, IsAttacking ? (int)NPC.ai[1] : 0);
                using var scope = new ResidentCombatSystem.OwnerScope(this);
                weapon.Prepare(this);
                if (!IsAttacking && Main.netMode != NetmodeID.MultiplayerClient)
                    weapon.UpdateTiming();
            }
        }
        catch (Exception ex)
        {
            Mod.Logger.Warn($"Resident {Profile.Name} could not update the assigned weapon.", ex);
            weapon.Disable();
        }

        bool canAttack = weapon.HasThreat && weapon.Enabled && !weapon.Owner.noItems && !weapon.Owner.CCed &&
            (weapon.Item.mana <= 0 || !weapon.Owner.silence);
        NPCID.Sets.AttackType[Type] = canAttack && (IsAttacking || weapon.CanFire) ? weapon.AttackType : -1;
        NPCID.Sets.AttackTime[Type] = weapon.AttackTime;
        NPCID.Sets.DangerDetectRange[Type] = weapon.Range;
        NPCID.Sets.PrettySafe[Type] = 0;
        if (!canAttack && IsAttacking)
        {
            NPC.ai[0] = 0f;
            NPC.ai[1] = 0f;
            NPC.netUpdate = true;
        }
        return true;
    }

    public override void AI()
    {
        if (Main.netMode == NetmodeID.MultiplayerClient)
            return;
        ResidentProfile profile = Profile;
        if (profile == null)
            return;
        // Vanilla name surfaces must fall through to the job-aware type name,
        // so the given name stays empty; clear whatever an older world saved.
        if (NPC.GivenName.Length != 0)
        {
            NPC.GivenName = "";
            if (Main.netMode != NetmodeID.MultiplayerClient)
                NPC.netUpdate = true;
        }
        if (_combatWeapon is not { Enabled: true } weapon)
            return;

        bool attacking = IsAttacking;
        if (attacking && (!_wasAttacking || NPC.ai[1] == weapon.AttackTime))
        {
            _lastHybridShot = -1;
            weapon.UpdatePose(NPC, (int)NPC.ai[1]);
            if (weapon.AttackType == 3)
            {
                using var scope = new ResidentCombatSystem.OwnerScope(this);
                if (!CombinedHooks.CanUseItem(weapon.Owner, weapon.Item))
                {
                    NPC.ai[0] = 0f;
                    NPC.ai[1] = weapon.UseTime;
                    NPC.netUpdate = true;
                    _wasAttacking = false;
                    return;
                }
                ItemLoader.UseItem(weapon.Item, weapon.Owner);
                NotifyWeaponUse();
            }
        }
        _wasAttacking = attacking;

        // The native swing supplies the contact hit. A sword that also shoots
        // invokes the actual item firing routine during that same swing.
        if (NPC.ai[0] == 15f && weapon.Item.shoot > ProjectileID.None && weapon.CanFire)
        {
            int elapsed = weapon.AttackTime - (int)NPC.ai[1];
            if (elapsed >= 0 && elapsed % weapon.UseTime == 0 && elapsed != _lastHybridShot)
            {
                _lastHybridShot = elapsed;
                ResidentCombatSystem.Fire(this, GetAttackDamage());
            }
        }
    }

    private int GetAttackDamage()
    {
        if (_combatWeapon == null)
            return 0;
        using var scope = new ResidentCombatSystem.OwnerScope(this);
        return _combatWeapon.Owner.GetWeaponDamage(_combatWeapon.Item);
    }

    public override void TownNPCAttackStrength(ref int damage, ref float knockback)
    {
        if (_combatWeapon is not { Enabled: true } weapon)
            return;
        using var scope = new ResidentCombatSystem.OwnerScope(this);
        damage = weapon.Owner.GetWeaponDamage(weapon.Item);
        knockback = weapon.Owner.GetWeaponKnockback(weapon.Item);
    }

    public override void TownNPCAttackCooldown(ref int cooldown, ref int randExtraCooldown)
    {
        if (_combatWeapon == null)
            return;
        cooldown = Math.Max(2, _combatWeapon.Item.reuseDelay + 2);
        randExtraCooldown = 1;
    }

    public override void TownNPCAttackProj(ref int projType, ref int attackDelay)
    {
        if (_combatWeapon is not { Enabled: true } weapon)
            return;
        projType = weapon.Item.shoot;
        // The native engine advances localAI[3] immediately after this hook.
        // Fire on the first frame and at the weapon's actual use-time intervals.
        int elapsed = (int)NPC.localAI[3];
        attackDelay = weapon.CanFire && elapsed % weapon.UseTime == 0 ? elapsed + 1 : int.MaxValue;
    }

    public override void TownNPCAttackProjSpeed(ref float multiplier, ref float gravityCorrection, ref float randomOffset)
    {
        if (_combatWeapon == null)
            return;
        multiplier = Math.Max(1f, _combatWeapon.Item.shootSpeed);
        gravityCorrection = 0f;
        randomOffset = 0f;
    }

    public override void TownNPCAttackShoot(ref bool inBetweenShots) => inBetweenShots = true;

    public override void TownNPCAttackMagic(ref float auraLightMultiplier) => auraLightMultiplier = 0f;

    public override void TownNPCAttackSwing(ref int itemWidth, ref int itemHeight)
    {
        if (_combatWeapon is not { } weapon)
            return;
        using var scope = new ResidentCombatSystem.OwnerScope(this);
        float scale = weapon.Owner.GetAdjustedItemScale(weapon.Item);
        itemWidth = Math.Max(1, (int)(weapon.Item.width * scale));
        itemHeight = Math.Max(1, (int)(weapon.Item.height * scale));
    }

    private NPC FindTarget(float range)
    {
        NPC target = null;
        float bestDistance = range * range;
        foreach (NPC other in Main.ActiveNPCs)
        {
            if (other.friendly || other.townNPC || other.dontTakeDamage || !other.CanBeChasedBy(NPC) || other.damage <= 0)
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

    internal bool TryAimAtEnemy()
    {
        ResidentWeapon weapon = _combatWeapon;
        NPC target = FindTarget(weapon.Range);
        weapon.HasThreat = target != null;
        weapon.TargetIndex = target?.whoAmI ?? -1;
        NPC.netUpdate = true;
        if (target == null)
            return false;
        weapon.Aim = target.Center;
        weapon.UpdatePose(NPC, (int)NPC.ai[1]);
        return true;
    }

    internal void NotifyWeaponUse()
    {
        _useSerial++;
        NPC.netUpdate = true;
        if (Main.netMode == NetmodeID.SinglePlayer && _combatWeapon?.Item.UseSound is { } sound)
            SoundEngine.PlaySound(sound, NPC.Center);
    }

    public override void SendExtraAI(BinaryWriter writer)
    {
        bool armed = _combatWeapon != null;
        writer.Write(armed);
        if (!armed)
            return;
        writer.Write(ProfileId);
        writer.Write(_combatWeapon.AttackTime);
        writer.Write(_combatWeapon.UseTime);
        writer.Write(_combatWeapon.Enabled);
        writer.Write(_combatWeapon.HasThreat);
        writer.Write((short)_combatWeapon.TargetIndex);
        writer.Write(_combatWeapon.Aim.X);
        writer.Write(_combatWeapon.Aim.Y);
        writer.Write(_useSerial);
    }

    public override void ReceiveExtraAI(BinaryReader reader)
    {
        if (!reader.ReadBoolean())
            return;
        string profileId = reader.ReadString();
        int animation = reader.ReadInt32();
        int useTime = reader.ReadInt32();
        bool enabled = reader.ReadBoolean();
        bool threat = reader.ReadBoolean();
        int target = reader.ReadInt16();
        Vector2 aim = new(reader.ReadSingle(), reader.ReadSingle());
        ushort serial = reader.ReadUInt16();
        // Net packets may precede the resident's profile and may arrive on a
        // networking thread. Apply the complete state on the NPC update thread.
        _receivedCombat = new CombatSync(profileId, animation, useTime, enabled, threat, target, aim, serial);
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
        EnsureCombatProfile();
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
        ResidentWeapon weapon = _combatWeapon;
        bool armed = weapon is { Enabled: true, HasThreat: true } && (IsAttacking || weapon.HasHeldProjectile);
        _visual.selectedItem = 0;
        _visual.inventory[0] = armed ? weapon.Item : EmptyHand;
        _visual.itemAnimation = armed ? Math.Max(1, (int)NPC.ai[1]) : 0;
        _visual.itemAnimationMax = armed ? weapon.AttackTime : 0;
        _visual.itemTimeMax = armed ? weapon.UseTime : 0;
        _visual.itemTime = armed ? (_visual.itemAnimation - 1) % weapon.UseTime + 1 : 0;
        _visual.heldProj = -1;
        if (armed && weapon.Owner.heldProj >= 0 && weapon.Owner.heldProj < Main.maxProjectiles &&
            Main.projectile[weapon.Owner.heldProj] is { active: true } held && ResidentProjectile.From(held)?.BelongsTo(this) == true)
            _visual.heldProj = weapon.Owner.heldProj;
        _visual.controlUseItem = armed;
        _visual.channel = armed && weapon.Item.channel;
        if (armed)
        {
            Vector2 aim = (weapon.Aim - _visual.MountedCenter).SafeNormalize(new Vector2(_visual.direction, 0));
            _visual.itemRotation = MathF.Atan2(aim.Y * _visual.direction, aim.X * _visual.direction);
            ResidentCombatSystem.AimPlayer(_visual, weapon.Aim);
        }
        using (new Main.CurrentPlayerOverride(_visual))
        {
            // Same guard as the bestiary doll: PlayerFrame skips its frame
            // logic (including the leg cycle) while the game is paused, so run
            // the update unpaused and restore the flag right after.
            bool paused = Main.gamePaused;
            Main.gamePaused = false;
            try
            {
                _visual.ResetEffects();
                _visual.ResetVisibleAccessories();
                _visual.UpdateDyes();
                _visual.DisplayDollUpdate();
                _visual.UpdateSocialShadow();
                if (armed)
                {
                    using var scope = new ResidentCombatSystem.OwnerScope(this, _visual);
                    _visual.PlayerFrame();
                    Main.GetItemDrawFrame(weapon.Item.type, out _, out Rectangle frame);
                    _visual.ItemCheck_ApplyUseStyle(0f, weapon.Item, frame);
                    Main.PlayerRenderer.DrawPlayer(Main.Camera, _visual, _visual.position + new Vector2(0, NPC.gfxOffY),
                        0f, _visual.fullRotationOrigin);
                }
                else
                {
                    _visual.PlayerFrame();
                    Main.PlayerRenderer.DrawPlayer(Main.Camera, _visual, _visual.position + new Vector2(0, NPC.gfxOffY),
                        0f, _visual.fullRotationOrigin);
                }
            }
            finally
            {
                Main.gamePaused = paused;
            }
        }
    }
}
