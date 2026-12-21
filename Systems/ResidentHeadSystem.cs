using System;
using System.Collections.Generic;
using System.IO;
using DummyForge.Content.NPCs;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.GameContent;
using Terraria.Graphics.Renderers;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace DummyForge.Systems;

// NPC housing and housing flags use TextureAssets.NpcHead directly. Give each
// registered head slot its own portrait rendered by the native player head renderer.
public sealed class ResidentHeadSystem : ModSystem, INeedRenderTargetContent
{
    private const int TargetSize = 84; // Same dimensions as Terraria's player-head render target.
    private const int PortraitsPerFrame = 4;
    private readonly Dictionary<int, int> _headSlots = new();
    private readonly Asset<Texture2D>[] _originals = new Asset<Texture2D>[ResidentWorld.Capacity];
    private readonly Asset<Texture2D>[] _portraits = new Asset<Texture2D>[ResidentWorld.Capacity];
    private readonly ResidentProfile[] _rendered = new ResidentProfile[ResidentWorld.Capacity];
    private readonly Color[] _pixels = new Color[TargetSize * TargetSize];
    private Asset<Texture2D> _fallback;
    private RenderTarget2D _target;
    private volatile bool _resetRequested;

    public bool IsReady => !_resetRequested;

    public override void PostSetupContent()
    {
        if (Main.dedServ)
            return;

        RunOnGraphicsThread(RegisterPortraits);
    }

    private void RegisterPortraits()
    {
        int guideHead = NPC.TypeToDefaultHeadIndex(NPCID.Guide);
        if (guideHead < 0 || guideHead >= TextureAssets.NpcHead.Length)
            return;
        _fallback = TextureAssets.NpcHead[guideHead];
        for (int slot = 0; slot < ResidentWorld.Capacity; slot++)
        {
            int head = NPC.TypeToDefaultHeadIndex(ResidentNPC.GetTypeForSlot(slot));
            if (head <= 0 || head >= TextureAssets.NpcHead.Length || !_headSlots.TryAdd(head, slot))
                continue;
            _originals[slot] = TextureAssets.NpcHead[head];
            TextureAssets.NpcHead[head] = _fallback;
        }
        Main.ContentThatNeedsRenderTargets.Add(this);
        On_NPCHeadRenderer.DrawWithOutlines += DrawMapHead;
    }

    public override void Unload()
    {
        if (Main.dedServ)
            return;

        RunOnGraphicsThread(Release);
    }

    private void Release()
    {
        On_NPCHeadRenderer.DrawWithOutlines -= DrawMapHead;
        Main.ContentThatNeedsRenderTargets.Remove(this);
        foreach (var (head, slot) in _headSlots)
        {
            // Restore only the assets owned or assigned by this system.
            if (head < TextureAssets.NpcHead.Length &&
                (TextureAssets.NpcHead[head] == _portraits[slot] || TextureAssets.NpcHead[head] == _fallback))
                TextureAssets.NpcHead[head] = _originals[slot];
            _portraits[slot]?.Dispose();
        }
        _target?.Dispose();
        _headSlots.Clear();
        Array.Clear(_portraits);
        Array.Clear(_rendered);
        Array.Clear(_originals);
        _target = null;
        _fallback = null;
    }

    private static void RunOnGraphicsThread(Action action)
    {
        if (AssetRepository.IsMainThread)
            action();
        else
            Main.RunOnMainThread(action).GetAwaiter().GetResult();
    }

    public override void OnWorldUnload() => Reset();

    public void Reset() => _resetRequested = true;

    public void PrepareRenderTarget(GraphicsDevice device, SpriteBatch spriteBatch)
    {
        if (_resetRequested)
        {
            foreach (var (head, slot) in _headSlots)
                ClearPortrait(head, slot);
            _target?.Dispose();
            _target = null;
            _resetRequested = false;
        }

        int generated = 0;
        foreach (var (head, slot) in _headSlots)
        {
            ResidentProfile profile = Main.gameMenu ? null : ResidentWorld.Get(slot);
            if (ReferenceEquals(_rendered[slot], profile))
                continue;

            ClearPortrait(head, slot);
            if (profile == null || generated >= PortraitsPerFrame)
                continue;

            // Profiles are replaced when a slot is loaded, synced or reused. A
            // portrait therefore needs rendering just once per profile per client.
            _rendered[slot] = profile;
            generated++;
            try
            {
                Asset<Texture2D> portrait = RenderPortrait(device, spriteBatch, profile, slot);
                if (portrait != null)
                {
                    _portraits[slot] = portrait;
                    TextureAssets.NpcHead[head] = portrait;
                }
            }
            catch (Exception ex)
            {
                // A custom draw layer may fail for an inanimate player. Keep the
                // native fallback and avoid retrying that profile every frame.
                Mod.Logger.Warn($"Could not render resident portrait for slot {slot + 1}.", ex);
            }
        }
    }

