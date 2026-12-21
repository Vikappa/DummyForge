using System;
using System.Collections.Generic;
using DummyForge.Config;
using DummyForge.Content.Tiles;
using DummyForge.Systems;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.UI;

namespace DummyForge.UI;

public sealed class ForgeInterface : ModSystem
{
    private enum Screen { Wardrobe, Designer, Residents }
    private enum OutfitSlot { Vanity, Dye, Weapon, Wings, Trinket, WingsDye, TrinketDye }

    private static readonly Color Panel = new(33, 43, 79, 245);
    private static readonly Color Card = new(48, 62, 115);
    private static readonly Color Border = new(18, 24, 50);
    private static readonly Color Accent = new(220, 216, 145);
    private static readonly Color Text = Color.White;
    private static readonly Color Muted = new(200, 206, 225);
    private static readonly string[] OutfitKeys = { "Head", "Body", "Legs" };

    private bool _open;
    private bool _draggingStats;
    private bool _pending;
    private uint _pendingSince;
    private uint _requestSerial;
    private uint _pendingRequest;
    private Point16 _origin;
    private Screen _screen;
    private ResidentProfile _draft;
    private NativeResidentEditor _editor;
    private int _page;
    private int _confirmSlot = -1;
    private string _confirmId = "";
    private string _status = "";
    private bool _error;
    private readonly Item[] _vanityDisplay = new Item[13];

    // Configuration-driven edit: the native editor runs over a copy of an
    // existing resident. Saving overwrites the slot in place (same index,
    // NPC and house); cancelling drops the copy.
    private bool _configEditOpen;
    private int _configEditSlot = -1;
    private string _configEditId = "";
    private ResidentProfile _configEditProfile;
    private uint _configEditRequest;
    private uint _configEditSince;

    public void Toggle(Point16 origin)
    {
        if (_configEditOpen)
            return;
        if (_open && _origin == origin)
        {
            Close();
            return;
        }
        if (!ResidentWorld.CanManage(Main.LocalPlayer) || !ForgeTile.CanUse(Main.LocalPlayer, origin))
            return;

        Close();
        _origin = origin;
        _open = true;
        _screen = Screen.Wardrobe;
        _draft = new ResidentProfile();
        for (int i = 0; i < _vanityDisplay.Length; i++)
            _vanityDisplay[i] = new Item();
        _page = 0;
        _confirmSlot = -1;
        Main.LocalPlayer.chest = -1;
        Main.LocalPlayer.SetTalkNPC(-1);
        Main.playerInventory = true;
        SoundEngine.PlaySound(SoundID.MenuOpen);
    }

    public void Close()
    {
        _editor?.Close();
        _editor = null;
        _open = false;
        _draggingStats = false;
        _pending = false;
        _confirmSlot = -1;
        _draft = null;
        _status = "";
        CloseConfigEdit();
    }

    public override void UpdateUI(GameTime gameTime)
    {
        if (_configEditOpen)
        {
            UpdateConfigEdit(gameTime);
            return;
        }
        if (!_open)
            return;
        if (Main.gameMenu || !ResidentWorld.CanManage(Main.LocalPlayer) || Main.LocalPlayer.chest != -1 || Main.LocalPlayer.talkNPC != -1 ||
            !ForgeTile.CanUse(Main.LocalPlayer, _origin) || (_screen != Screen.Designer && !Main.playerInventory))
        {
            Close();
            return;
        }
        if (_pending && unchecked(Main.GameUpdateCount - _pendingSince) > 600u)
        {
            _pending = false;
            SetStatus("Timeout", true);
        }
        if (_screen == Screen.Designer)
        {
            Main.LocalPlayer.mouseInterface = true;
            PlayerInput.LockVanillaMouseScroll("DummyForge");
            if (Main.playerInventory && !_pending)
            {
                BackFromEditor();
                return;
            }
            _editor?.Update(gameTime, _pending);
        }
    }

    public override void PostUpdateInput()
    {
        if ((_configEditOpen || (_open && _screen == Screen.Designer)) && _editor?.IsTyping == true)
            PlayerInput.WritingText = true;
    }

