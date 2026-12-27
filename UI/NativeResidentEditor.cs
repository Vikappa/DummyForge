using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
using Terraria.ModLoader;
using Terraria.ModLoader.UI;
using Terraria.UI;

namespace DummyForge.UI;

/// <summary>
/// Hosts Terraria's actual character creation controls in a private in-game interface.
/// The original appearance controls and their vanilla callbacks are kept intact.
/// </summary>
internal sealed class NativeResidentEditor
{
    // Vanilla biome bestiary keys shown by the biome preset menu, resolved to
    // localized display names at construction time.
    internal static readonly string[] VanillaBiomeKeys =
    {
        "Bestiary_Biomes.TheCorruption", "Bestiary_Biomes.Crimson", "Bestiary_Biomes.TheHallow",
        "Bestiary_Biomes.Snow", "Bestiary_Biomes.Desert", "Bestiary_Biomes.Jungle",
        "Bestiary_Biomes.Ocean", "Bestiary_Biomes.Caverns", "Bestiary_Biomes.Underground",
        "Bestiary_Biomes.UndergroundMushroom", "Bestiary_Biomes.Graveyard", "Bestiary_Biomes.Meteor",
        "Bestiary_Biomes.Oasis", "Bestiary_Biomes.TheDungeon", "Bestiary_Biomes.TheUnderworld"
    };

    private enum EditorTab { Personaggio, Bestiario, Lavoro }

