using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent.Tile_Entities;
using Terraria.ModLoader;

namespace DummyForge.Systems;

// Watches the local player's mannequin dress-up panel through tileEntityAnchor.
// When an anchored mannequin panel closes, the client asks the server to bring
// that doll to life if it carries the Mannequin Soul. The checks here only
// avoid pointless requests; the server repeats every validation.
public sealed class MannequinSoulPlayer : ModPlayer
{
    private int _openEntityId = -1;
    private Point16 _openPosition;

    public override void OnEnterWorld()
    {
        _openEntityId = -1;
        _openPosition = default;
    }

    public override void PostUpdate()
    {
        if (Main.dedServ || Main.gameMenu || Player.whoAmI != Main.myPlayer)
        {
            _openEntityId = -1;
            return;
        }

        bool alive = Player.active && !Player.dead;
        TileEntity anchor = alive ? Player.tileEntityAnchor.GetTileEntity() : null;
        TEDisplayDoll openDoll = anchor as TEDisplayDoll;
        int currentId = openDoll?.ID ?? -1;
        Point16 currentPosition = openDoll?.Position ?? default;

        if (currentId == _openEntityId)
        {
            if (currentId >= 0)
                _openPosition = currentPosition;
            return;
        }

        int closedId = _openEntityId;
        Point16 closedPosition = _openPosition;
        _openEntityId = currentId;
        _openPosition = currentId >= 0 ? currentPosition : default;

        // Dying, leaving the world or entering a menu closes the panel without
        // counting as a user-triggered closure.
        if (closedId < 0 || !alive)
            return;

        if (!TileEntity.ByID.TryGetValue(closedId, out TileEntity entity) ||
            entity is not TEDisplayDoll doll ||
            doll.Position != closedPosition ||
            !Player.InInteractionRange(closedPosition.X, closedPosition.Y, TileReachCheckSettings.Simple) ||
            !ResidentWorld.HasMannequinSoul(doll))
            return;

        DummyForgeMod.RequestMannequinTransform(closedPosition);
    }
}