    private void OpenEditor()
    {
        _status = "";
        try
        {
            _editor = new NativeResidentEditor(_draft, BackFromEditor, ConfirmResident);
        }
        catch (Exception ex)
        {
            // The native editor reparents vanilla creation UI. A game update that
            // restructures it must degrade to a message instead of throwing.
            _editor = null;
            SetStatus("EditorUnavailable", true);
            System.Diagnostics.Debug.WriteLine("DummyForge: native editor unavailable: " + ex);
            return;
        }
        _screen = Screen.Designer;
        Main.playerInventory = false;
    }

    private void BackFromEditor()
    {
        _editor?.Capture();
        _editor?.Close();
        _editor = null;
        _screen = Screen.Wardrobe;
        Main.playerInventory = true;
        _status = "";
    }

    private void ConfirmResident()
    {
        if (string.IsNullOrWhiteSpace(_draft.Name))
        {
            SetStatus("MissingName", true);
            return;
        }
        DummyForgeMod.RequestCreate(BeginRequest(), _origin, _draft);
    }

    // Opens the native editor over a copy of an existing resident, started from
    // the mod configuration catalog. The fullscreen editor replaces the
    // configuration screen; the copy is only written back when saved.
    internal bool OpenConfigEdit(int slot, string id, ResidentProfile profile)
    {
        if (_configEditOpen || _open || !ResidentWorld.CanManage(Main.LocalPlayer))
            return false;
        try
        {
            _editor = new NativeResidentEditor(profile, BackFromConfigEdit, ConfirmConfigEdit,
                Language.GetText("Mods.DummyForge.UI.SaveResident"));
        }
        catch (Exception ex)
        {
            // Same degradation as the forge editor: a restructuring game update
            // must not throw while opening.
            _editor = null;
            System.Diagnostics.Debug.WriteLine("DummyForge: native editor unavailable: " + ex);
            return false;
        }
        _configEditOpen = true;
        _configEditSlot = slot;
        _configEditId = id;
        _configEditProfile = profile;
        _configEditRequest = 0;
        _status = "";
        _error = false;
        Main.playerInventory = false;
        if (Main.InGameUI.IsVisible)
            Main.InGameUI.SetState(null);
        SoundEngine.PlaySound(SoundID.MenuOpen);
        return true;
    }

    private void UpdateConfigEdit(GameTime gameTime)
    {
        if (Main.gameMenu || !ResidentWorld.CanManage(Main.LocalPlayer) ||
            Main.LocalPlayer.chest != -1 || Main.LocalPlayer.talkNPC != -1)
        {
            CloseConfigEdit();
            return;
        }
        if (_configEditRequest != 0)
        {
            if (ResidentConfig.LastResult is { } result && result.Request == _configEditRequest)
            {
                _configEditRequest = 0;
                if (result.Result == ForgeResult.Edited)
                {
                    CloseConfigEdit();
                    Main.NewText(L("Edited"), Accent);
                    SoundEngine.PlaySound(SoundID.ResearchComplete);
                    return;
                }
                SetStatus(result.Result.ToString(), true);
            }
            else if (unchecked(Main.GameUpdateCount - _configEditSince) > 600u)
            {
                _configEditRequest = 0;
                SetStatus("Timeout", true);
            }
        }
        Main.LocalPlayer.mouseInterface = true;
        PlayerInput.LockVanillaMouseScroll("DummyForge");
        _editor?.Update(gameTime, _configEditRequest != 0);
    }

    private void BackFromConfigEdit()
    {
        if (_configEditRequest != 0)
            return;
        CloseConfigEdit();
    }

    private void ConfirmConfigEdit()
    {
        if (_configEditRequest != 0 || _configEditProfile == null)
            return;
        if (string.IsNullOrWhiteSpace(_configEditProfile.Name))
        {
            SetStatus("MissingName", true);
            return;
        }
        _configEditRequest = ++_requestSerial;
        _configEditSince = Main.GameUpdateCount;
        _status = "";
        _error = false;
        DummyForgeMod.RequestConfigEdit(_configEditRequest, _configEditSlot, _configEditId, _configEditProfile);
    }