    private enum Field { None, Name, Dialogue, Description }
    // One dialogue row: the text input plus its remove button. Rows mirror
    // _profile.Dialogues one to one, top to bottom; that order is also the
    // rotation order the resident uses when talking.
    private sealed class DialogueRow
    {
        public UICharacterNameButton Input;
        public UITextPanel<string> Remove;
    }
    // One debuff resistance row: a preset menu button plus its remove button.
    // Rows mirror _profile.DebuffResistances one to one.
    private sealed class MenuRow
    {
        public PresetTextPanel Input;
        public UITextPanel<string> Remove;
    }
    // One preset option in the biome/debuff picker: display text plus an
    // optional icon (buff image, biome map image or mod icon).
    private sealed class MenuOption
    {
        public readonly string Text;
        public readonly Texture2D Icon;
        public readonly string Value;
        public MenuOption(string text, Texture2D icon, string value = null)
        {
            Text = text;
            Icon = icon;
            Value = value ?? text;
        }
    }
    // Native input rows are 40px tall; keep the vanilla 9px gap between them.
    private const float RowHeight = 40f;
    private const float DescriptionHeight = 84f;
    private const float DescriptionLabelHeight = 16f;
    private const float RowPitch = 49f;
    private const float RowsTop = 49f;
    private const float SmallButton = 28f;
    private const float AddGap = 8f;
    // Bottom control rows: the tab switchers hug the bottom edge where the
    // native buttons sat; the action row (Indietro/Crea) sits one button
    // height plus a small gap above them. Two 50px rows plus the gap need
    // 56px more room below the panel than the native single-row margin.
    private const float TabRowTop = -45f;
    private const float ActionRowTop = -101f;
    private const float BottomRowExtra = 56f;
    private static readonly Color TabIdle = new Color(63, 82, 151) * 0.8f;
    private static readonly Color TabActive = new(73, 94, 171);
    private static readonly Color TabSelectedBorder = new(220, 216, 145);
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
    private readonly UIAutoScaleTextTextPanel<LocalizedText> _create;
    private readonly LocalizedText _createLabel;
    private readonly UIText _status;
    private readonly DescriptionWidget _description;
    private readonly UITextPanel<string> _addDebuff;
    private readonly UIAutoScaleTextTextPanel<LocalizedText> _tabPersonaggio;
    private readonly UIAutoScaleTextTextPanel<LocalizedText> _tabBestiario;
    private readonly UIAutoScaleTextTextPanel<LocalizedText> _tabLavoro;
    // The four optional job buttons of the work tab, in a two-by-two grid.
    private readonly UIAutoScaleTextTextPanel<LocalizedText>[] _jobButtons = new UIAutoScaleTextTextPanel<LocalizedText>[4];
    private readonly List<MenuRow> _debuffRows = new();
    private readonly List<MenuOption> _biomeOptions = new();
    private readonly List<MenuOption> _debuffOptions = new();
    private readonly PresetTextPanel _biomeMenu;
    private readonly UIElement _popup;
    private readonly UIScrollbar _popupScrollbar;
    private bool _popupLastMouseLeft;
    private Action<int> _popupPick;
    private readonly UIList _popupList;
    private readonly float _baseRoot;
    private readonly float _basePanel;
    private readonly float _baseMiddle;
    private Field _field;
    private int _dialogueFocus = -1;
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
            // Always show at least one dialogue line so the list is discoverable;
            // an untouched empty line is dropped when the profile is saved.
            if (_profile.Dialogues.Count == 0)
                _profile.Dialogues.Add("");
            // The "Info Bestiario" tab: biome, debuff resistances and the
            // bestiary description, all optional and empty by default. Biome and
            // debuff values are picked from preset menus, not typed freely.
            _biomeOptions.AddRange(VanillaBiomeKeys.Select(key =>
                new MenuOption(Language.GetText(key).Value,
                    LoadTexture(BiomeMapBackground.TryGetValue(key, out string mapPath) ? mapPath : null))));
            foreach ((string biomeName, Mod biomeMod) in ModBiomeNames())
                _biomeOptions.Add(new MenuOption(biomeName, ModIconOf(biomeMod)));
            _debuffOptions.AddRange(ResidentDebuffs.Options.Select(id =>
                new MenuOption(Lang.GetBuffName(id), TextureAssets.Buff[id].Value, ResidentDebuffs.Key(id))));
            _biomeMenu = MakeMenuButton(L("BestiaryBiomePlaceholder").Value, () => OpenOptionMenu(_biomeOptions,
                index => { _profile.BestiaryBiome = _biomeOptions[index].Value; RefreshText(); }));
            _biomeMenu.Top.Set(0f, 0f);
            _description = new DescriptionWidget(L("BestiaryDescription").Value, L("BestiaryDescriptionPlaceholder").Value);
            _description.Panel.OnLeftMouseDown += (_, _) =>
            {
                if (!_pending)
                {
                    SoundEngine.PlaySound(SoundID.MenuOpen);
                    Focus(Field.Description);
                }
            };
            _description.Top.Set(0f, 0f);
            _addDebuff = MakeSmallButton("+", StyleDimension.FromPixelsAndPercent(-(SmallButton + 6f), 1f), 0f,
                () => _addDebuffEnabled, () => { if (!_pending) AddDebuffRow(); });
            // The picker floats beside the editor window with no background of
            // its own; the option pills provide their own.
            _popup = new UIElement
            {
                Width = StyleDimension.FromPixels(320f),
                Height = StyleDimension.FromPixels(360f),
                HAlign = 0f,
                VAlign = 0f,
                Top = StyleDimension.FromPixels(50f),
                Left = StyleDimension.FromPixelsAndPercent(12f, 1f)
            };
            _popup.SetPadding(0f);
            _popup.OnLeftMouseDown += (_, _) => CloseOptionMenu();
            _popupList = new UIList
            {
                Width = StyleDimension.FromPixelsAndPercent(-20f, 1f),
                Height = StyleDimension.FromPixelsAndPercent(-20f, 1f),
                HAlign = 0f,
                ListPadding = 2f
            };
            _popupList.ManualSortMethod = _ => { };
            // The scrollbar has to live in the tree to be drawn and draggable;
            // SetScrollbar only wires the list view to it.
            _popupScrollbar = new UIScrollbar
            {
                Width = new StyleDimension(18f, 0f),
                Height = StyleDimension.FromPixelsAndPercent(-20f, 1f),
                HAlign = 1f
            };
            _popup.Append(_popupScrollbar);
            _popupList.SetScrollbar(_popupScrollbar);
            _popup.Append(_popupList);
            RebuildRows();
            RebuildDebuffRows();
            RefreshText();
            RebuildTabContent();

