using System;
using System.Collections.Generic;
using System.Linq;
using DummyForge.Systems;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameContent.UI.Elements;
using Terraria.GameContent.UI.States;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.Localization;
using Terraria.UI;

namespace DummyForge.UI;

/// <summary>
/// Hosts Terraria's actual character creation controls in a private in-game interface.
/// The original appearance controls and their vanilla callbacks are kept intact.
/// </summary>
internal sealed class NativeResidentEditor
{
    private enum EditorTab { Personaggio, Bestiario }

    private enum Field { None, Name, Dialogue, Biome, Description, Debuff, Home }
    // One dialogue row: the text input plus its remove button. Rows mirror
    // _profile.Dialogues one to one, top to bottom; that order is also the
    // rotation order the resident uses when talking.
    private sealed class DialogueRow
    {
        public UICharacterNameButton Input;
        public UITextPanel<string> Remove;
    }
    // Native input rows are 40px tall; keep the vanilla 9px gap between them.
    private const float RowHeight = 40f;
    private const float RowPitch = 49f;
    private const float RowsTop = 49f;
    private const float SmallButton = 28f;
    private const float AddGap = 8f;
    private readonly ResidentProfile _profile;
    private readonly Player _player;
    private readonly UIState _state = new();
    private readonly UserInterface _interface;
    private readonly UIElement _root;
    private readonly HairstyleUnlocksHelper _creationHairstyles = new();
    private readonly UIElement _info;
    private readonly UIElement _middle;
    private readonly UIPanel _panel;
    private readonly UICharacterNameButton _name;
    private readonly UITextPanel<string> _add;
    private readonly List<DialogueRow> _rows = new();
    private readonly UITextPanel<LocalizedText> _create;
    private readonly LocalizedText _createLabel;
    private readonly UIText _status;
    private readonly UICharacterNameButton _biome;
    private readonly UICharacterNameButton _description;
    private readonly UITextPanel<string> _addDebuff;
    private readonly UITextPanel<LocalizedText> _tabButton;
    private readonly List<DialogueRow> _debuffRows = new();
    private readonly UICharacterNameButton _home;
    private readonly float _baseRoot;
    private readonly float _basePanel;
    private readonly float _baseMiddle;
    private Field _field;
    private int _dialogueFocus = -1;
    private int _debuffFocus = -1;
    private bool _addEnabled;
    private bool _addDebuffEnabled;
    private EditorTab _tab = EditorTab.Personaggio;
    private int _layoutExtra = -1;
    private bool _pending;
    private bool _blockInputOwned;
    private GameTime _time = new();
    public bool IsTyping => _field != Field.None && !_pending;