    private void CloseConfigEdit()
    {
        if (!_configEditOpen)
            return;
        _editor?.Close();
        _editor = null;
        _configEditOpen = false;
        _configEditSlot = -1;
        _configEditId = "";
        _configEditProfile = null;
        _configEditRequest = 0;
        _status = "";
        _error = false;
    }

    public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
    {
        int index = layers.FindIndex(layer => layer.Name == "Vanilla: Mouse Text");
        if (index >= 0)
            layers.Insert(index, new LegacyGameInterfaceLayer("DummyForge: Forge", Draw, InterfaceScaleType.UI));
    }

    private Rectangle Bounds()
    {
        int width = 490;
        int height = _screen == Screen.Wardrobe ? 512 : 420;
        int screenWidth = (int)(Main.screenWidth / Main.UIScale);
        int screenHeight = (int)(Main.screenHeight / Main.UIScale);
        int x = Math.Clamp((screenWidth - width) / 2 + 130, 6, Math.Max(6, screenWidth - width - 6));
        int y = Math.Clamp((screenHeight - height) / 2 + 55, 6, Math.Max(6, screenHeight - height - 6));
        return new Rectangle(x, y, width, height);
    }

    private bool Draw()
    {
        if (_configEditOpen)
        {
            _editor?.Draw(Main.spriteBatch, _configEditRequest != 0, _status, _error);
            return true;
        }

        if (!_open || _draft == null)
            return true;

        if (_screen == Screen.Designer)
        {
            _editor?.Draw(Main.spriteBatch, _pending, _status, _error);
            return true;
        }

        Rectangle panel = Bounds();
        if (Hovered(panel) || _draggingStats)
        {
            Main.LocalPlayer.mouseInterface = true;
            PlayerInput.LockVanillaMouseScroll("DummyForge");
        }

        SpriteBatch batch = Main.spriteBatch;
        Box(batch, panel, Panel, Border);
        Rectangle close = new(panel.Right - 78, panel.Y + 10, 64, 30);
        Label(batch, L(_screen switch { Screen.Wardrobe => "Wardrobe", Screen.Designer => "Designer", _ => "Residents" }),
            panel.X + 16, panel.Y + 14, Text, 1.08f);
        if (Button(batch, close, L("Close")))
        {
            Close();
            SoundEngine.PlaySound(SoundID.MenuClose);
            return true;
        }
        Fill(batch, new Rectangle(panel.X + 14, panel.Y + 48, panel.Width - 28, 1), Border);

        switch (_screen)
        {
            case Screen.Wardrobe: DrawWardrobe(batch, panel); break;
            case Screen.Residents: DrawResidents(batch, panel); break;
        }
        return true;
    }