            // Keep the native button sizes, alignment, colors and labels. The
            // action row splits the full width in halves (Crea left, Indietro
            // right) and sits above the tab switcher row.
            UIAutoScaleTextTextPanel<LocalizedText> backButton = MakeButton(Language.GetText("UI.Back"), 1f, "Back");
            backButton.Top.Set(ActionRowTop, 0f);
            backButton.Width.Set(-6f, 0.5f);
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
            // Three tab buttons switch the info panel directly between the
            // character fields, the bestiary fields and the work tab (empty
            // for now); the selected one stays highlighted.
            _tabPersonaggio = MakeTabButton(L("CharacterTab"), 0f, EditorTab.Personaggio);
            _root.Append(_tabPersonaggio);
            _tabBestiario = MakeTabButton(L("BestiaryTab"), 0.5f, EditorTab.Bestiario);
            _root.Append(_tabBestiario);
            _tabLavoro = MakeTabButton(L("WorkTab"), 1f, EditorTab.Lavoro);
            _root.Append(_tabLavoro);
            // Work tab: four optional jobs in a two-by-two grid. Clicking the
            // selected job again clears it and the resident goes back to the
            // plain "Abitante" label; switching directly is allowed too.
            LocalizedText[] jobLabels = { L("JobGuide"), L("JobNurse"), L("JobEngineer"), L("JobMerchant") };
            for (int i = 0; i < _jobButtons.Length; i++)
            {
                int job = i + 1;
                _jobButtons[i] = new UIAutoScaleTextTextPanel<LocalizedText>(jobLabels[i], 0.7f, large: true)
                {
                    Height = StyleDimension.FromPixels(RowHeight),
                    BackgroundColor = TabIdle
                };
                _jobButtons[i].OnLeftMouseDown += (_, _) =>
                {
                    if (_pending)
                        return;
                    _profile.Job = _profile.Job == job ? ResidentProfile.JobNone : job;
                    RefreshJobButtons();
                    SoundEngine.PlaySound(SoundID.MenuTick);
                };
            }
            RefreshTabButtons();
            _create = MakeButton(_createLabel, 0f, "Create");
            _create.Top.Set(ActionRowTop, 0f);
            _create.Width.Set(-6f, 0.5f);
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

