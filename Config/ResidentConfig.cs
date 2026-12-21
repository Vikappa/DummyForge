using DummyForge.Systems;
using Newtonsoft.Json;
using Terraria.ModLoader.Config;

namespace DummyForge.Config;

public sealed class ResidentConfig : ModConfig
{
    public override ConfigScope Mode => ConfigScope.ClientSide;

    // This is an action panel for the current world, not a persisted setting.
    [JsonIgnore]
    [ShowDespiteJsonIgnore]
    [CustomModConfigItem(typeof(ResidentSlotElement))]
    public int SlotManager { get; set; }

    private static uint _serial;
    internal static (uint Request, ForgeResult Result, int Slot)? LastResult { get; private set; }

    internal static uint NextRequest() => ++_serial;

    internal static void RecordResult(uint request, ForgeResult result, int slot)
    {
        LastResult = (request, result, slot);
    }
}