    public NativeResidentEditor(ResidentProfile profile, Action back, Action confirm, LocalizedText createLabel = null)
    {
        _profile = profile;
        _createLabel = createLabel ?? Language.GetText("UI.Create");
        _player = new Player();
        profile.ApplyAppearance(_player);
        _player.name = profile.Name;

        // The native editor selects the creation-time hairstyle catalog by gameMenu.
        // Scope that flag and a private catalog strictly to the synchronous constructor.
        UserInterface previousInterface = UserInterface.ActiveInstance;
        HairstyleUnlocksHelper previousHair = Main.Hairstyles;
        bool previousMenu = Main.gameMenu;
        try
        {
            _interface = new UserInterface();
            Main.Hairstyles = _creationHairstyles;
            Main.gameMenu = true;
            UICharacterCreation native = new(_player);
            _root = native.Children.Single();
            _state.Append(_root);

            // Detach the original player-file actions. Native category buttons, clothes,
            // hair grid, HSL sliders and appearance templates remain the real game UI.
            foreach (UIElement element in _root.Children.ToArray())
                if (element.GetSnapPoint(out SnapPoint point) && point.Name is "Back" or "Create")
                    element.Remove();

            UICharacterNameButton nativeName = Descendants(_root).OfType<UICharacterNameButton>().Single();
            _info = nativeName.Parent;
            _info.RemoveAllChildren();
            // The dialogue rows live in the native info container, which fills the
            // middle container inside the info panel. Growing container, panel and
            // root together keeps every row visible; Back/Create and the status line
            // anchor to the root bottom and follow along.
            _middle = _info.Parent;
            _panel = _middle.Parent as UIPanel ?? throw new InvalidOperationException("Unexpected character creation layout.");
            _baseRoot = _root.Height.Pixels;
            _basePanel = _panel.Height.Pixels;
            _baseMiddle = _middle.Height.Pixels;
            _name = MakeInput(Language.GetText("UI.WorldCreationName"), Language.GetText("UI.PlayerEmptyName"), Field.Name);
            _name.Top.Set(0f, 0f);
            _info.Append(_name);
            _name.SetSnapPoint("Middle", 0);
            // The add button spans the same width as the dialogue inputs and
            // stays left-aligned with them, instead of drifting to the right.
            _add = MakeSmallButton("+", StyleDimension.FromPixelsAndPercent(-(SmallButton + 6f), 1f), 0f,
                () => _addEnabled, () => { if (!_pending) AddRow(); });
            _info.Append(_add);
            // The house input sits below the add button on the Personaggio tab;
            // it is a text field showing the tile coordinates.
            _home = MakeInput(L("Home"), L("HomePlaceholder"), Field.Home);
            _home.Top.Set(0f, 0f);
            _info.Append(_home);
            // Always show at least one line so the dialogue list is discoverable;
            // an untouched empty line is dropped when the profile is saved.
            if (_profile.Dialogues.Count == 0)
                _profile.Dialogues.Add("");
            // The "Info Bestiario" tab: biome, debuff resistances and the
            // bestiary description, all optional and empty by default.
            _biome = MakeInput(L("BestiaryBiome"), L("BestiaryBiomePlaceholder"), Field.Biome);
            _biome.Top.Set(0f, 0f);
            _description = MakeInput(L("BestiaryDescription"), L("BestiaryDescriptionPlaceholder"), Field.Description);
            _description.Top.Set(0f, 0f);
            _addDebuff = MakeSmallButton("+", StyleDimension.FromPixelsAndPercent(-(SmallButton + 6f), 1f), 0f,
                () => _addDebuffEnabled, () => { if (!_pending) AddDebuffRow(); });
            RebuildRows();
            RefreshText();
            RebuildTabContent();

            // Keep the native button sizes, alignment, colors and labels.
            UITextPanel<LocalizedText> backButton = MakeButton(Language.GetText("UI.Back"), 0f, "Back");
            backButton.OnLeftMouseDown += (_, _) =>
            {
                if (!_pending)
                {
                    Capture();
                    Focus(Field.None);
                    back();
                }
            };
            _root.Append(backButton);
            // The tab button switches the info panel between the character
            // fields (name, dialogues) and the bestiary fields.
            _tabButton = MakeButton(L("BestiaryTab"), 0.5f, "BestiaryTab");
            _tabButton.OnLeftMouseDown += (_, _) =>
            {
                if (!_pending)
                    SwitchTab();
            };
            _root.Append(_tabButton);
            _create = MakeButton(_createLabel, 1f, "Create");
            _create.OnLeftMouseDown += (_, _) =>
            {
                if (!_pending)
                {
                    Capture();
                    Focus(Field.None);
                    confirm();
                }
            };
            _root.Append(_create);
            _status = new UIText("", 0.8f) { HAlign = 0.5f, VAlign = 1f, Top = StyleDimension.FromPixels(-9f) };
            _root.Append(_status);
            _interface.SetState(_state);
            Reposition();
        }
        finally
        {
            Main.gameMenu = previousMenu;
            Main.Hairstyles = previousHair;
            UserInterface.ActiveInstance = previousInterface;
        }
    }

    private UICharacterNameButton MakeInput(LocalizedText title, LocalizedText placeholder, Field field)
    {
        UICharacterNameButton input = new(title, placeholder)
        {
            Width = StyleDimension.FromPercent(1f),
            HAlign = 0.5f
        };
        input.OnLeftMouseDown += (_, _) =>
        {
            if (!_pending)
            {
                SoundEngine.PlaySound(SoundID.MenuOpen);
                Focus(field);
            }
        };
        return input;
    }