    private void DrawWardrobe(SpriteBatch batch, Rectangle panel)
    {
        int x = panel.X + 16;
        int y = panel.Y + 57;
        Label(batch, L("CopyHelp"), x, y, Muted, 0.8f);
        Label(batch, L("RemoveHelp"), x, y + 20, Muted, 0.8f);
        Label(batch, L("AllOptional"), x, y + 40, Accent, 0.8f);

        for (int i = 0; i < 3; i++)
        {
            int column = x + 95 + i * 85;
            Label(batch, L(OutfitKeys[i]), column, y + 65, Text, 0.8f);
            DrawAppearanceSlot(batch, ref _draft.Vanity[i], new Rectangle(column, y + 86, 45, 45), i, OutfitSlot.Vanity);
            DrawAppearanceSlot(batch, ref _draft.Dyes[i], new Rectangle(column, y + 138, 45, 45), i, OutfitSlot.Dye);
        }
        Label(batch, L("Vanity"), x, y + 100, Muted, 0.75f);
        Label(batch, L("Dyes"), x, y + 152, Muted, 0.75f);
        Label(batch, L("Weapon"), x + 367, y + 65, Text, 0.85f);
        DrawAppearanceSlot(batch, ref _draft.Weapon, new Rectangle(x + 371, y + 86, 45, 45), 0, OutfitSlot.Weapon);
        Label(batch, L("Optional"), x + 361, y + 140, Muted, 0.7f);

        // Cosmetic accessories: wings and three trinket slots (capes, necklaces, ...)
        // each get their own slot plus a dedicated dye, stacked like the outfit columns.
        Label(batch, L("Wings"), x + 95, y + 190, Text, 0.8f);
        for (int i = 0; i < ResidentProfile.TrinketCount; i++)
            Label(batch, $"{L("Trinket")} {i + 1}", x + 180 + i * 85, y + 190, Text, 0.8f);
        DrawAppearanceSlot(batch, ref _draft.Wings, new Rectangle(x + 95, y + 211, 45, 45), 0, OutfitSlot.Wings);
        for (int i = 0; i < ResidentProfile.TrinketCount; i++)
            DrawAppearanceSlot(batch, ref _draft.Trinkets[i], new Rectangle(x + 180 + i * 85, y + 211, 45, 45), i, OutfitSlot.Trinket);
        Label(batch, L("Dyes"), x, y + 277, Muted, 0.75f);
        DrawAppearanceSlot(batch, ref _draft.WingsDye, new Rectangle(x + 95, y + 263, 45, 45), 0, OutfitSlot.WingsDye);
        for (int i = 0; i < ResidentProfile.TrinketCount; i++)
            DrawAppearanceSlot(batch, ref _draft.TrinketDyes[i], new Rectangle(x + 180 + i * 85, y + 263, 45, 45), i, OutfitSlot.TrinketDye);

        DrawStats(batch, new Rectangle(x, y + 319, panel.Width - 32, 54));

        DrawStatus(batch, panel.X + 16, panel.Bottom - 77, panel.Width - 32);
        if (Button(batch, new Rectangle(x, panel.Bottom - 45, 222, 32), L("Create"), true, ResidentWorld.Used < ResidentWorld.Capacity))
        {
            OpenEditor();
        }
        if (Button(batch, new Rectangle(x + 232, panel.Bottom - 45, 225, 32),
            $"{L("Residents")}  {ResidentWorld.Used}/{ResidentWorld.Capacity}"))
        {
            _screen = Screen.Residents;
            _status = "";
        }
    }

    private void DrawStats(SpriteBatch batch, Rectangle bounds)
    {
        Rectangle area = new(bounds.X, bounds.Y + 22, bounds.Width, 30);
        string weak = L("Weak");
        string strong = L("Strong");
        int weakWidth = (int)Measure(weak, 0.8f);
        int strongWidth = (int)Measure(strong, 0.8f);
        int gap = 12;
        int left = area.Left + weakWidth + gap;
        int length = area.Width - weakWidth - strongWidth - 2 * gap;
        if (Clicked(area))
            _draggingStats = true;
        if (!Main.mouseLeft || PlayerInput.IgnoreMouseInterface)
            _draggingStats = false;
        if (_draggingStats)
        {
            Main.LocalPlayer.mouseInterface = true;
            float fraction = Math.Clamp((Main.mouseX - left) / (float)length, 0f, 1f);
            _draft.Rank = (int)MathF.Round(fraction * ResidentProfile.MaxRank);
        }

        Label(batch, L("BaseStats"), bounds.Left, bounds.Top, Accent, 0.8f);
        int center = area.Center.Y;
        Label(batch, weak, area.Left, center - (int)(10 * 0.8f), Muted, 0.8f);
        Label(batch, strong, area.Right - strongWidth, center - (int)(10 * 0.8f), Muted, 0.8f);
        int filled = length * _draft.Rank / ResidentProfile.MaxRank;
        Box(batch, new Rectangle(left - 2, center - 5, length + 4, 10), Card, Border);
        Fill(batch, new Rectangle(left, center - 3, filled, 6), Accent);
        Texture2D knob = TextureAssets.ColorSlider.Value;
        batch.Draw(knob, new Vector2(left + filled - knob.Width / 2, center - knob.Height / 2),
            _draggingStats || Hovered(area) ? Accent : Color.White);
    }

