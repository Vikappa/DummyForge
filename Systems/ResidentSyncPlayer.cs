using Terraria.ModLoader;

namespace DummyForge.Systems;

public sealed class ResidentSyncPlayer : ModPlayer
{
    public override void OnEnterWorld() => DummyForgeMod.RequestSnapshot();
}
