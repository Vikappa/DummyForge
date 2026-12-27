using System;
using System.Collections.Generic;
using System.Linq;
using DummyForge.Systems;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.GameContent.Bestiary;
using Terraria.GameContent.UI.Elements;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.UI;

namespace DummyForge.UI;

// Biome artwork lookup shared by the bestiary page elements: vanilla biome
// names resolve to their bestiary map background, mod biome names to the
// mod icon, mirroring the preset menus of the editor.
internal static class ResidentBiomeArt
{
    private static Dictionary<string, Texture2D> _cache;

    public static Texture2D For(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;
        try
        {
            _cache ??= Build();
        }
        catch (Exception ex)
        {
            _cache ??= new Dictionary<string, Texture2D>();
        }
        return _cache.TryGetValue(name, out Texture2D texture) ? texture : null;
    }

    // Draws the artwork covering the given box: scaled to fill it while
    // keeping the aspect ratio, cropping the overflow on the longest axis.
    public static void DrawCovered(SpriteBatch spriteBatch, Texture2D texture, Rectangle bounds)
    {
        if (texture == null || bounds.Width <= 0 || bounds.Height <= 0)
            return;
        float boxAspect = bounds.Width / (float)bounds.Height;
        float texAspect = texture.Width / (float)texture.Height;
        Rectangle source = new(0, 0, texture.Width, texture.Height);
        if (texAspect > boxAspect)
        {
            source.Width = (int)(texture.Height * boxAspect);
            source.X = (texture.Width - source.Width) / 2;
        }
        else
        {
            source.Height = (int)(texture.Width / boxAspect);
            source.Y = (texture.Height - source.Height) / 2;
        }
        spriteBatch.Draw(texture, bounds, source, Color.White);
    }

    private static Dictionary<string, Texture2D> Build()
    {
        Dictionary<string, Texture2D> map = new();
        foreach (string key in NativeResidentEditor.VanillaBiomeKeys)
        {
            if (NativeResidentEditor.BiomeMapBackground.TryGetValue(key, out string path))
                map[Language.GetText(key).Value] = NativeResidentEditor.LoadTexture(path);
        }
        foreach ((string name, Mod mod) in NativeResidentEditor.ModBiomeNames())
        {
            if (map.ContainsKey(name))
                continue;
            try
            {
                map[name] = (mod?.SmallModIcon ?? mod?.ModIcon)?.Value;
            }
            catch (Exception)
            {
                // A mod icon glitch must not break the page.
            }
        }
        return map;
    }
}

// Both the editor and the bestiary use the ID behind the saved key.
internal static class ResidentBuffArt
{
    public static Texture2D For(string value)
    {
        int id = ResidentDebuffs.Resolve(value);
        return id >= 0 && id < TextureAssets.Buff.Length ? TextureAssets.Buff[id]?.Value : null;
    }
}

// A tag shown at the bottom of a resident's bestiary page, displaying the
// preferred biome typed in the "Info Bestiario" tab together with its
// artwork. The source-mod tag is added automatically by tModLoader for every
// ModNPC.
internal sealed class ResidentBiomeTag : IBestiaryInfoElement, ICategorizedBestiaryInfoElement,
    IBestiaryPrioritizedElement
{
    private readonly Func<string> _biome;

    public ResidentBiomeTag(Func<string> biome) => _biome = biome;

    public UIBestiaryEntryInfoPage.BestiaryInfoCategory ElementCategory
        => UIBestiaryEntryInfoPage.BestiaryInfoCategory.Misc;

    // Below the DummyForge source tag inside the Misc category.
    public float OrderPriority => 0f;

    public UIElement ProvideUIElement(BestiaryUICollectionInfo info)
    {
        string value = _biome();
        if (string.IsNullOrWhiteSpace(value))
            return null;

        UIPanel panel = new(Main.Assets.Request<Texture2D>("Images/UI/Bestiary/Stat_Panel"), null, 12, 7)
        {
            Width = new StyleDimension(-14f, 1f),
            Height = new StyleDimension(34f, 0f),
            BackgroundColor = new Color(43, 56, 101),
            BorderColor = Color.Transparent,
            Left = new StyleDimension(5f, 0f)
        };
        panel.SetPadding(0f);
        panel.Append(new UIText(value, 0.8f)
        {
            HAlign = 0f,
            VAlign = 0.5f,
            TextOriginX = 0f,
            Left = new StyleDimension(32f, 0f),
            DynamicallyScaleDownToWidth = true
        });
        return new ThumbnailPanel(panel, ResidentBiomeArt.For(value));
    }
}