    // Small square/strip buttons for the dialogue list: the same look as the
    // native-sized Back/Create buttons, minus the large text.
    private UITextPanel<string> MakeSmallButton(string label, StyleDimension width, float hAlign,
        Func<bool> enabled, Action onClick)
    {
        UITextPanel<string> button = new(label, 1f)
        {
            Width = width,
            Height = StyleDimension.FromPixels(SmallButton),
            HAlign = hAlign,
            BackgroundColor = new Color(63, 82, 151) * 0.8f
        };
        button.SetPadding(0);
        // Vanilla top-aligns the label of these small buttons; full geometric
        // centering lands it visibly low at this size, so the padding shift is
        // kept a couple of pixels above the center of the panel.
        button.PaddingTop = (SmallButton - 16f) / 2f - 2f;
        button.PaddingBottom = SmallButton - 16f - button.PaddingTop;
        button.OnMouseOver += (_, _) =>
        {
            if (!enabled())
                return;
            button.BackgroundColor = new Color(73, 94, 171);
            button.BorderColor = Colors.FancyUIFatButtonMouseOver;
            SoundEngine.PlaySound(SoundID.MenuTick);
        };
        button.OnMouseOut += (_, _) =>
        {
            button.BorderColor = Color.Black;
            if (enabled())
                button.BackgroundColor = new Color(63, 82, 151) * 0.8f;
        };
        button.OnLeftMouseDown += (_, _) =>
        {
            if (enabled())
                onClick();
        };
        return button;
    }

    private static UITextPanel<LocalizedText> MakeButton(LocalizedText label, float alignment, string snap)
    {
        UITextPanel<LocalizedText> button = new(label, 0.7f, large: true)
        {
            // Three buttons share the bottom row (Back, tab switch, Create).
            Width = StyleDimension.FromPixelsAndPercent(-6f, 1f / 3f),
            Height = StyleDimension.FromPixels(50),
            VAlign = 1f,
            HAlign = alignment,
            Top = StyleDimension.FromPixels(-45),
            BackgroundColor = new Color(63, 82, 151) * 0.8f
        };
        button.OnMouseOver += (_, _) =>
        {
            button.BackgroundColor = new Color(73, 94, 171);
            button.BorderColor = Colors.FancyUIFatButtonMouseOver;
            SoundEngine.PlaySound(SoundID.MenuTick);
        };
        button.OnMouseOut += (_, _) =>
        {
            button.BackgroundColor = new Color(63, 82, 151) * 0.8f;
            button.BorderColor = Color.Black;
        };
        button.SetSnapPoint(snap, 0);
        return button;
    }

    public void Update(GameTime time, bool pending)
    {
        _time = time;
        _pending = pending;
        if (pending)
            return;

        // UpdateUI runs before Terraria's input update, which clears WritingText.
        // Claim the text input here to keep Enter from opening the vanilla chat.
        if (_field != Field.None)
            Main.CurrentInputTextTakerOverride = this;

        UserInterface previousInterface = UserInterface.ActiveInstance;
        HairstyleUnlocksHelper previousHair = Main.Hairstyles;
        try
        {
            UserInterface.ActiveInstance = _interface;
            Main.Hairstyles = _creationHairstyles;
            Reposition();
            _interface.Update(time);
            bool hairPicker = Descendants(_root).Any(element => element is UIHairStyleButton);
            bool clothesPicker = Descendants(_root).Any(element => element is UIClothStyleButton);
            // The hair and base-clothing thumbnails are the exact vanilla previews,
            // so temporarily uncover them while the corresponding category is active.
            _profile.ApplyOutfit(_player, showHead: !hairPicker, showClothes: !clothesPicker);
            if (_field != Field.None && FocusedInputDetached())
                Focus(Field.None);
            else if (_field != Field.None)
                Main.CurrentInputTextTakerOverride = this;
        }
        finally
        {
            Main.Hairstyles = previousHair;
            UserInterface.ActiveInstance = previousInterface;
        }
    }

    public void Draw(SpriteBatch batch, bool pending, string status, bool error)
    {
        _pending = pending;
        if (!pending && _field != Field.None)
            ReadTextInput();
        _create.SetText(pending ? L("Working") : _createLabel);
        _status.SetText(status);
        _status.TextColor = error ? Color.OrangeRed : Color.LightGreen;
        UserInterface previousInterface = UserInterface.ActiveInstance;
        bool previousMenu = Main.gameMenu;
        try
        {
            // Use the native character-creation lighting instead of the mannequin
            // fullbright flag, which forces the skin and eyes to white.
            Main.gameMenu = true;
            // The vanilla UI tree is hosted directly, without invoking the main-menu
            // character creation state's navigation or player saving routines.
            _interface.Draw(batch, _time);
        }
        finally
        {
            Main.gameMenu = previousMenu;
            UserInterface.ActiveInstance = previousInterface;
        }
    }