    private void DrawAppearanceSlot(SpriteBatch batch, ref Item item, Rectangle rect, int slot, OutfitSlot kind)
    {
        int context = kind switch
        {
            OutfitSlot.Vanity => ItemSlot.Context.EquipArmorVanity,
            OutfitSlot.Dye => ItemSlot.Context.DisplayDollDye,
            OutfitSlot.Wings => ItemSlot.Context.EquipAccessory,
            OutfitSlot.Trinket => ItemSlot.Context.EquipAccessory,
            OutfitSlot.WingsDye => ItemSlot.Context.DisplayDollDye,
            OutfitSlot.TrinketDye => ItemSlot.Context.DisplayDollDye,
            _ => ItemSlot.Context.InventoryItem
        };
        float previousScale = Main.inventoryScale;
        Main.inventoryScale = rect.Width / (float)TextureAssets.InventoryBack.Width();
        if (Hovered(rect))
        {
            if (!PlayerInput.IgnoreMouseInterface)
            {
                if (Main.mouseRight && Main.mouseRightRelease)
                {
                    Main.mouseRightRelease = false;
                    item = new Item();
                    SoundEngine.PlaySound(SoundID.Grab);
                }
                else if (Clicked(rect))
                {
                    Item cursor = Main.mouseItem;
                    if (!cursor.IsAir)
                    {
                        bool valid = kind switch
                        {
                            OutfitSlot.Vanity => ResidentProfile.AcceptsVanity(cursor, slot),
                            OutfitSlot.Dye => ResidentProfile.AcceptsDye(cursor),
                            OutfitSlot.Wings => ResidentProfile.AcceptsWings(cursor),
                            OutfitSlot.Trinket => ResidentProfile.AcceptsTrinket(cursor),
                            OutfitSlot.WingsDye => ResidentProfile.AcceptsDye(cursor),
                            OutfitSlot.TrinketDye => ResidentProfile.AcceptsDye(cursor),
                            _ => ResidentProfile.AcceptsWeapon(cursor)
                        };
                        if (valid)
                        {
                            item = ResidentProfile.CopyAppearance(cursor);
                            SoundEngine.PlaySound(SoundID.Grab);
                            _status = "";
                        }
                        else
                            SetStatus("WrongItem", true);
                    }
                }
            }
            if (!item.IsAir)
                ItemSlot.MouseHover(ref item, context);
        }
        Vector2 position = new(rect.X, rect.Y);
        switch (kind)
        {
            case OutfitSlot.Vanity:
                _vanityDisplay[slot + 10] = item;
                ItemSlot.Draw(batch, _vanityDisplay, context, slot + 10, position);
                break;
            case OutfitSlot.Dye:
                ItemSlot.Draw(batch, _draft.Dyes, context, slot, position);
                break;
            case OutfitSlot.Trinket:
                ItemSlot.Draw(batch, _draft.Trinkets, context, slot, position);
                break;
            case OutfitSlot.TrinketDye:
                ItemSlot.Draw(batch, _draft.TrinketDyes, context, slot, position);
                break;
            default:
                ItemSlot.Draw(batch, ref item, context, position);
                break;
        }
        Main.inventoryScale = previousScale;
    }

