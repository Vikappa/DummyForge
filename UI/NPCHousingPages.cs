using System;
using System.Collections.Generic;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI.Gamepad;

namespace DummyForge.UI;

// Pagination for the inventory town NPC page (Main.DrawNPCHousesInUI, drawn when
// the inventory is on the town NPC tab). Vanilla lays out one square per town NPC
// in columns that flow right-to-left and, when a fourth column would start, gives
// up by hiding the adjacent icon section (hidePVPIcons); with many residents -
// DummyForge allows up to 150 - there is no way to page through them.
//
// This hook replaces the vanilla method with the same layout capped at three
// columns. When every square fits, the result is identical to vanilla. Otherwise
// the squares are split into pages and < > controls with an "x/y" indicator are
// drawn in a strip reserved at the bottom of the panel, styled like the forge
// interface. Clicking a square keeps the vanilla behaviour (Housing Query icon,
// mouseNPCIndex/mouseNPCType for moving a resident), so the world-side housing
// logic is untouched.
public sealed class NPCHousingPages : ModSystem
{
    // Vanilla geometry, reproduced exactly: the first column sits at
    // x = screenWidth - 64 - 28, every wrap shifts the column 48px left, squares
    // are spaced 56px (scaled) apart starting at y = 174 + mH, and the drawing
    // area ends at screenHeight - 80. The fourth column (offset -144) is where
    // vanilla stops; pages stop there too.
    private const int ColumnStep = -48;
    private const int FourthColumnOffset = -144;
    private const int PageButtonReserve = 44; // px reserved at the bottom for the controls when paginating

    // Forge interface palette, so the controls match the rest of the mod.
    private static readonly Color Card = new(48, 62, 115);
    private static readonly Color Border = new(18, 24, 50);
    private static readonly Color Accent = new(220, 216, 145);
    private static readonly Color Muted = new(200, 206, 225);

    private static int _page;
    private static readonly List<int> _heads = new();

    // Main._npcIndexWhoHoldsHeadIndex (internal), Main._npcTypesThatAlreadyDrewAHead
    // (private), Main.mH and Main.hidePVPIcons (private static) are not reachable
    // directly; cached once when the hook is applied.
    private static FieldInfo _holdersField;
    private static FieldInfo _typesField;
    private static FieldInfo _mapHeightField;
    private static FieldInfo _hidePvpField;

    public override void Load()
    {
        _page = 0;
        Type mainType = typeof(Main);
        _holdersField = mainType.GetField("_npcIndexWhoHoldsHeadIndex", BindingFlags.Instance | BindingFlags.NonPublic);
        _typesField = mainType.GetField("_npcTypesThatAlreadyDrewAHead", BindingFlags.Instance | BindingFlags.NonPublic);
        _mapHeightField = mainType.GetField("mH", BindingFlags.Static | BindingFlags.NonPublic);
        _hidePvpField = mainType.GetField("hidePVPIcons", BindingFlags.Static | BindingFlags.NonPublic);
        MethodInfo method = mainType.GetMethod("DrawNPCHousesInUI", BindingFlags.Instance | BindingFlags.NonPublic);
        if (method != null && _holdersField != null && _typesField != null && _mapHeightField != null && _hidePvpField != null)
            MonoModHooks.Add(method, new Action<Main>(ReplaceDrawNPCHousesInUI));
        else
            Mod.Logger.Warn("DummyForge could not hook Main.DrawNPCHousesInUI; the town NPC page will not be paginated.");
    }

