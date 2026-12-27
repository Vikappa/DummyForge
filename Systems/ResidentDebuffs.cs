using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Terraria;
using Terraria.ID;
using Terraria.Localization;

namespace DummyForge.Systems;

internal static class ResidentDebuffs
{
    internal static readonly int[] Options =
    {
        BuffID.OnFire, BuffID.Poisoned, BuffID.Venom, BuffID.CursedInferno,
        BuffID.Frostburn, BuffID.ShadowFlame, BuffID.OnFire3, BuffID.Frostburn2,
        BuffID.Ichor, BuffID.BetsysCurse, BuffID.Oiled
    };

    // Older versions saved the translated label of one of these presets.
    private static readonly int[] LegacyOptions =
    {
        BuffID.OnFire, BuffID.Poisoned, BuffID.Venom, BuffID.Confused, BuffID.Silenced,
        BuffID.Cursed, BuffID.BrokenArmor, BuffID.Weak, BuffID.Slow, BuffID.Horrified,
        BuffID.Chilled, BuffID.Frozen, BuffID.Stoned, BuffID.Webbed
    };

    private static readonly Dictionary<int, string> Keys = Options.Union(LegacyOptions)
        .ToDictionary(id => id, id => "BuffName." + BuffID.Search.GetName(id));
    private static readonly Dictionary<string, int> Ids = Keys.ToDictionary(pair => pair.Value, pair => pair.Key);
    private static readonly Lazy<Dictionary<string, int>> LegacyNames = new(LoadLegacyNames);

    internal static string Key(int id) => Keys.GetValueOrDefault(id, "");

    internal static int Resolve(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return -1;
        value = value.Trim();
        return Ids.TryGetValue(value, out int id) ? id : LegacyNames.Value.GetValueOrDefault(value, -1);
    }

    internal static string Canonicalize(string value)
    {
        int id = Resolve(value);
        return id >= 0 ? Key(id) : value;
    }

    internal static string DisplayName(string value)
    {
        int id = Resolve(value);
        return id >= 0 ? Lang.GetBuffName(id) : value;
    }

    // Read vanilla translations once, only for legacy saves. The server and
    // the player who selected the original label can use different languages.
    private static Dictionary<string, int> LoadLegacyNames()
    {
        Dictionary<string, int> names = new(StringComparer.Ordinal);
        JsonDocumentOptions options = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };
        foreach (GameCulture culture in GameCulture.KnownCultures)
        {
            string path = $"Terraria.Localization.Content.{culture.Name.Replace('-', '_')}.Game.json";
            try
            {
                using Stream stream = typeof(Lang).Assembly.GetManifestResourceStream(path);
                if (stream == null)
                    continue;
                using JsonDocument document = JsonDocument.Parse(stream, options);
                if (document.RootElement.ValueKind != JsonValueKind.Object ||
                    !document.RootElement.TryGetProperty("BuffName", out JsonElement labels) ||
                    labels.ValueKind != JsonValueKind.Object)
                    continue;

                foreach (int id in LegacyOptions)
                    if (labels.TryGetProperty(BuffID.Search.GetName(id), out JsonElement label) &&
                        label.ValueKind == JsonValueKind.String)
                        names.TryAdd(label.GetString(), id);
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                // Preserve unrecognized text if a translation file changes format.
            }
        }
        return names;
    }
}