// The flavor text of a resident's bestiary page: the description typed in the
// "Info Bestiario" tab. Placed in the vanilla FlavorText category.
internal sealed class ResidentDescriptionTag : IBestiaryInfoElement, ICategorizedBestiaryInfoElement
{
    private readonly Func<string> _description;

    public ResidentDescriptionTag(Func<string> description) => _description = description;

    public UIBestiaryEntryInfoPage.BestiaryInfoCategory ElementCategory
        => UIBestiaryEntryInfoPage.BestiaryInfoCategory.FlavorText;

    public UIElement ProvideUIElement(BestiaryUICollectionInfo info)
    {
        string value = _description();
        if (string.IsNullOrWhiteSpace(value))
            return null;

        UIPanel panel = new(Main.Assets.Request<Texture2D>("Images/UI/Bestiary/Stat_Panel"), null, 12, 7)
        {
            Width = new StyleDimension(-11f, 1f),
            Height = new StyleDimension(109f, 0f),
            BackgroundColor = new Color(43, 56, 101),
            BorderColor = Color.Transparent,
            Left = new StyleDimension(3f, 0f),
            PaddingLeft = 4f,
            PaddingRight = 4f
        };
        UIText text = new(value, 0.8f)
        {
            HAlign = 0f,
            VAlign = 0f,
            Width = StyleDimension.FromPixelsAndPercent(0f, 1f),
            Height = StyleDimension.FromPixelsAndPercent(0f, 1f),
            IsWrapped = true
        };
        text.OnInternalTextChange += () => panel.Height = new StyleDimension(text.MinHeight.Pixels, 0f);
        panel.Append(text);
        return panel;
    }
}

// The debuff resistances of a resident, one row each with the buff icon next
// to the name. Placed in the Stats category, under the description.
internal sealed class ResidentDebuffTag : IBestiaryInfoElement, ICategorizedBestiaryInfoElement
{
    private readonly Func<List<string>> _resistances;

    public ResidentDebuffTag(Func<List<string>> resistances) => _resistances = resistances;

    public UIBestiaryEntryInfoPage.BestiaryInfoCategory ElementCategory
        => UIBestiaryEntryInfoPage.BestiaryInfoCategory.Stats;

    public UIElement ProvideUIElement(BestiaryUICollectionInfo info)
    {
        List<string> rows = _resistances()?.Where(line => !string.IsNullOrWhiteSpace(line)).ToList();
        if (rows == null || rows.Count == 0)
            return null;

        UIPanel panel = new(Main.Assets.Request<Texture2D>("Images/UI/Bestiary/Stat_Panel"), null, 12, 7)
        {
            Width = new StyleDimension(-11f, 1f),
            Height = new StyleDimension(26f + rows.Count * 28f, 0f),
            BackgroundColor = new Color(43, 56, 101),
            BorderColor = Color.Transparent,
            Left = new StyleDimension(3f, 0f),
            PaddingLeft = 32f
        };
        panel.SetPadding(0f);
        panel.Append(new UIText(Language.GetText("Mods.DummyForge.UI.BestiaryDebuffResistances").Value, 0.8f)
        {
            HAlign = 0.5f,
            VAlign = 0f,
            Top = new StyleDimension(4f, 0f)
        });
        for (int i = 0; i < rows.Count; i++)
        {
            panel.Append(new UIText(ResidentDebuffs.DisplayName(rows[i]), 0.8f)
            {
                HAlign = 0f,
                VAlign = 0f,
                TextOriginX = 0f,
                Left = new StyleDimension(28f, 0f),
                Top = new StyleDimension(26f + i * 28f, 0f),
                DynamicallyScaleDownToWidth = true
            });
        }
        return new IconListPanel(panel, rows);
    }