    // Rebuilds every dialogue row from the profile list. Rows and profile lines
    // stay one-to-one so typing, removing and rotating all agree on the order.
    private void RebuildRows()
    {
        foreach (DialogueRow row in _rows)
        {
            row.Input.Remove();
            row.Remove.Remove();
        }
        _rows.Clear();
        _dialogueFocus = -1;
        for (int i = 0; i < _profile.Dialogues.Count; i++)
            AppendRow();
        PositionRows();
        SyncLayout();
    }

    // Rebuilds every debuff resistance row from the profile list, mirroring
    // RebuildRows for the dialogues.
    private void RebuildDebuffRows()
    {
        foreach (DialogueRow row in _debuffRows)
        {
            row.Input.Remove();
            row.Remove.Remove();
        }
        _debuffRows.Clear();
        _debuffFocus = -1;
        for (int i = 0; i < _profile.DebuffResistances.Count; i++)
            AppendDebuffRow();
        PositionRows();
        SyncLayout();
    }

    // Swaps the info panel between the character fields (name, dialogues) and
    // the bestiary fields (biome, debuff resistances, description). The other
    // fields stay in the profile; only what is shown changes.
    private void SwitchTab()
    {
        _tab = _tab == EditorTab.Personaggio ? EditorTab.Bestiario : EditorTab.Personaggio;
        _tabButton.SetText(_tab == EditorTab.Personaggio ? L("BestiaryTab") : L("CharacterTab"));
        Focus(Field.None);
        RebuildTabContent();
        SyncLayout();
        SoundEngine.PlaySound(SoundID.MenuTick);
    }

    // Rebuilds the visible children of the info panel for the current tab.
    private void RebuildTabContent()
    {
        _info.RemoveAllChildren();
        if (_tab == EditorTab.Personaggio)
        {
            _info.Append(_name);
            foreach (DialogueRow row in _rows)
            {
                _info.Append(row.Input);
                _info.Append(row.Remove);
            }
            _info.Append(_add);
            _info.Append(_home);
        }
        else
        {
            _info.Append(_biome);
            foreach (DialogueRow row in _debuffRows)
            {
                _info.Append(row.Input);
                _info.Append(row.Remove);
            }
            _info.Append(_addDebuff);
            _info.Append(_description);
        }
        PositionRows();
    }

    private void AppendDebuffRow()
    {
        DialogueRow row = new();
        row.Input = new UICharacterNameButton(L("BestiaryDebuff"), L("BestiaryDebuffPlaceholder"))
        {
            // Leave room on the right for the remove button.
            Width = StyleDimension.FromPixelsAndPercent(-(SmallButton + 6f), 1f),
            HAlign = 0f
        };
        row.Input.OnLeftMouseDown += (_, _) =>
        {
            if (!_pending)
            {
                SoundEngine.PlaySound(SoundID.MenuOpen);
                Focus(Field.Debuff, _debuffRows.IndexOf(row));
            }
        };
        row.Remove = MakeSmallButton("-", StyleDimension.FromPixels(SmallButton), 1f, () => true,
            () => { if (!_pending) RemoveDebuffRow(_debuffRows.IndexOf(row)); });
        _debuffRows.Add(row);
        _info.Append(row.Input);
        _info.Append(row.Remove);
    }

    private void AddDebuffRow()
    {
        if (_profile.DebuffResistances.Count >= ResidentProfile.DebuffCountLimit)
            return;
        _profile.DebuffResistances.Add("");
        AppendDebuffRow();
        PositionRows();
        SyncLayout();
        SoundEngine.PlaySound(SoundID.MenuTick);
        // Move the caret into the new line so it can be typed right away.
        Focus(Field.Debuff, _debuffRows.Count - 1);
    }

    private void RemoveDebuffRow(int index)
    {
        if (index < 0 || index >= _debuffRows.Count)
            return;
        DialogueRow row = _debuffRows[index];
        row.Input.Remove();
        row.Remove.Remove();
        _debuffRows.RemoveAt(index);
        _profile.DebuffResistances.RemoveAt(index);
        if (_debuffFocus == index)
            Focus(Field.None);
        else if (_debuffFocus > index)
        {
            _debuffFocus--;
            RefreshText();
        }
        PositionRows();
        SyncLayout();
        SoundEngine.PlaySound(SoundID.MenuClose);
    }