    private void DrawResidents(SpriteBatch batch, Rectangle panel)
    {
        int x = panel.X + 16;
        int y = panel.Y + 55;
        Label(batch, $"{ResidentWorld.Used} / {ResidentWorld.Capacity} {L("Occupied")}", x, y, Muted, 0.85f);
        const int rows = 9;
        int pageCount = (ResidentWorld.Capacity + rows - 1) / rows;
        for (int row = 0; row < rows; row++)
        {
            int slot = _page * rows + row;
            ResidentProfile data = ResidentWorld.Get(slot);
            Rectangle line = new(x, y + 25 + row * 30, panel.Width - 32, 28);
            Box(batch, line, Card, Border);
            Label(batch, $"{slot + 1:D3}", line.X + 7, line.Y + 4, Accent, 0.82f);
            Label(batch, Fit(data?.Name ?? L("Free"), 270, 0.8f), line.X + 46, line.Y + 5,
                data != null ? Text : Muted, 0.8f);
            if (data != null)
            {
                bool confirm = _confirmSlot == slot && _confirmId == data.Id;
                if (Button(batch, new Rectangle(line.Right - 105, line.Y + 2, 103, 24),
                    L(confirm ? "ConfirmReset" : "Reset"), enabled: !_pending))
                {
                    if (confirm)
                    {
                        DummyForgeMod.RequestReset(BeginRequest(), _origin, slot, data.Id);
                        _confirmSlot = -1;
                    }
                    else
                    {
                        _confirmSlot = slot;
                        _confirmId = data.Id;
                        SetStatus("ResetWarning", true);
                    }
                }
            }
        }
        DrawStatus(batch, x, panel.Bottom - 67, panel.Width - 32);
        if (Button(batch, new Rectangle(x, panel.Bottom - 38, 90, 29), L("Back"), enabled: !_pending))
        {
            _screen = Screen.Wardrobe;
            _confirmSlot = -1;
            _status = "";
        }
        if (Button(batch, new Rectangle(x + 219, panel.Bottom - 38, 35, 29), "<", enabled: !_pending && _page > 0))
        {
            _page--;
            _confirmSlot = -1;
        }
        Center(batch, $"{_page + 1}/{pageCount}", new Rectangle(x + 256, panel.Bottom - 38, 88, 29), Text, 0.9f);
        if (Button(batch, new Rectangle(x + 344, panel.Bottom - 38, 35, 29), ">", enabled: !_pending && _page < pageCount - 1))
        {
            _page++;
            _confirmSlot = -1;
        }
    }

    private uint BeginRequest()
    {
        _pending = true;
        _pendingSince = Main.GameUpdateCount;
        return _pendingRequest = ++_requestSerial;
    }

    internal void OnResult(uint request, ForgeResult result, int slot)
    {
        if (!_open || !_pending || request != _pendingRequest)
        {
            Main.NewText(L(result.ToString()), result is ForgeResult.Created or ForgeResult.Reset ? Accent : Color.OrangeRed);
            return;
        }
        _pending = false;
        _confirmSlot = -1;
        SetStatus(result.ToString(), result is not (ForgeResult.Created or ForgeResult.Reset));
        if (result == ForgeResult.Created)
        {
            _editor?.Close();
            _editor = null;
            _draft = new ResidentProfile();
            _screen = Screen.Residents;
            Main.playerInventory = true;
            _page = Math.Max(0, slot / 9);
            SoundEngine.PlaySound(SoundID.ResearchComplete);
        }
        if (result == ForgeResult.Reset)
            SoundEngine.PlaySound(SoundID.MenuTick);
    }

    private void SetStatus(string key, bool error)
    {
        _status = L(key);
        _error = error;
    }

    private void DrawStatus(SpriteBatch batch, int x, int y, int width)
    {
        if (!string.IsNullOrEmpty(_status))
            Label(batch, Fit(_status, width, 0.75f), x, y, _error ? new Color(246, 170, 123) : Accent, 0.75f);
    }

    private static string L(string key) => Language.GetTextValue("Mods.DummyForge.UI." + key);
    private static bool Hovered(Rectangle rect) => rect.Contains(Main.mouseX, Main.mouseY);

    private static bool Clicked(Rectangle rect)
    {
        if (!Hovered(rect) || !Main.mouseLeft || !Main.mouseLeftRelease || PlayerInput.IgnoreMouseInterface)
            return false;
        Main.mouseLeftRelease = false;
        return true;
    }

    private static bool Button(SpriteBatch batch, Rectangle rect, string label, bool primary = false, bool enabled = true)
    {
        bool hover = enabled && Hovered(rect);
        Color fill = primary ? new Color(73, 94, 171) : new Color(63, 82, 151);
        if (!enabled) fill = Card;
        if (hover) fill = Color.Lerp(fill, Accent, 0.25f);
        Box(batch, rect, fill, hover ? Accent : Border);
        Center(batch, Fit(label, rect.Width - 8, 0.85f), rect, enabled ? Text : Muted, 0.85f);
        if (!enabled || !Clicked(rect))
            return false;
        SoundEngine.PlaySound(SoundID.MenuTick);
        return true;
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

    private static string Fit(string text, float width, float scale)
    {
        if (Measure(text, scale) <= width)
            return text;
        while (text.Length > 0 && Measure(text + "…", scale) > width)
            text = text[..^1];
        return text + "…";
    }
}