    // Full replacement of Main.DrawNPCHousesInUI: the vanilla layout and
    // interactions, plus pagination when the squares do not fit.
    private static void ReplaceDrawNPCHousesInUI(Main instance)
    {
        int[] holders = (int[])_holdersField.GetValue(instance);
        List<int> typesDrawn = (List<int>)_typesField.GetValue(instance);
        int mapHeight = (int)_mapHeightField.GetValue(null);

        UILinkPointNavigator.Shortcuts.NPCS_LastHovered = -2;
        // Vanilla area check for the first column: keep world clicks from
        // passing through the panel.
        if (Main.mouseX > Main.screenWidth - 64 - 28
            && Main.mouseX < (int)((float)(Main.screenWidth - 64 - 28) + 56f * Main.inventoryScale)
            && Main.mouseY > 174 + mapHeight
            && Main.mouseY < (int)((float)(174 + mapHeight) + 448f * Main.inventoryScale)
            && !PlayerInput.IgnoreMouseInterface)
        {
            Main.player[Main.myPlayer].mouseInterface = true;
        }

        // Vanilla head assignment: one square per unique town NPC type; the first
        // active NPC of a type claims it. The bounds guards keep mod heads safe
        // even if the housing UI set did not grow with the head textures.
        typesDrawn.Clear();
        Array.Fill(holders, -1);
        for (int j = 0; j < 200; j++)
        {
            NPC npc = Main.npc[j];
            if (!npc.active || typesDrawn.Contains(npc.type) || npc.ModNPC?.TownNPCStayingHomeless == true)
                continue;
            int head = TownNPCProfiles.GetHeadIndexSafe(npc);
            if (head > 0 && head < holders.Length
                && (head >= NPCHeadID.Sets.CannotBeDrawnInHousingUI.Length || !NPCHeadID.Sets.CannotBeDrawnInHousingUI[head])
                && holders[head] == -1)
            {
                holders[head] = j;
                typesDrawn.Add(npc.type);
            }
        }

        // Squares to draw: the Housing Query icon (head 0) always comes first,
        // then every assigned head in ascending index order, so pages stay
        // stable between frames.
        _heads.Clear();
        _heads.Add(NPCHeadID.HousingQuery);
        for (int k = 1; k < TextureAssets.NpcHead.Length && k < holders.Length; k++)
        {
            if (holders[k] != -1)
                _heads.Add(k);
        }
        int total = _heads.Count;

        // Capacity: how many squares fit in three columns with the vanilla bottom
        // limit. When they all fit the panel stays identical to vanilla;
        // otherwise a bottom strip is reserved for the controls and the squares
        // are split into pages.
        int limit = Main.screenHeight - 80;
        int fit = CountFit(total, limit, mapHeight);
        if (fit < total)
        {
            limit -= PageButtonReserve;
            fit = Math.Max(1, CountFit(total, limit, mapHeight));
        }
        int pageCount = (total + fit - 1) / fit;
        _page = Math.Clamp(_page, 0, pageCount - 1);
        int start = _page * fit;
        int count = Math.Min(fit, total - start);

        // Vanilla resets it every frame; three columns never overflow.
        _hidePvpField.SetValue(null, false);

        // Draw the current page with the vanilla column layout and interactions.
        string hoverText = "";
        int row = 0;
        int rowOffset = 0;
        int columnOffset = 0;
        int drawn = 0;
        int perColumn = 0;
        UILinkPointNavigator.Shortcuts.NPCS_IconsPerColumn = 1;
        for (int i = start; i < start + count; i++)
        {
            int head = _heads[i];
            int npcIndex = holders[head]; // -1 for the Housing Query icon
            int x = Main.screenWidth - 64 - 28 + columnOffset;
            int y = (int)((float)(174 + mapHeight) + (float)(row * 56) * Main.inventoryScale) + rowOffset;
            if (y > limit)
            {
                columnOffset += ColumnStep;
                if (columnOffset <= FourthColumnOffset)
                    break; // a page never holds more than three columns
                rowOffset -= y - (174 + mapHeight);
                x = Main.screenWidth - 64 - 28 + columnOffset;
                y = (int)((float)(174 + mapHeight) + (float)(row * 56) * Main.inventoryScale) + rowOffset;
                UILinkPointNavigator.Shortcuts.NPCS_IconsPerColumn = perColumn;
                perColumn = 0;
            }
            if (Main.mouseX >= x && (float)Main.mouseX <= (float)x + (float)TextureAssets.InventoryBack.Value.Width * Main.inventoryScale
                && Main.mouseY >= y && (float)Main.mouseY <= (float)y + (float)TextureAssets.InventoryBack.Value.Height * Main.inventoryScale)
            {
                UILinkPointNavigator.Shortcuts.NPCS_LastHovered = npcIndex;
                Main.mouseText = true;
                hoverText = head != NPCHeadID.HousingQuery ? Main.npc[npcIndex].FullName : Lang.inter[8].Value;
                if (!PlayerInput.IgnoreMouseInterface)
                {
                    Main.player[Main.myPlayer].mouseInterface = true;
                    if (Main.mouseLeftRelease && Main.mouseLeft && !PlayerInput.UsingGamepadUI && Main.mouseItem.type == 0)
                    {
                        SoundEngine.PlaySound(SoundID.MenuTick);
                        if (head == NPCHeadID.HousingQuery)
                            instance.SetMouseNPC_ToHousingQuery();
                        else
                            instance.SetMouseNPC(npcIndex, Main.npc[npcIndex].type);
                        Main.mouseLeftRelease = false;
                    }
                }
            }
            if (row <= 98)
                UILinkPointNavigator.SetPosition(600 + row, new Vector2(x, y)
                    + new Vector2(TextureAssets.InventoryBack.Value.Width, TextureAssets.InventoryBack.Value.Height) * 0.75f);
            Texture2D background = TextureAssets.InventoryBack11.Value;
            Color backgroundColor = Main.inventoryBack;
            if (row <= 98 && UILinkPointNavigator.CurrentPoint - 600 == row)
            {
                background = TextureAssets.InventoryBack14.Value;
                backgroundColor = Color.White;
            }
            Main.spriteBatch.Draw(background, new Vector2(x, y), null, backgroundColor, 0f, default(Vector2),
                Main.inventoryScale, SpriteEffects.None, 0f);
            Texture2D headTexture = TextureAssets.NpcHead[head].Value;
            float headScale = 1f;
            float longestSide = Math.Max(headTexture.Width, headTexture.Height);
            if (longestSide > 36f)
                headScale = 36f / longestSide;
            Main.spriteBatch.Draw(headTexture, new Vector2((float)x + 26f * Main.inventoryScale, (float)y + 26f * Main.inventoryScale),
                null, Color.White, 0f, new Vector2(headTexture.Width / 2, headTexture.Height / 2), headScale, SpriteEffects.None, 0f);
            row++;
            drawn++;
            perColumn++;
        }
        UILinkPointNavigator.Shortcuts.NPCS_IconsTotal = drawn;

        if (pageCount > 1)
            DrawPageControls(pageCount);

        // Vanilla trailing tooltip for the hovered square.
        if (hoverText != "" && Main.mouseItem.type == 0)
            instance.MouseText(hoverText, 0, 0);
    }