    private void AppendRow()
    {
        DialogueRow row = new();
        row.Input = new UICharacterNameButton(L("Dialogue"), L("DialoguePlaceholder"))
        {
            // Leave room on the right for the remove button.
            Width = StyleDimension.FromPixelsAndPercent(-(SmallButton + 6f), 1f),
            HAlign = 0f
        };
        row.Input.OnLeftMouseDown += (_, _) =>
        {
            if (!_pending)
            {
                SoundEngine.PlaySound(SoundID.MenuOpen);
                Focus(Field.Dialogue, _rows.IndexOf(row));
            }
        };
        row.Remove = MakeSmallButton("-", StyleDimension.FromPixels(SmallButton), 1f, () => true,
            () => { if (!_pending) RemoveRow(_rows.IndexOf(row)); });
        _info.Append(row.Input);
        _info.Append(row.Remove);
        _rows.Add(row);
    }

    private void AddRow()
    {
        if (_profile.Dialogues.Count >= ResidentProfile.DialogueCountLimit)
            return;
        _profile.Dialogues.Add("");
        AppendRow();
        PositionRows();
        SyncLayout();
        SoundEngine.PlaySound(SoundID.MenuTick);
        // Move the caret into the new line so it can be typed right away.
        Focus(Field.Dialogue, _rows.Count - 1);
    }

    private void RemoveRow(int index)
    {
        if (index < 0 || index >= _rows.Count)
            return;
        DialogueRow row = _rows[index];
        row.Input.Remove();
        row.Remove.Remove();
        _rows.RemoveAt(index);
        _profile.Dialogues.RemoveAt(index);
        if (_dialogueFocus == index)
            Focus(Field.None);
        else if (_dialogueFocus > index)
        {
            _dialogueFocus--;
            RefreshText();
        }
        PositionRows();
        SyncLayout();
        SoundEngine.PlaySound(SoundID.MenuClose);
    }