    private void ClearPortrait(int head, int slot)
    {
        if (_portraits[slot] != null && head < TextureAssets.NpcHead.Length &&
            TextureAssets.NpcHead[head] == _portraits[slot])
            TextureAssets.NpcHead[head] = _fallback;
        _portraits[slot]?.Dispose();
        _portraits[slot] = null;
        _rendered[slot] = null;
    }

    private Asset<Texture2D> RenderPortrait(GraphicsDevice device, SpriteBatch spriteBatch, ResidentProfile profile, int slot)
    {
        Player player = new() { isFullbright = true, direction = 1 };
        profile.ApplyAppearance(player);
        using (new Main.CurrentPlayerOverride(player))
        {
            player.ResetEffects();
            player.ResetVisibleAccessories();
            player.UpdateDyes();
            player.DisplayDollUpdate();
            player.UpdateSocialShadow();
            player.PlayerFrame();

            if (_target == null || _target.IsDisposed)
                _target = new RenderTarget2D(device, TargetSize, TargetSize, false, SurfaceFormat.Color,
                    DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
            RenderTargetBinding[] previousTargets = device.GetRenderTargets();
            Viewport previousViewport = device.Viewport;
            Rectangle previousScissor = device.ScissorRectangle;
            try
            {
                device.SetRenderTarget(_target);
                device.Clear(Color.Transparent);
                spriteBatch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.PointClamp,
                    DepthStencilState.None, RasterizerState.CullCounterClockwise);
                try
                {
                    Main.PlayerRenderer.DrawPlayerHead(Main.Camera, player, new Vector2(TargetSize / 2f));
                }
                finally
                {
                    spriteBatch.End();
                }
            }
            finally
            {
                device.SetRenderTargets(previousTargets);
                device.Viewport = previousViewport;
                device.ScissorRectangle = previousScissor;
            }
        }

        // Trim the transparent margins to keep the same apparent size as native
        // town-NPC icons. The rawimg reader preserves the rendered RGBA pixels.
        _target.GetData(_pixels);
        int left = TargetSize, top = TargetSize, right = -1, bottom = -1;
        for (int y = 0; y < TargetSize; y++)
        for (int x = 0; x < TargetSize; x++)
        {
            if (_pixels[y * TargetSize + x].PackedValue == 0)
                continue;
            left = Math.Min(left, x);
            top = Math.Min(top, y);
            right = Math.Max(right, x);
            bottom = Math.Max(bottom, y);
        }
        if (right < left || bottom < top)
            return null;

        using MemoryStream data = new();
        using (BinaryWriter writer = new(data, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(ImageIO.VERSION);
            writer.Write(right - left + 1);
            writer.Write(bottom - top + 1);
            for (int y = top; y <= bottom; y++)
            for (int x = left; x <= right; x++)
                writer.Write(_pixels[y * TargetSize + x].PackedValue);
        }
        data.Position = 0;
        return Main.Assets.CreateUntracked<Texture2D>(data, $"DummyForge/ResidentHead{slot}.rawimg");
    }

    private void DrawMapHead(On_NPCHeadRenderer.orig_DrawWithOutlines orig, NPCHeadRenderer self, Entity entity,
        int headId, Vector2 position, Color color, float rotation, float scale, SpriteEffects effects)
    {
        if (self != Main.TownNPCHeadRenderer || !_headSlots.ContainsKey(headId))
        {
            orig(self, entity, headId, position, color, rotation, scale, effects);
            return;
        }

        // The native map renderer caches outlined textures permanently. Draw our
        // current portrait directly so a reused resident slot never shows an old head.
        Texture2D texture = TextureAssets.NpcHead[headId].Value;
        Main.spriteBatch.Draw(texture, position, null, color, rotation, texture.Size() / 2f, scale, effects, 0f);
    }
}