    // Counts how many squares fit in three columns, mirroring the vanilla wrap
    // arithmetic (a wrapped square restarts at the top of the next column).
    private static int CountFit(int total, int limit, int mapHeight)
    {
        int row = 0;
        int rowOffset = 0;
        int columnOffset = 0;
        for (int i = 0; i < total; i++)
        {
            int y = (int)((float)(174 + mapHeight) + (float)(row * 56) * Main.inventoryScale) + rowOffset;
            if (y > limit)
            {
                columnOffset += ColumnStep;
                if (columnOffset <= FourthColumnOffset)
                    return i; // a fourth column would start: this page is full
                rowOffset -= y - (174 + mapHeight);
            }
            row++;
        }
        return total;
    }

    // < previous-page | x/y | next-page > controls, right-aligned under the first
    // column inside the reserved bottom strip.
    private static void DrawPageControls(int pageCount)
    {
        SpriteBatch batch = Main.spriteBatch;
        int squareWidth = (int)(TextureAssets.InventoryBack.Value.Width * Main.inventoryScale);
        int right = Main.screenWidth - 92 + squareWidth;
        int top = Main.screenHeight - 66;
        Rectangle previous = new(right - 152, top, 35, 29);
        Rectangle indicator = new(right - 111, top, 70, 29);
        Rectangle next = new(right - 35, top, 35, 29);
        Point mouse = new(Main.mouseX, Main.mouseY);
        bool hoverPrevious = previous.Contains(mouse);
        bool hoverNext = next.Contains(mouse);
        if ((hoverPrevious || hoverNext) && !PlayerInput.IgnoreMouseInterface)
            Main.player[Main.myPlayer].mouseInterface = true;
        if (Main.mouseLeftRelease && Main.mouseLeft && !PlayerInput.IgnoreMouseInterface && Main.mouseItem.type == 0)
        {
            if (hoverPrevious && _page > 0)
            {
                _page--;
                SoundEngine.PlaySound(SoundID.MenuTick);
                Main.mouseLeftRelease = false;
            }
            else if (hoverNext && _page < pageCount - 1)
            {
                _page++;
                SoundEngine.PlaySound(SoundID.MenuTick);
                Main.mouseLeftRelease = false;
            }
        }
        DrawButton(batch, previous, "<", _page > 0);
        DrawButton(batch, next, ">", _page < pageCount - 1);
        Center(batch, $"{_page + 1}/{pageCount}", indicator, Color.White, 0.9f);
    }

    // Same look as ForgeInterface.Button.
    private static void DrawButton(SpriteBatch batch, Rectangle rect, string label, bool enabled)
    {
        bool hover = enabled && rect.Contains(Main.mouseX, Main.mouseY);
        Color fill = enabled ? new Color(63, 82, 151) : Card;
        if (hover)
            fill = Color.Lerp(fill, Accent, 0.25f);
        Box(batch, rect, fill, hover ? Accent : Border);
        Center(batch, label, rect, enabled ? Color.White : Muted, 0.85f);
    }

    private static void Box(SpriteBatch batch, Rectangle rect, Color fill, Color border)
    {
        if (rect.Width >= 24 && rect.Height >= 24)
        {
            Utils.DrawSplicedPanel(batch, Main.Assets.Request<Texture2D>("Images/UI/PanelBackground").Value,
                rect.X, rect.Y, rect.Width, rect.Height, 12, 12, 12, 12, fill);
            Utils.DrawSplicedPanel(batch, Main.Assets.Request<Texture2D>("Images/UI/PanelBorder").Value,
                rect.X, rect.Y, rect.Width, rect.Height, 12, 12, 12, 12, border);
        }
        else
        {
            Fill(batch, rect, border);
            Fill(batch, new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2), fill);
        }
    }

    private static void Fill(SpriteBatch batch, Rectangle rect, Color color) => batch.Draw(TextureAssets.MagicPixel.Value, rect, color);

    private static void Label(SpriteBatch batch, string text, int x, int y, Color color, float scale) =>
        Utils.DrawBorderString(batch, text, new Vector2(x, y), color, scale);

    private static void Center(SpriteBatch batch, string text, Rectangle rect, Color color, float scale) =>
        Label(batch, text, rect.Center.X - (int)(Measure(text, scale) / 2), rect.Center.Y - (int)(10 * scale), color, scale);

    private static float Measure(string text, float scale) => FontAssets.MouseText.Value.MeasureString(text).X * scale;
}