    private void PositionRows()
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            float top = RowsTop + RowPitch * i;
            _rows[i].Input.Top.Set(top, 0f);
            _rows[i].Remove.Top.Set(top + (RowHeight - SmallButton) / 2f, 0f);
            _rows[i].Input.SetSnapPoint("Middle", 1 + i);
        }
        for (int i = 0; i < _debuffRows.Count; i++)
        {
            float top = RowsTop + RowPitch * i;
            _debuffRows[i].Input.Top.Set(top, 0f);
            _debuffRows[i].Remove.Top.Set(top + (RowHeight - SmallButton) / 2f, 0f);
            _debuffRows[i].Input.SetSnapPoint("Middle", 1 + i);
        }
        // The add buttons sit below the last row, or right below the first
        // input when the list is empty. They dim once the profile reaches
        // the cap.
        _add.Top.Set(_rows.Count == 0 ? RowHeight + AddGap
            : RowsTop + RowPitch * (_rows.Count - 1) + RowHeight + AddGap, 0f);
        _addDebuff.Top.Set(_debuffRows.Count == 0 ? RowHeight + AddGap
            : RowsTop + RowPitch * (_debuffRows.Count - 1) + RowHeight + AddGap, 0f);
        _addEnabled = _profile.Dialogues.Count < ResidentProfile.DialogueCountLimit;
        _addDebuffEnabled = _profile.DebuffResistances.Count < ResidentProfile.DebuffCountLimit;
        _add.BackgroundColor = _addEnabled ? new Color(63, 82, 151) * 0.8f : new Color(45, 50, 70);
        _addDebuff.BackgroundColor = _addDebuffEnabled ? new Color(63, 82, 151) * 0.8f : new Color(45, 50, 70);
        if (!_addEnabled)
            _add.BorderColor = Color.Black;
        if (!_addDebuffEnabled)
            _addDebuff.BorderColor = Color.Black;
        // The house input sits below the add button on the Personaggio tab.
        _home.Top.Set(Math.Max(_add.Top.Pixels + SmallButton, RowHeight) + AddGap, 0f);
        // The description sits below the debuff add button, or right below the
        // biome input when there are no debuff rows yet.
        _description.Top.Set(Math.Max(_addDebuff.Top.Pixels + SmallButton, RowHeight) + AddGap, 0f);
    }

    // The native info container fits about two dialogue rows. Grow the middle
    // container, the info panel and the root together so every row stays
    // visible; the extra height is shared by all three, never by one alone.
    private void SyncLayout()
    {
        float content = ContentBottom();
        int extra = Math.Max(0, (int)MathF.Ceiling(content) - (int)_baseMiddle);
        if (extra == _layoutExtra)
            return;
        _layoutExtra = extra;
        _middle.Height.Set(_baseMiddle + extra, 0f);
        _panel.Height.Set(_basePanel + extra, 0f);
        _root.Height.Set(_baseRoot + extra, 0f);
        _interface.Recalculate();
    }

    // Height of the content of the current tab, used to grow the layout.
    private float ContentBottom()
    {
        if (_tab == EditorTab.Bestiario)
            return Math.Max(_description.Top.Pixels + RowHeight, _addDebuff.Top.Pixels + SmallButton);
        return _add.Top.Pixels + SmallButton;
    }

    private void ReadTextInput()
    {
        // Like Terraria's own text fields, consume the IME input during drawing.
        // This keeps the IME enabled after the game resets its input state.
        PlayerInput.WritingText = true;
        Main.CurrentInputTextTakerOverride = this;
        Main.instance.HandleIME();
        string previous = _field switch
        {
            Field.Name => _profile.Name,
            Field.Biome => _profile.BestiaryBiome,
            Field.Description => _profile.BestiaryDescription,
            Field.Debuff => DebuffAt(_debuffFocus),
            Field.Home => _profile.Home == default ? "" : $"{_profile.Home.X}, {_profile.Home.Y}",
            _ => DialogueAt(_dialogueFocus)
        };
        int limit = _field switch
        {
            Field.Name or Field.Biome or Field.Debuff or Field.Home => ResidentProfile.NameLimit,
            _ => ResidentProfile.DialogueLimit
        };
        string value = Main.GetInputText(previous);
        if (value.Length > limit)
            value = value[..limit];
        switch (_field)
        {
            case Field.Name:
                _profile.Name = _player.name = value;
                break;
            case Field.Biome:
                _profile.BestiaryBiome = value;
                break;
            case Field.Description:
                _profile.BestiaryDescription = value;
                break;
            case Field.Debuff:
                if (_debuffFocus >= 0 && _debuffFocus < _profile.DebuffResistances.Count)
                    _profile.DebuffResistances[_debuffFocus] = value;
                break;
            case Field.Home:
                _profile.Home = ParseHomeInput(value);
                break;
            default:
                if (_dialogueFocus >= 0 && _dialogueFocus < _profile.Dialogues.Count)
                    _profile.Dialogues[_dialogueFocus] = value;
                break;
        }
        if (Main.inputTextEnter || Main.inputTextEscape)
        {
            Main.inputTextEnter = false;
            Main.inputTextEscape = false;
            Focus(Field.None);
        }
        else
            RefreshText();
    }

    private string DialogueAt(int index) => index >= 0 && index < _profile.Dialogues.Count ? _profile.Dialogues[index] : "";

    private string DebuffAt(int index) => index >= 0 && index < _profile.DebuffResistances.Count ? _profile.DebuffResistances[index] : "";

    private Point ParseHomeInput(string text)
    {
        string[] parts = text.Split(',', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 2 && int.TryParse(parts[0].Trim(), out int x) && int.TryParse(parts[1].Trim(), out int y))
            return new Point(x, y);
        return Point.Zero;
    }

    // True when the input currently being typed into has been detached from
    // the interface (for example when the tab switches while it is focused).
    private bool FocusedInputDetached()
    {
        UIElement focused = _field switch
        {
            Field.Name => _name,
            Field.Biome => _biome,
            Field.Description => _description,
            Field.Home => _home,
            Field.Debuff => _debuffFocus >= 0 && _debuffFocus < _debuffRows.Count ? _debuffRows[_debuffFocus].Input : null,
            _ => _dialogueFocus >= 0 && _dialogueFocus < _rows.Count ? _rows[_dialogueFocus].Input : null
        };
        return focused is null || focused.Parent is null;
    }

    public void Capture()
    {
        _profile.CaptureAppearance(_player);
        _profile.Name = ResidentProfile.CleanText(_profile.Name, ResidentProfile.NameLimit);
        _profile.BestiaryBiome = ResidentProfile.CleanText(_profile.BestiaryBiome, ResidentProfile.NameLimit);
        _profile.BestiaryDescription = ResidentProfile.CleanText(_profile.BestiaryDescription, ResidentProfile.DialogueLimit);
        for (int i = 0; i < _profile.DebuffResistances.Count; i++)
            _profile.DebuffResistances[i] = ResidentProfile.CleanText(_profile.DebuffResistances[i], ResidentProfile.NameLimit);
        for (int i = 0; i < _profile.Dialogues.Count; i++)
            _profile.Dialogues[i] = ResidentProfile.CleanText(_profile.Dialogues[i], ResidentProfile.DialogueLimit);
    }

    public void Close()
    {
        Focus(Field.None);
        UISliderBase.EscapeElements();
        UserInterface previous = UserInterface.ActiveInstance;
        try { _interface.SetState(null); }
        finally { UserInterface.ActiveInstance = previous; }
    }

    private void Reposition()
    {
        float height = _interface.GetDimensions().Height;
        float top = Math.Max(28f, (height - _root.Height.Pixels) / 2f);
        if (_root.Top.Pixels != top)
        {
            _root.Top.Set(top, 0f);
            _interface.Recalculate();
        }
    }

    private void Focus(Field field, int index = -1)
    {
        if (_field == field
            && (field != Field.Dialogue || _dialogueFocus == index)
            && (field != Field.Debuff || _debuffFocus == index))
            return;
        _field = field;
        _dialogueFocus = field == Field.Dialogue ? index : -1;
        _debuffFocus = field == Field.Debuff ? index : -1;
        if (field != Field.None)
        {
            Main.clrInput();
            Main.CurrentInputTextTakerOverride = this;
            if (!Main.blockInput)
            {
                Main.blockInput = true;
                _blockInputOwned = true;
            }
        }
        else if (_blockInputOwned)
        {
            Main.blockInput = false;
            _blockInputOwned = false;
        }
        if (field == Field.None && ReferenceEquals(Main.CurrentInputTextTakerOverride, this))
            Main.CurrentInputTextTakerOverride = null;
        RefreshText();
    }

    private void RefreshText()
    {
        string name = _profile.Name;
        // The native name button is a single line. Show the end of long dialogue
        // during editing and a short preview after focus leaves it.
        _name.SetContents(_field == Field.Name ? name + "|" : name);
        for (int i = 0; i < _rows.Count; i++)
        {
            bool focused = _field == Field.Dialogue && _dialogueFocus == i;
            string dialogue = DialogueAt(i);
            if (dialogue.Length > 30)
                dialogue = focused ? "…" + dialogue[^29..] : dialogue[..29] + "…";
            _rows[i].Input.SetContents(focused ? dialogue + "|" : dialogue);
        }
        for (int i = 0; i < _debuffRows.Count; i++)
        {
            bool focused = _field == Field.Debuff && _debuffFocus == i;
            string resistance = DebuffAt(i);
            if (resistance.Length > 30)
                resistance = focused ? "…" + resistance[^29..] : resistance[..29] + "…";
            _debuffRows[i].Input.SetContents(focused ? resistance + "|" : resistance);
        }
        _biome.SetContents(_field == Field.Biome ? _profile.BestiaryBiome + "|" : _profile.BestiaryBiome);
        _description.SetContents(_field == Field.Description ? _profile.BestiaryDescription + "|" : _profile.BestiaryDescription);
        _home.SetContents(_field == Field.Home
            ? (_profile.Home == default ? "" : $"{_profile.Home.X}, {_profile.Home.Y}") + "|"
            : (_profile.Home == default ? "" : $"{_profile.Home.X}, {_profile.Home.Y}"));
    }

    private static LocalizedText L(string key) => Language.GetText("Mods.DummyForge.UI." + key);

    private static IEnumerable<UIElement> Descendants(UIElement root)
    {
        foreach (UIElement child in root.Children)
        {
            yield return child;
            foreach (UIElement descendant in Descendants(child))
                yield return descendant;
        }
    }
}