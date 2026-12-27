using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent.Bestiary;
using Terraria.GameContent.UI.Elements;
using Terraria.UI;

namespace DummyForge.UI;

// A tag shown at the bottom of a resident's bestiary page, displaying the
// preferred biome typed in the "Info Bestiario" tab. The source-mod tag is
// added automatically by tModLoader for every ModNPC.
internal sealed class ResidentBiomeTag : IBestiaryInfoElement
{
    private readonly Func<string> _biome;

    public ResidentBiomeTag(Func<string> biome) => _biome = biome;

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
        panel.PaddingRight = 5f;
        panel.Append(new UIText(value, 0.8f)
        {
            HAlign = 0f,
            Left = new StyleDimension(10f, 0f),
            TextOriginX = 0f,
            VAlign = 0.5f,
            DynamicallyScaleDownToWidth = true
        });
        return panel;
    }
}

// The flavor text of a resident's bestiary page: the description typed in the
// "Info Bestiario" tab. Placed in the vanilla FlavorText category, right
// under the portrait, like every other NPC description.
internal sealed class ResidentDescriptionTag : IBestiaryInfoElement, ICategorizedBestiaryInfoElement
{
    private readonly Func<string> _description;

    public ResidentDescriptionTag(Func<string> description) => _description = description;

    public UIBestiaryEntryInfoPage.BestiaryInfoCategory ElementCategory => UIBestiaryEntryInfoPage.BestiaryInfoCategory.FlavorText;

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