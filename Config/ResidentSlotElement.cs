using System;
using System.Collections.Generic;
using DummyForge.Systems;
using DummyForge.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent.UI.Elements;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.Config.UI;
using Terraria.UI;

namespace DummyForge.Config;

public sealed class ResidentSlotElement : ConfigElement
{
    private const float HeaderHeight = 50f;
    private const float RowHeight = 40f;
    private const float RowSpacing = 4f;
    private const float DeleteWidth = 112f;
    private const float EditWidth = 92f;

    private readonly ResidentProfile[] _shownProfiles = new ResidentProfile[ResidentWorld.Capacity];
    private readonly Dictionary<int, UITextPanel<string>> _deleteButtons = new();
    private readonly Dictionary<int, UITextPanel<string>> _editButtons = new();
    private bool _initialized;
    private bool _showingWorld;
    private bool _showingManage;
    private int _confirmSlot = -1;
    private string _confirmId = "";
    private int _pendingSlot = -1;
    private uint? _pending;
    private DateTime _pendingSince;
    private UIText _heading;
    private UIText _status;
    private UIElement _rows;

    private static bool InWorld => !Main.gameMenu && Main.LocalPlayer.active;
    private static bool CanManage => InWorld && ResidentWorld.CanManage(Main.LocalPlayer);
    private static string L(string key) => Language.GetTextValue("Mods.DummyForge.UI." + key);

    public override void OnBind()
    {
        base.OnBind();
        DrawLabel = false;
        TooltipFunction = null;
        _heading = MakeLabel(L("ResidentCatalog"), 0.9f, 8, 6, 16);
        Append(_heading);
        _status = MakeLabel("", 0.75f, 8, 28, 16);
        Append(_status);
        _rows = new UIElement { Top = StyleDimension.FromPixels(HeaderHeight), Width = StyleDimension.FromPercent(1) };
        Append(_rows);
        RefreshCatalog();
    }

    private static UIText MakeLabel(string text, float scale, float left, float top, float reservedWidth)
    {
        UIText label = new(text, scale)
        {
            Left = StyleDimension.FromPixels(left),
            Top = StyleDimension.FromPixels(top),
            Width = StyleDimension.FromPixelsAndPercent(-reservedWidth, 1f),
            TextOriginX = 0f,
            DynamicallyScaleDownToWidth = true
        };
        // UIText normally sets its minimum width to the measured text width.
        // Allow scaling long names to fit the row beside its buttons.
        label.OnInternalTextChange += () => label.MinWidth.Set(0f, 0f);
        label.MinWidth.Set(0f, 0f);
        return label;
    }

    private UIPanel MakeRow(int slot, ResidentProfile profile, float top, bool manage)
    {
        UIPanel row = new()
        {
            Left = StyleDimension.FromPixels(8),
            Top = StyleDimension.FromPixels(top),
            Width = StyleDimension.FromPixelsAndPercent(-16, 1f),
            Height = StyleDimension.FromPixels(RowHeight),
            BackgroundColor = new Color(48, 62, 115),
            BorderColor = new Color(20, 27, 55)
        };
        row.SetPadding(0);
        int reserved = manage ? (int)(EditWidth + DeleteWidth) + 25 : 16;
        UIText name = MakeLabel($"#{slot + 1:D3}  {profile.Name}", 0.85f, 8, 0, reserved);
        name.VAlign = 0.5f;
        row.Append(name);

        if (manage)
        {
            string profileId = profile.Id;
            UITextPanel<string> edit = new(L("EditResident"), 0.75f)
            {
                HAlign = 1f,
                VAlign = 0.5f,
                Left = StyleDimension.FromPixels(-(DeleteWidth + 9f)),
                Width = StyleDimension.FromPixels(EditWidth),
                Height = StyleDimension.FromPixels(28),
                BackgroundColor = new Color(63, 82, 151) * 0.8f
            };
            edit.SetPadding(0);
            edit.OnMouseOver += (_, _) => edit.BorderColor = Color.Gold;
            edit.OnMouseOut += (_, _) => edit.BorderColor = Color.Black;
            edit.OnLeftClick += (_, _) => StartEdit(slot, profileId);
            row.Append(edit);
            _editButtons.Add(slot, edit);

            UITextPanel<string> second = new(L("DeleteSlot"), 0.75f)
            {
                HAlign = 1f,
                VAlign = 0.5f,
                Left = StyleDimension.FromPixels(-5),
                Width = StyleDimension.FromPixels(DeleteWidth),
                Height = StyleDimension.FromPixels(28),
                BackgroundColor = new Color(111, 58, 68)
            };
            second.SetPadding(0);
            second.OnMouseOver += (_, _) => second.BorderColor = Color.Gold;
            second.OnMouseOut += (_, _) => second.BorderColor = Color.Black;
            second.OnLeftClick += (_, _) => Delete(slot, profileId);
            row.Append(second);
            _deleteButtons.Add(slot, second);
        }
        return row;
    }