    // Mod biome display names paired with their mod, so the picker can show
    // the mod icon on the button.
    internal static List<(string Name, Mod Mod)> ModBiomeNames()
    {
        List<(string Name, Mod Mod)> names = new();
        try
        {
            object loader = LoaderManager.Get<BiomeLoader>();
            System.Reflection.FieldInfo field = loader.GetType().GetField("list",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (field?.GetValue(loader) is System.Collections.IList list)
            {
                foreach (object biome in list)
                {
                    if (biome is ModBiome modBiome)
                    {
                        string name = modBiome.DisplayName?.Value;
                        if (!string.IsNullOrWhiteSpace(name) && !names.Any(pair => pair.Name == name))
                            names.Add((name, modBiome.Mod));
                    }
                }
            }
        }
        catch (Exception)
        {
            // Never let a loader glitch break the editor.
        }
        return names;
    }

    // Vanilla biome map backgrounds, mirroring the bestiary spawn-condition art.
    internal static readonly Dictionary<string, string> BiomeMapBackground = new()
    {
        ["Bestiary_Biomes.TheCorruption"] = "Images/MapBG6",
        ["Bestiary_Biomes.Crimson"] = "Images/MapBG7",
        ["Bestiary_Biomes.TheHallow"] = "Images/MapBG8",
        ["Bestiary_Biomes.Snow"] = "Images/MapBG12",
        ["Bestiary_Biomes.Desert"] = "Images/MapBG10",
        ["Bestiary_Biomes.Jungle"] = "Images/MapBG9",
        ["Bestiary_Biomes.Ocean"] = "Images/MapBG11",
        ["Bestiary_Biomes.Caverns"] = "Images/MapBG32",
        ["Bestiary_Biomes.Underground"] = "Images/MapBG2",
        ["Bestiary_Biomes.UndergroundMushroom"] = "Images/MapBG21",
        ["Bestiary_Biomes.Graveyard"] = "Images/MapBG27",
        ["Bestiary_Biomes.Meteor"] = "Images/MapBG1",
        ["Bestiary_Biomes.Oasis"] = "Images/MapBG10",
        ["Bestiary_Biomes.TheDungeon"] = "Images/MapBG5",
        ["Bestiary_Biomes.TheUnderworld"] = "Images/MapBG3"
    };

    internal static Texture2D LoadTexture(string path)
    {
        if (string.IsNullOrEmpty(path))
            return null;
        try
        {
            return Main.Assets.Request<Texture2D>(path).Value;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static Texture2D ModIconOf(Mod mod)
    {
        try
        {
            return (mod?.SmallModIcon ?? mod?.ModIcon)?.Value;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // Full-width preset menu button: shows the current value (or the
    // placeholder) and opens the shared option list on click.
    private PresetTextPanel MakeMenuButton(string text, Action onClick)
    {
        PresetTextPanel button = new(text, 1f)
        {
            Width = StyleDimension.FromPercent(1f),
            Height = StyleDimension.FromPixels(RowHeight),
            HAlign = 0.5f,
            BackgroundColor = new Color(63, 82, 151) * 0.8f
        };
        button.SetPadding(0);
        button.PaddingTop = (RowHeight - 16f) / 2f - 2f;
        button.PaddingBottom = RowHeight - 16f - button.PaddingTop;
        button.OnMouseOver += (_, _) =>
        {
            button.BackgroundColor = new Color(73, 94, 171);
            button.BorderColor = Colors.FancyUIFatButtonMouseOver;
            SoundEngine.PlaySound(SoundID.MenuTick);
        };
        button.OnMouseOut += (_, _) =>
        {
            button.BorderColor = Color.Black;
            button.BackgroundColor = new Color(63, 82, 151) * 0.8f;
        };
        button.OnLeftMouseDown += (_, _) =>
        {
            if (!_pending)
            {
                SoundEngine.PlaySound(SoundID.MenuOpen);
                onClick();
            }
        };
        return button;
    }

    // Preset pill/button: the vanilla panel plus an optional leading icon.
    // Used inside the picker list and on the main panel buttons, so a picked
    // preset keeps its picture also outside the list.
    private sealed class PresetTextPanel : UITextPanel<string>
    {
        public Texture2D Icon;
        public PresetTextPanel(string text, float scale, Texture2D icon = null) : base(text, scale)
        {
            Icon = icon;
        }
        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            base.DrawSelf(spriteBatch);
            if (Icon != null)
            {
                float scale = 24f / Icon.Height;
                CalculatedStyle bounds = GetDimensions();
                spriteBatch.Draw(Icon, new Vector2(bounds.X + 6f, bounds.Center().Y - Icon.Height * scale / 2f),
                    null, Color.White, 0f, default(Vector2), scale, SpriteEffects.None, 0f);
            }
        }
    }

    // Bestiary description editor: a taller panel whose wrapped text clips to
    // the panel and scrolls with the wheel once it grows past the visible
    // lines, instead of overflowing the window like the single-line input did.
    // The title sits outside the panel, above it, so the whole panel height
    // belongs to the text.
    private sealed class DescriptionPanel : UIPanel
    {
        private const float ContentTop = 4f;
        private readonly UIText _content;
        private float _scroll;
        public float MaxScroll;
        public DescriptionPanel(string placeholder)
        {
            Width = StyleDimension.FromPercent(1f);
            Height = StyleDimension.FromPixels(DescriptionHeight);
            HAlign = 0.5f;
            BackgroundColor = new Color(63, 82, 151) * 0.8f;
            BorderColor = Color.Black;
            OverflowHidden = true;
            _content = new UIText(placeholder, 0.8f)
            {
                TextOriginX = 0f,
                TextOriginY = 0f,
                IsWrapped = true,
                WrappedTextBottomPadding = 0f,
                TextColor = new Color(200, 206, 225),
                Left = StyleDimension.FromPixels(6f),
                Top = StyleDimension.FromPixels(ContentTop),
                Width = StyleDimension.FromPixelsAndPercent(-12f, 1f)
            };
            Append(_content);
            OnMouseOver += (_, _) => BorderColor = Colors.FancyUIFatButtonMouseOver;
            OnMouseOut += (_, _) => BorderColor = Color.Black;
        }
        public void SetContents(string contents, string placeholder)
        {
            bool empty = string.IsNullOrEmpty(contents);
            _content.SetText(empty ? placeholder : contents);
            _content.TextColor = empty ? new Color(200, 206, 225) : Color.White;
            Recalculate();
        }
        public void ScrollBy(float delta)
        {
            _scroll += delta;
            _content.Top.Set(ContentTop - _scroll, 0f);
            Recalculate();
        }
        // The wrapped height is only measurable once the panel is in the tree
        // and laid out, so the scroll range is refreshed on every recalc and
        // the offset clamped back inside it.
        public override void Recalculate()
        {
            base.Recalculate();
            MaxScroll = Math.Max(0f, _content.GetDimensions().Height - (GetInnerDimensions().Height - ContentTop));
            float clamped = MathHelper.Clamp(_scroll, 0f, MaxScroll);
            if (Math.Abs(clamped - _scroll) > 0.001f)
            {
                _scroll = clamped;
                _content.Top.Set(ContentTop - _scroll, 0f);
                base.Recalculate();
            }
        }
    }

    // Wrapper holding the description title above the scrolling panel so the
    // label never eats into the input height; PositionRows places this widget.
    private sealed class DescriptionWidget : UIElement
    {
        public readonly DescriptionPanel Panel;
        public DescriptionWidget(string title, string placeholder)
        {
            Width = StyleDimension.FromPercent(1f);
            Height = StyleDimension.FromPixels(DescriptionLabelHeight + DescriptionHeight);
            HAlign = 0.5f;
            UIText label = new(title, 0.8f)
            {
                TextOriginX = 0f,
                TextOriginY = 0f,
                TextColor = new Color(200, 206, 225),
                Left = StyleDimension.FromPixels(2f)
            };
            Append(label);
            Panel = new DescriptionPanel(placeholder)
            {
                Top = StyleDimension.FromPixels(DescriptionLabelHeight)
            };
            Append(Panel);
        }
    }

    // Opens the shared option list beside the editor; picking an option runs
    // the callback and closes the list.
    private void OpenOptionMenu(List<MenuOption> options, Action<int> pick)
    {
        _popupPick = pick;
        _popupList.Clear();
        for (int i = 0; i < options.Count; i++)
        {
            int index = i;
            PresetTextPanel item = new(options[i].Text, 0.8f, options[i].Icon)
            {
                Width = StyleDimension.FromPixelsAndPercent(-20f, 1f),
                Height = StyleDimension.FromPixels(30f),
                HAlign = 0f,
                BackgroundColor = new Color(63, 82, 151) * 0.8f
            };
            item.SetPadding(0);
            item.PaddingTop = 7f;
            item.OnMouseOver += (_, _) => item.BackgroundColor = new Color(73, 94, 171);
            item.OnMouseOut += (_, _) => item.BackgroundColor = new Color(63, 82, 151) * 0.8f;
            item.OnLeftMouseDown += (_, _) =>
            {
                SoundEngine.PlaySound(SoundID.MenuTick);
                CloseOptionMenu();
                PickOption(index);
            };
            _popupList.Add(item);
        }
        // A cancel entry so the popup can be dismissed without picking anything;
        // clicking it just closes the menu.
        UITextPanel<string> cancel = new(L("BestiaryCancel").Value, 0.8f)
        {
            Width = StyleDimension.FromPixelsAndPercent(-20f, 1f),
            Height = StyleDimension.FromPixels(30f),
            HAlign = 0f,
            BackgroundColor = new Color(63, 82, 151) * 0.8f
        };
        cancel.SetPadding(0);
        cancel.PaddingTop = 7f;
        cancel.OnMouseOver += (_, _) => cancel.BackgroundColor = new Color(73, 94, 171);
        cancel.OnMouseOut += (_, _) => cancel.BackgroundColor = new Color(63, 82, 151) * 0.8f;
        cancel.OnLeftMouseDown += (_, _) =>
        {
            SoundEngine.PlaySound(SoundID.MenuClose);
            CloseOptionMenu();
        };
        _popupList.Add(cancel);
        _root.Append(_popup);
    }

    // UIPanel still draws its border corners at zero size, so detach it when closed.
    private void CloseOptionMenu() => _popup.Remove();

    // Selection and scrolling of the option list are handled manually here, on
    // top of the native dispatch. The click fallback follows the press edge
    // (mouseLeft rising) while hovering an entry, matching the native
    // LeftMouseDown semantics; mouseLeftRelease only flips at the end of draw,
    // so a release-based check never coincides with the update phase. The
    // native handlers stay as a fast path; once they close the menu this
    // method sees nothing left. The manual wheel only runs when the native
    // list scroll left the view position untouched, so a working dispatch
    // never scrolls twice.
    private void HandlePopupInput(float viewBefore, int wheelDelta)
    {
        Rectangle bounds = _popup.GetDimensions().ToRectangle();
        bool moved = Math.Abs(_popupScrollbar.ViewPosition - viewBefore) > 0.001f;
        if (!moved && bounds.Contains(Main.mouseX, Main.mouseY) && wheelDelta != 0)
        {
            _popupScrollbar.ViewPosition -= wheelDelta;
            PlayerInput.ScrollWheelDelta = 0;
            _popupList.Recalculate();
        }
        bool pressed = Main.mouseLeft && !_popupLastMouseLeft;
        _popupLastMouseLeft = Main.mouseLeft;
        if (!pressed || PlayerInput.IgnoreMouseInterface)
            return;
        for (int i = 0; i < _popupList.Count; i++)
        {
            Rectangle rect = _popupList._items[i].GetDimensions().ToRectangle();
            if (!rect.Contains(Main.mouseX, Main.mouseY))
                continue;
            int index = i;
            if (_popupList._items[i] is PresetTextPanel)
            {
                SoundEngine.PlaySound(SoundID.MenuTick);
                CloseOptionMenu();
                PickOption(index);
            }
            else
            {
                SoundEngine.PlaySound(SoundID.MenuClose);
                CloseOptionMenu();
            }
            return;
        }
    }

    // Runs the pick callback stored with the last opened menu.
    private void PickOption(int index) => _popupPick?.Invoke(index);

    // Bottom-row buttons: UIAutoScaleTextTextPanel shrinks the label until it
    // fits the button width, so long localized labels never overflow.
    private UIAutoScaleTextTextPanel<LocalizedText> MakeButton(LocalizedText label, float alignment, string snap)
    {
        UIAutoScaleTextTextPanel<LocalizedText> button = new(label, 0.7f, large: true)
        {
            // Three buttons share the bottom row (Back, tab switch, Create).
            Width = StyleDimension.FromPixelsAndPercent(-8f, 1f / 3f),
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
        bool popupOpen = _popup.Parent is not null;
        float popupViewBefore = popupOpen ? _popupScrollbar.ViewPosition : 0f;
        int wheelDelta = PlayerInput.ScrollWheelDelta;
        try
        {
            UserInterface.ActiveInstance = _interface;
            Main.Hairstyles = _creationHairstyles;
            Reposition();
            _interface.Update(time);
            // Escape closes the open option menu, like it closes text fields.
            if (Main.inputTextEscape && _popup.Parent is not null)
            {
                Main.inputTextEscape = false;
                CloseOptionMenu();
            }
            if (_popup.Parent is not null)
                HandlePopupInput(popupViewBefore, wheelDelta);
            // Wheel over the description panel scrolls its wrapped text.
            if (_description.Parent is not null && PlayerInput.ScrollWheelDelta != 0
                && _description.Panel.GetDimensions().ToRectangle().Contains(Main.mouseX, Main.mouseY))
            {
                _description.Panel.ScrollBy(PlayerInput.ScrollWheelDelta);
                PlayerInput.ScrollWheelDelta = 0;
            }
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
        foreach (MenuRow row in _debuffRows)
        {
            row.Input.Remove();
            row.Remove.Remove();
        }
        _debuffRows.Clear();
        for (int i = 0; i < _profile.DebuffResistances.Count; i++)
            AppendDebuffRow();
        PositionRows();
        SyncLayout();
    }

    // Tab switcher button: same geometry as the bottom action buttons. The
    // selected tab stays highlighted so all three can be switched directly.
    private UIAutoScaleTextTextPanel<LocalizedText> MakeTabButton(LocalizedText label, float alignment, EditorTab tab)
    {
        UIAutoScaleTextTextPanel<LocalizedText> button = new(label, 0.7f, large: true)
        {
            Width = StyleDimension.FromPixelsAndPercent(-8f, 1f / 3f),
            Height = StyleDimension.FromPixels(50f),
            HAlign = alignment,
            VAlign = 1f,
            Top = StyleDimension.FromPixels(TabRowTop),
            BackgroundColor = TabIdle,
            BorderColor = Color.Black
        };
        button.SetSnapPoint(tab.ToString(), 0);
        button.OnMouseOver += (_, _) => button.BorderColor = Colors.FancyUIFatButtonMouseOver;
        button.OnMouseOut += (_, _) => button.BorderColor = _tab == tab ? TabSelectedBorder : Color.Black;
        button.OnLeftMouseDown += (_, _) =>
        {
            if (!_pending)
                SelectTab(tab);
        };
        return button;
    }

    // Highlights the selected tab button and restores the other two.
    private void RefreshTabButtons()
    {
        (UIAutoScaleTextTextPanel<LocalizedText> Button, EditorTab Tab)[] tabs =
        {
            (_tabPersonaggio, EditorTab.Personaggio),
            (_tabBestiario, EditorTab.Bestiario),
            (_tabLavoro, EditorTab.Lavoro)
        };
        foreach ((UIAutoScaleTextTextPanel<LocalizedText> button, EditorTab tab) in tabs)
        {
            bool selected = _tab == tab;
            button.BackgroundColor = selected ? TabActive : TabIdle;
            button.BorderColor = selected ? TabSelectedBorder : Color.Black;
        }
    }

    // Positions the four job buttons in a two-by-two grid inside the info
    // panel: two rows, each holding two half-width buttons with a gap.
    private void LayoutJobs()
    {
        const float gap = 8f;
        for (int i = 0; i < _jobButtons.Length; i++)
        {
            UIAutoScaleTextTextPanel<LocalizedText> button = _jobButtons[i];
            button.Top.Set(RowsTop + (i / 2) * RowPitch, 0f);
            button.Width = StyleDimension.FromPixelsAndPercent(-gap, 0.5f);
            button.Left = i % 2 == 0
                ? StyleDimension.FromPixels(0f)
                : StyleDimension.FromPixelsAndPercent(gap, 0.5f);
        }
    }

    // Highlights the selected job; the plain resident has no highlight.
    private void RefreshJobButtons()
    {
        for (int i = 0; i < _jobButtons.Length; i++)
        {
            bool active = _profile.Job == i + 1;
            _jobButtons[i].BackgroundColor = active ? TabActive : TabIdle;
            _jobButtons[i].BorderColor = active ? TabSelectedBorder : Color.Black;
        }
    }

    // Switches the info panel to the given tab. The other tabs' fields stay in
    // the profile; only what is shown changes.
    private void SelectTab(EditorTab tab)
    {
        if (_tab == tab)
            return;
        _tab = tab;
        CloseOptionMenu();
        Focus(Field.None);
        RefreshTabButtons();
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
        }
        else if (_tab == EditorTab.Bestiario)
        {
            _info.Append(_biomeMenu);
            foreach (MenuRow row in _debuffRows)
            {
                _info.Append(row.Input);
                _info.Append(row.Remove);
            }
            _info.Append(_addDebuff);
            _info.Append(_description);
        }
        else if (_tab == EditorTab.Lavoro)
        {
            foreach (UIAutoScaleTextTextPanel<LocalizedText> button in _jobButtons)
                _info.Append(button);
            LayoutJobs();
            RefreshJobButtons();
        }
        PositionRows();
    }

    // A preset menu row: the button shows the current value (or the placeholder)
    // and opens the option list on click.
    private void AppendDebuffRow()
    {
        MenuRow row = new();
        row.Input = MakeMenuButton(L("BestiaryDebuffPlaceholder").Value, () =>
        {
            if (_pending)
                return;
            int index = _debuffRows.IndexOf(row);
            OpenOptionMenu(_debuffOptions, picked =>
            {
                if (index >= 0 && index < _profile.DebuffResistances.Count)
                {
                    _profile.DebuffResistances[index] = _debuffOptions[picked].Value;
                    RefreshText();
                }
            });
        });
        row.Input.Width = StyleDimension.FromPixelsAndPercent(-(SmallButton + 6f), 1f);
        row.Input.HAlign = 0f;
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
    }

    private void RemoveDebuffRow(int index)
    {
        if (index < 0 || index >= _debuffRows.Count)
            return;
        MenuRow row = _debuffRows[index];
        row.Input.Remove();
        row.Remove.Remove();
        _debuffRows.RemoveAt(index);
        _profile.DebuffResistances.RemoveAt(index);
        CloseOptionMenu();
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
        // The extra bottom row needs room below the panel that the native
        // single-row layout does not reserve.
        _root.Height.Set(_baseRoot + extra + BottomRowExtra, 0f);
        _interface.Recalculate();
    }

    // Height of the content of the current tab, used to grow the layout.
    private float ContentBottom()
    {
        if (_tab == EditorTab.Bestiario)
            return Math.Max(_description.Top.Pixels + DescriptionLabelHeight + DescriptionHeight, _addDebuff.Top.Pixels + SmallButton);
        if (_tab == EditorTab.Lavoro)
            return RowsTop + RowPitch + RowHeight;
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
            Field.Description => _profile.BestiaryDescription,
            _ => DialogueAt(_dialogueFocus)
        };
        int limit = _field switch
        {
            Field.Name => ResidentProfile.NameLimit,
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
            case Field.Description:
                _profile.BestiaryDescription = value;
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

    // True when the input currently being typed into has been detached from
    // the interface (for example when the tab switches while it is focused).
    private bool FocusedInputDetached()
    {
        UIElement focused = _field switch
        {
            Field.Name => _name,
            Field.Description => _description,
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
        CloseOptionMenu();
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
        // Keep the option menu beside the editor window; on narrow screens
        // slide it left so it stays on screen.
        float width = _interface.GetDimensions().Width;
        float rootLeft = (width - _root.Width.Pixels) / 2f;
        float left = Math.Min(_root.Width.Pixels + 12f, Math.Max(0f, width - 4f - _popup.Width.Pixels - rootLeft));
        if (_popup.Left.Pixels != left)
        {
            _popup.Left.Set(left, 0f);
            _interface.Recalculate();
        }
    }

    private void Focus(Field field, int index = -1)
    {
        if (_field == field
            && (field != Field.Dialogue || _dialogueFocus == index))
            return;
        _field = field;
        _dialogueFocus = field == Field.Dialogue ? index : -1;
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
            string resistance = DebuffAt(i);
            _debuffRows[i].Input.SetText(string.IsNullOrEmpty(resistance)
                ? L("BestiaryDebuffPlaceholder").Value : ResidentDebuffs.DisplayName(resistance));
            _debuffRows[i].Input.Icon = ResidentBuffArt.For(resistance);
        }
        _biomeMenu.SetText(string.IsNullOrEmpty(_profile.BestiaryBiome) ? L("BestiaryBiomePlaceholder").Value : _profile.BestiaryBiome);
        _biomeMenu.Icon = _biomeOptions.FirstOrDefault(option => option.Text == _profile.BestiaryBiome)?.Icon;
        _description.Panel.SetContents(_field == Field.Description ? _profile.BestiaryDescription + "|" : _profile.BestiaryDescription,
            L("BestiaryDescriptionPlaceholder").Value);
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