    // Draws the buff icon of every row on the left of the panel and shows the
    // debuff description as a hover tooltip, like the vanilla buff entries do.
    private sealed class IconListPanel : UIPanel
    {
        private readonly List<string> _rows;

        public IconListPanel(UIPanel inner, List<string> rows) : base(
            Main.Assets.Request<Texture2D>("Images/UI/Bestiary/Stat_Panel"), null, 12, 7)
        {
            _rows = rows;
            Width = inner.Width;
            Height = inner.Height;
            Left = inner.Left;
            inner.Left = new StyleDimension(0f, 0f);
            BackgroundColor = inner.BackgroundColor;
            BorderColor = inner.BorderColor;
            SetPadding(0f);
            Append(inner);
        }

        protected override void DrawChildren(SpriteBatch spriteBatch)
        {
            base.DrawChildren(spriteBatch);
            Rectangle bounds = GetDimensions().ToRectangle();
            Rectangle cursor = new(Main.mouseX, Main.mouseY, 1, 1);
            int hovered = -1;
            for (int i = 0; i < _rows.Count; i++)
            {
                Texture2D icon = ResidentBuffArt.For(_rows[i]);
                if (icon != null)
                {
                    float scale = 24f / icon.Height;
                    spriteBatch.Draw(icon, new Vector2(bounds.X + 6f, bounds.Y + 22f + i * 28f),
                        null, Color.White, 0f, default(Vector2), scale, SpriteEffects.None, 0f);
                }
                if (hovered < 0 && new Rectangle(bounds.X + 28, bounds.Y + 24 + i * 28,
                        bounds.Width - 32, 26).Contains(cursor))
                {
                    hovered = i;
                }
            }
            // The description tooltip goes through the game's own mouse-text
            // queue (the same one buff slots use): it is drawn in a later
            // interface layer, so it stays on top of every other panel instead
            // of being covered by the tags drawn after this one.
            if (hovered >= 0)
            {
                int id = ResidentDebuffs.Resolve(_rows[hovered]);
                if (id >= 0)
                {
                    string tip = Main.GetBuffTooltip(Main.LocalPlayer, id);
                    Main.instance.MouseTextHackZoom(Lang.GetBuffName(id), 0, 0, tip);
                }
            }
        }
    }
}

// A panel with a square artwork thumbnail on its left, used by the source and
// biome tags.
internal sealed class ThumbnailPanel : UIPanel
{
    private readonly Texture2D _icon;

    public ThumbnailPanel(UIPanel inner, Texture2D icon) : base(
        Main.Assets.Request<Texture2D>("Images/UI/Bestiary/Stat_Panel"), null, 12, 7)
    {
        _icon = icon;
        Width = inner.Width;
        Height = inner.Height;
        Left = inner.Left;
        inner.Left = new StyleDimension(0f, 0f);
        BackgroundColor = inner.BackgroundColor;
        BorderColor = inner.BorderColor;
        SetPadding(0f);
        Append(inner);
    }

    protected override void DrawChildren(SpriteBatch spriteBatch)
    {
        base.DrawChildren(spriteBatch);
        if (_icon == null)
            return;
        Rectangle bounds = GetDimensions().ToRectangle();
        float scale = 24f / _icon.Height;
        spriteBatch.Draw(_icon, new Vector2(bounds.X + 6f, bounds.Center.Y - 12f),
            null, Color.White, 0f, default(Vector2), scale, SpriteEffects.None, 0f);
    }
}
