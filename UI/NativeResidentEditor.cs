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
    private enum Field { None, Name, Dialogue }
    private readonly ResidentProfile _profile;
    private readonly Player _player;
    private readonly UIState _state = new();
    private readonly UserInterface _interface;
    private readonly UIElement _root;
    private readonly HairstyleUnlocksHelper _creationHairstyles = new();
    private readonly UICharacterNameButton _name;
    private readonly UICharacterNameButton _dialogue;
    private readonly UITextPanel<LocalizedText> _create;
    private readonly LocalizedText _createLabel;
    private readonly UIText _status;
    private Field _field;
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
            UIElement info = nativeName.Parent;
            info.RemoveAllChildren();
            _name = MakeInput(Language.GetText("UI.WorldCreationName"), Language.GetText("UI.PlayerEmptyName"), 0, Field.Name);
            _dialogue = MakeInput(L("Dialogue"), L("DialoguePlaceholder"), 49, Field.Dialogue);
            info.Append(_name);
            info.Append(_dialogue);
            _name.SetSnapPoint("Middle", 0);
            _dialogue.SetSnapPoint("Middle", 1);
            RefreshText();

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

    private UICharacterNameButton MakeInput(LocalizedText title, LocalizedText placeholder, int y, Field field)
    {
        UICharacterNameButton input = new(title, placeholder)
        {
            Width = StyleDimension.FromPercent(1f),
            HAlign = 0.5f,
            Top = StyleDimension.FromPixels(y)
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

    private static UITextPanel<LocalizedText> MakeButton(LocalizedText label, float alignment, string snap)
    {
        UITextPanel<LocalizedText> button = new(label, 0.7f, large: true)
        {
            Width = StyleDimension.FromPixelsAndPercent(-10f, 0.5f),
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
            if (_field != Field.None && _name.Parent?.Parent == null)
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

    private void ReadTextInput()
    {
        // Like Terraria's own text fields, consume the IME input during drawing.
        // This keeps the IME enabled after the game resets its input state.
        PlayerInput.WritingText = true;
        Main.CurrentInputTextTakerOverride = this;
        Main.instance.HandleIME();
        string previous = _field == Field.Name ? _profile.Name : _profile.Dialogue;
        int limit = _field == Field.Name ? ResidentProfile.NameLimit : ResidentProfile.DialogueLimit;
        string value = Main.GetInputText(previous);
        if (value.Length > limit)
            value = value[..limit];
        if (_field == Field.Name)
            _profile.Name = _player.name = value;
        else
            _profile.Dialogue = value;
        if (Main.inputTextEnter || Main.inputTextEscape)
        {
            Main.inputTextEnter = false;
            Main.inputTextEscape = false;
            Focus(Field.None);
        }
        else
            RefreshText();
    }

    public void Capture()
    {
        _profile.CaptureAppearance(_player);
        _profile.Name = ResidentProfile.CleanText(_profile.Name, ResidentProfile.NameLimit);
        _profile.Dialogue = ResidentProfile.CleanText(_profile.Dialogue, ResidentProfile.DialogueLimit);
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

    private void Focus(Field field)
    {
        if (_field == field)
            return;
        _field = field;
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
        string dialogue = _profile.Dialogue;
        // The native name button is a single line. Show the end of long dialogue
        // during editing and a short preview after focus leaves it.
        if (dialogue.Length > 30)
            dialogue = _field == Field.Dialogue ? "…" + dialogue[^29..] : dialogue[..29] + "…";
        _name.SetContents(_field == Field.Name ? name + "|" : name);
        _dialogue.SetContents(_field == Field.Dialogue ? dialogue + "|" : dialogue);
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