    private void RefreshCatalog()
    {
        bool inWorld = InWorld;
        bool manage = CanManage;
        bool changed = !_initialized || inWorld != _showingWorld || manage != _showingManage;
        for (int slot = 0; slot < ResidentWorld.Capacity; slot++)
        {
            ResidentProfile profile = inWorld ? ResidentWorld.Get(slot) : null;
            if (!ReferenceEquals(profile, _shownProfiles[slot]))
            {
                _shownProfiles[slot] = profile;
                changed = true;
            }
        }
        if (!changed)
            return;

        if (!manage || ResidentWorld.Get(_confirmSlot)?.Id != _confirmId)
        {
            _confirmSlot = -1;
            _confirmId = "";
        }
        if (!inWorld)
        {
            _pending = null;
            _pendingSlot = -1;
        }
        if (!_initialized || inWorld != _showingWorld || manage != _showingManage)
            SetStatus("", Color.LightGray);
        _initialized = true;
        _showingWorld = inWorld;
        _showingManage = manage;

        _rows.RemoveAllChildren();
        _deleteButtons.Clear();
        _editButtons.Clear();
        int count = 0;
        for (int slot = 0; slot < ResidentWorld.Capacity; slot++)
        {
            if (_shownProfiles[slot] is not { } profile)
                continue;
            _rows.Append(MakeRow(slot, profile, count * (RowHeight + RowSpacing), manage));
            count++;
        }
        _heading.SetText(inWorld ? $"{L("ResidentCatalog")}  {count}/{ResidentWorld.Capacity}" : L("ResidentCatalog"));
        if (!inWorld)
            SetStatus(L("WorldRequired"), Color.LightGray);
        else if (count == 0)
            SetStatus(L("NoResidents"), Color.LightGray);
        else if (!manage)
            SetStatus(L("ReadOnlyCatalog"), Color.LightGray);

        // The configuration menu already has a vertical scrollbar. Size this
        // element and its sortable container to the complete catalog, allowing the
        // native outer list to scroll all rows without nested scrollbars or pages.
        float rowsHeight = count * (RowHeight + RowSpacing);
        _rows.Height.Set(rowsHeight, 0f);
        float height = HeaderHeight + rowsHeight + 4f;
        Height.Set(height, 0f);
        if (Parent != null)
        {
            Parent.Height.Set(height, 0f);
            Parent.Parent?.Parent?.Recalculate();
        }
        Recalculate();
        UpdateButtons();
    }

    private void Delete(int slot, string profileId)
    {
        if (_pending.HasValue || !CanManage)
            return;
        ResidentProfile profile = ResidentWorld.Get(slot);
        if (profile == null || profile.Id != profileId)
        {
            SetStatus(L("SlotChanged"), Color.OrangeRed);
            RefreshCatalog();
            return;
        }
        if (_confirmSlot != slot || _confirmId != profileId)
        {
            _confirmSlot = slot;
            _confirmId = profileId;
            SetStatus(L("ResetWarning"), Color.Orange);
            SoundEngine.PlaySound(SoundID.MenuTick);
            UpdateButtons();
            return;
        }

        uint request = ResidentConfig.NextRequest();
        _pending = request;
        _pendingSlot = slot;
        _pendingSince = DateTime.UtcNow;
        _confirmSlot = -1;
        _confirmId = "";
        SetStatus(L("Working"), Color.LightGray);
        UpdateButtons();
        DummyForgeMod.RequestConfigReset(request, slot, profileId);
    }

    // Hands a copy of the resident to the native editor. The configuration
    // screen closes with the fullscreen editor; the resident is only
    // overwritten in place when the editor saves.
    private void StartEdit(int slot, string profileId)
    {
        if (_pending.HasValue || !CanManage)
            return;
        ResidentProfile profile = ResidentWorld.Get(slot);
        if (profile == null || profile.Id != profileId)
        {
            SetStatus(L("SlotChanged"), Color.OrangeRed);
            RefreshCatalog();
            return;
        }
        ResidentProfile edit = profile.Clone();
        if (!ModContent.GetInstance<ForgeInterface>().OpenConfigEdit(slot, profileId, edit))
            SetStatus(L("EditorUnavailable"), Color.OrangeRed);
    }

    private void SetStatus(string text, Color color)
    {
        if (_status.Text != text)
            _status.SetText(text);
        _status.TextColor = color;
    }

    private void UpdateButtons()
    {
        foreach (var (slot, button) in _deleteButtons)
        {
            string text = _pending.HasValue && slot == _pendingSlot ? L("Working") :
                slot == _confirmSlot ? L("ConfirmReset") : L("DeleteSlot");
            if (button.Text != text)
                button.SetText(text);
            button.BackgroundColor = _pending.HasValue ? new Color(45, 50, 70) : new Color(111, 58, 68);
        }
        foreach (var (_, button) in _editButtons)
            button.BackgroundColor = _pending.HasValue ? new Color(45, 50, 70) : new Color(63, 82, 151) * 0.8f;
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        RefreshCatalog();
        if (_pending is not uint request)
            return;

        if (ResidentConfig.LastResult is { } result && result.Request == request)
        {
            _pending = null;
            _pendingSlot = -1;
            RefreshCatalog();
            SetStatus(L(result.Result == ForgeResult.Reset ? "SlotDeleted" : result.Result.ToString()),
                result.Result == ForgeResult.Reset ? Color.LightGreen : Color.OrangeRed);
            UpdateButtons();
        }
        else if ((DateTime.UtcNow - _pendingSince).TotalSeconds > 10)
        {
            _pending = null;
            _pendingSlot = -1;
            SetStatus(L("Timeout"), Color.OrangeRed);
            UpdateButtons();
        }
    }
}
