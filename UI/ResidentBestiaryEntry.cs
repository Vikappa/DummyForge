using System;
using DummyForge.Content.NPCs;
using DummyForge.Systems;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent.Bestiary;
using Terraria.GameContent.UI.Elements;
using Terraria.ID;
using Terraria.UI;

namespace DummyForge.UI;

// The bestiary page title of a resident: its actual name instead of the
// generic "Abitante" label every resident type shares. Locked entries show
// "???" just like vanilla. Placed in the Nameplate category so the name sits
// at the top of the detail column.
internal sealed class ResidentNameElement : IBestiaryInfoElement, IProvideSearchFilterString,
    ICategorizedBestiaryInfoElement
{
    private readonly Func<string> _name;

    public ResidentNameElement(Func<string> name) => _name = name;

    public UIBestiaryEntryInfoPage.BestiaryInfoCategory ElementCategory
        => UIBestiaryEntryInfoPage.BestiaryInfoCategory.Nameplate;

    public UIElement ProvideUIElement(BestiaryUICollectionInfo info)
    {
        string value = info.UnlockState > BestiaryEntryUnlockState.NotKnownAtAll_0 ? _name() : "???";
        if (string.IsNullOrWhiteSpace(value))
            value = "???";
        UIText text = new(value);
        text.HAlign = 0.5f;
        text.VAlign = 0.5f;
        text.Top = new StyleDimension(2f, 0f);
        text.IgnoresMouseInteraction = true;
        UIElement wrapper = new();
        wrapper.Width = new StyleDimension(0f, 1f);
        wrapper.Height = new StyleDimension(24f, 0f);
        wrapper.Append(text);
        return wrapper;
    }

    public string GetSearchString(ref BestiaryUICollectionInfo info)
        => info.UnlockState > BestiaryEntryUnlockState.NotKnownAtAll_0 ? _name() : null;
}

// The bestiary icon of a resident: the full-body player doll of its appearance
// (the same renderer that draws it in the world). The default NPC-sprite icon
// would draw nothing because ResidentNPC.PreDraw returns false.
internal sealed class ResidentDollEntryIcon : IEntryIcon
{
    private readonly int _slot;

    internal int Slot => _slot;

    public ResidentDollEntryIcon(int slot) => _slot = slot;

    public IEntryIcon CreateClone() => new ResidentDollEntryIcon(_slot);

    public void Update(BestiaryUICollectionInfo providedInfo, Rectangle hitbox, EntryIconDrawSettings settings)
    {
    }

    public void Draw(BestiaryUICollectionInfo providedInfo, SpriteBatch spriteBatch, EntryIconDrawSettings settings)
    {
        if (ResidentWorld.Get(_slot) == null)
            return;
        Rectangle box = settings.iconbox;
        // With a preferred biome the portrait box doubles as the biome scene:
        // the artwork fills the box and the doll stands (or marches) inside
        // it, so character and biome read as one picture instead of two
        // stacked boxes.
        Texture2D art = ResidentBiomeArt.For(ResidentWorld.Get(_slot).BestiaryBiome);
        ResidentBiomeArt.DrawCovered(spriteBatch, art, box);
        float scale = Math.Clamp(Math.Min((float)box.Width / 44f, (float)box.Height / 44f), 0.6f, 1f);
        // The march is the doll's own velocity-driven leg cycle (frame-based,
        // like every other NPC): no artificial bob or sway on top of it. With
        // a biome the doll patrols the scene, walking back and forth across
        // the box and turning at the edges; without one it stands centered.
        bool march = settings.IsPortrait && art != null;
        if (march)
        {
            float span = Math.Max(box.Width - 24f, 1f);
            float cycle = (Main.GameUpdateCount % 480) / 480f;
            float progress = cycle < 0.5f ? cycle * 2f : 2f - cycle * 2f;
            int direction = cycle < 0.5f ? 1 : -1;
            float x = box.Left + 12f + span * progress;
            ResidentDollRenderer.Draw(_slot, new Vector2(x, box.Bottom - 2f), scale, walk: true, direction);
        }
        else
        {
            ResidentDollRenderer.Draw(_slot, new Vector2(box.Center.X, box.Bottom - 2f), scale, walk: false);
        }
    }

    public bool GetUnlockState(BestiaryUICollectionInfo providedInfo)
        => providedInfo.UnlockState > BestiaryEntryUnlockState.NotKnownAtAll_0;

    public string GetHoverText(BestiaryUICollectionInfo providedInfo)
    {
        string name = GetUnlockState(providedInfo) ? ResidentWorld.Get(_slot)?.Name : null;
        return string.IsNullOrWhiteSpace(name) ? "???" : name;
    }
}