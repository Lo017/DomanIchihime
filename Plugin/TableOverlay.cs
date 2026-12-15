using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using DomanIchihime.Core;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Bounds = FFXIVClientStructs.FFXIV.Common.Math.Bounds;

namespace DomanIchihime;

internal sealed class TableOverlay(IGameGui gui, HighlightSettings settings) : IDisposable
{
    private readonly uint[] tiles = new uint[3];
    private static readonly string[] Counts = ["余 0", "余 1", "余 2", "余 3", "余 4"];
    private Snapshot? snapshot;
    private Replay? replay;

    private readonly (uint Id, nint Address, byte Red, byte Green, byte Blue)[] originals =
        new (uint, nint, byte, byte, byte)[3];

    private int tintedCount;
    private int tileCount;
    private int[] chiTiles = [];
    private int menuRow = -1;
    private int menuLength;

    public void Update(Snapshot? frame, Replay? current, IReadOnlyList<Suggestion> suggestions)
    {
        snapshot = frame;
        replay = current;
        tileCount = 0;
        chiTiles = [];
        menuRow = -1;
        if (frame == null || current == null || current.Ended || suggestions.Count == 0)
            return;

        var first = suggestions[0];
        if (frame.ChoosingChi)
        {
            chiTiles = first.Meld.Tiles;
            return;
        }

        menuLength = frame.Menu?.Length ?? 0;
        if (first.Action >= 37)
        {
            menuRow = Decision.MenuRow(frame, first.Action);
            return;
        }

        foreach (var move in suggestions)
        {
            var index = frame.DiscardIndex(move.Action, current.Hand.Count);
            if (index < 0)
            {
                if (tileCount == 0)
                    return;
                continue;
            }

            tiles[tileCount++] = HandNode(index, frame.Round.Tiles.Length);
            if (tileCount == tiles.Length)
                break;
        }
    }

    private static uint HandNode(int index, int count) => index switch
    {
        0 => 134,
        _ when index == count => 135,
        _ => 1340000u + (uint)index
    };

    public static unsafe int RaisedDiscard(AtkUnitBase* table, Snapshot frame, int handCount)
    {
        var mouse = ImGui.GetMousePos() - ImGui.GetMainViewport().Pos;
        var scale = table->RootNode->ScaleX;
        for (var index = 0; index < handCount; index++)
        {
            var id = HandNode(index, frame.Round.Tiles.Length);
            var owner = table->GetNodeById(id);
            if (owner == null || !owner->IsVisible() || mouse.X < owner->ScreenX ||
                mouse.X >= owner->ScreenX + owner->Width * scale)
                continue;
            var surface = GetTileSurface(table, id);
            if (surface == null || surface->ParentNode == null || surface->ParentNode->Y >= 0 ||
                mouse.Y < surface->ScreenY || mouse.Y >= owner->ScreenY + owner->Height * scale)
                continue;
            return frame.DiscardAt(index, handCount);
        }

        return -1;
    }

    public unsafe void Dispose()
    {
        if (tintedCount > 0)
            RestoreHand(gui.GetAddonByName<AtkUnitBase>("Emj"));
    }

    private unsafe void RestoreHand(AtkUnitBase* table)
    {
        if (table != null && table->IsReady)
        {
            for (var index = 0; index < tintedCount; index++)
            {
                var saved = originals[index];
                var surface = GetTileSurface(table, saved.Id);
                if ((nint)surface != saved.Address)
                    continue;
                surface->MultiplyRed = saved.Red;
                surface->MultiplyGreen = saved.Green;
                surface->MultiplyBlue = saved.Blue;
                surface->IsDirty = true;
            }
        }

        tintedCount = 0;
    }

    private unsafe void DrawHand(AtkUnitBase* table)
    {
        var count = settings.Compact || !settings.Alternatives ? 1 : tileCount;
        for (var index = 0; index < count; index++)
        {
            var surface = GetTileSurface(table, tiles[index]);
            if (surface == null)
                continue;
            var color = index == 0
                ? settings.PrimaryColor
                : Vector3.Lerp(Vector3.One, settings.AlternativeColor, 0.86f);
            originals[tintedCount++] = (tiles[index], (nint)surface, surface->MultiplyRed,
                surface->MultiplyGreen,
                surface->MultiplyBlue);
            surface->MultiplyRed = (byte)(surface->MultiplyRed * color.X);
            surface->MultiplyGreen = (byte)(surface->MultiplyGreen * color.Y);
            surface->MultiplyBlue = (byte)(surface->MultiplyBlue * color.Z);
            surface->IsDirty = true;
        }
    }

    private static unsafe AtkResNode* GetTileSurface(AtkUnitBase* table, uint id)
    {
        var hand = table->GetComponentByNodeId(id);
        if (hand == null)
            return null;
        var node = hand->GetNodeById(9);
        if (node == null)
            return null;
        var tile = node->GetComponent();
        return tile == null ? null : tile->GetNodeById(3);
    }

    public unsafe void Draw()
    {
        if (tintedCount == 0 && (!settings.Enabled || snapshot == null || replay == null || replay.Ended))
            return;
        var window = gui.GetAddonByName<AtkUnitBase>("Emj");
        if (tintedCount > 0)
            RestoreHand(window);
        if (!settings.Enabled || window == null || !window->IsReady || !window->IsVisible || window->RootNode == null)
            return;
        if (snapshot != null && replay is { Ended: false } &&
            (settings.Dora || settings.Matching || settings.TileCounts))
            DrawTileInfo(window, snapshot, replay);
        if (tileCount > 0)
        {
            DrawHand(window);
            return;
        }

        if (menuRow < 0 && chiTiles.Length == 0)
            return;
        var scale = window->RootNode->ScaleX;
        var owner = chiTiles.Length == 3 ? GetChiGroup(window) : GetMenuRow(window, menuRow);
        if (owner == null || scale <= 0)
            return;

        var origin = ImGui.GetMainViewport().Pos + new Vector2(owner->ScreenX, owner->ScreenY);
        var color = ImGui.ColorConvertFloat4ToU32(new Vector4(settings.PrimaryColor, 1));
        DrawMenu(origin, new Vector2(owner->Width, owner->Height) * scale, scale / 1.2f, color);
    }

    private unsafe void DrawTileInfo(AtkUnitBase* window, Snapshot current, Replay state)
    {
        var viewport = ImGui.GetMainViewport().Pos;
        var mouse = ImGui.GetMousePos() - viewport;
        var scale = window->RootNode->ScaleX;
        var list = ImGui.GetForegroundDrawList();
        var hand = current.Round.Tiles;
        var sweep = settings.Dora ? (float)(ImGui.GetTime() % 2.4) : 1f;
        for (var index = 0; index < state.Hand.Count; index++)
        {
            if (index >= hand.Length && current.Drawn < 0)
                break;
            var id = HandNode(index, hand.Length);
            var owner = window->GetNodeById(id);
            if (owner == null || !owner->IsVisible())
                continue;
            var tile = Tile.FromGame(index < hand.Length ? hand[index] : (uint)current.Drawn);
            var shine = sweep < 1 && state.DoraCount(tile) > 0;
            var hovered = mouse.X >= owner->ScreenX && mouse.X < owner->ScreenX + owner->Width * scale &&
                          mouse.Y >= owner->ScreenY - 5 * scale && mouse.Y < owner->ScreenY + owner->Height * scale;
            if (!hovered && !shine)
                continue;
            var surface = GetTileSurface(window, id);
            if (surface == null || !surface->IsVisible())
                continue;
            var origin = viewport + new Vector2(surface->ScreenX, surface->ScreenY);
            if (shine && surface->Alpha_2 > 0)
            {
                var start = origin + new Vector2(2, 3) * scale;
                var face = new Vector2(surface->Width - 6, surface->Height - 9) * scale;
                DrawDora(list, start, face, sweep, surface->Alpha_2);
            }

            if (!hovered || mouse.Y < surface->ScreenY)
                continue;
            var kind = Tile.Kind(tile);
            if (settings.Matching)
                DrawMatches(window, kind, viewport, scale);
            if (!settings.TileCounts)
                continue;
            var count = Counts[state.Unseen[kind]];
            var size = ImGui.CalcTextSize(count) * (13 * scale / ImGui.GetFontSize());
            var pos = origin + new Vector2(surface->Width / 2f, surface->Height - 3) * scale - size / 2;
            var pad = new Vector2(3, 1) * scale;
            list.AddRectFilled(pos - pad, pos + size + pad, 0xEF191720, 4 * scale);
            list.AddText(ImGui.GetFont(), 13 * scale, pos, 0xFFE5F5FF, count);
        }
    }

    private static void DrawDora(ImDrawListPtr list, Vector2 start, Vector2 size, float progress, byte alpha)
    {
        var edge = new Vector2(size.X * 0.45f, 0);
        var top = start + new Vector2((size.X + size.Y + 2 * edge.X) * progress - edge.X, 0);
        var bottom = top + new Vector2(-1, 1) * size.Y;
        var white = TRANSPARENT_WHITE | (uint)(alpha / 2) << 24;
        var uv = ImGui.GetFontTexUvWhitePixel();
        list.PushClipRect(start, start + size, true);
        list.PrimReserve(12, 6);
        var first = list.VtxCurrentIdx;
        ReadOnlySpan<ushort> indices = [0, 2, 3, 0, 3, 1, 2, 4, 5, 2, 5, 3];
        foreach (var index in indices)
            list.PrimWriteIdx((ushort)(first + index));
        list.PrimWriteVtx(top - edge, uv, TRANSPARENT_WHITE);
        list.PrimWriteVtx(bottom - edge, uv, TRANSPARENT_WHITE);
        list.PrimWriteVtx(top, uv, white);
        list.PrimWriteVtx(bottom, uv, white);
        list.PrimWriteVtx(top + edge, uv, TRANSPARENT_WHITE);
        list.PrimWriteVtx(bottom + edge, uv, TRANSPARENT_WHITE);
        list.PopClipRect();
    }

    private static unsafe int FaceIndex(AtkComponentBase* tile)
    {
        if (tile == null)
            return -1;
        var image = tile->GetImageNodeById(4);
        if (image == null || !image->IsVisible() || image->PartsList == null || image->PartsList->Parts == null ||
            image->PartId >= image->PartsList->PartCount)
            return -1;
        var asset = image->PartsList->Parts[image->PartId].UldAsset;
        if (asset == null || asset->AtkTexture.TextureType != TextureType.Resource ||
            asset->AtkTexture.Resource == null)
            return -1;
        var icon = asset->AtkTexture.Resource->IconId;
        return icon is >= 76041 and <= 76077 ? (int)icon - 76041 : -1;
    }

    private static unsafe void DrawMatches(AtkUnitBase* window, int kind, Vector2 viewport, float scale)
    {
        ref var manager = ref window->UldManager;
        for (var index = 0; index < manager.NodeListCount; index++)
        {
            var node = manager.NodeList[index];
            if (node == null || node->ParentNode == null || !node->IsVisible())
                continue;
            var parent = node->ParentNode->NodeId;
            if (parent is 116 or 119 or 122 or 125 && (int)node->Type is >= 1021 and <= 1024)
            {
                MarkMatch(node->GetComponent(), kind, viewport, scale);
                continue;
            }

            if (parent != 111 || (int)node->Type is < 1060 or > 1063)
                continue;
            var meld = node->GetComponent();
            if (meld == null)
                continue;
            for (uint slot = 2; slot <= 5; slot++)
            {
                var part = meld->GetNodeById(slot);
                if (part == null || !part->IsVisible())
                    continue;
                var tile = part->GetComponent();
                if (tile != null && (int)node->Type == 1060)
                {
                    var inner = tile->GetNodeById(9);
                    if (inner == null || !inner->IsVisible())
                        continue;
                    tile = inner->GetComponent();
                }

                MarkMatch(tile, kind, viewport, scale);
            }
        }
    }

    private static unsafe void MarkMatch(AtkComponentBase* tile, int kind, Vector2 viewport, float scale)
    {
        if (tile == null || Tile.Kind(FaceIndex(tile)) != kind)
            return;
        var surface = tile->GetNodeById(5);
        if (surface == null || !surface->IsVisible())
            return;
        Bounds bounds;
        surface->GetBounds(&bounds);
        var start = viewport + new Vector2(bounds.Pos1.X, bounds.Pos1.Y);
        var end = viewport + new Vector2(bounds.Pos2.X, bounds.Pos2.Y);
        var list = ImGui.GetForegroundDrawList();
        list.AddRectFilled(start, end, 0x503ACEFF, 3 * scale);
        list.AddRect(start, end, 0xFF52EAFF, 3 * scale, 2 * scale);
    }

    private unsafe AtkComponentNode* GetChiGroup(AtkUnitBase* window)
    {
        var panel = window->GetComponentByNodeId(TableReader.CHI_PANEL);
        if (panel == null || panel->OwnerNode == null || !panel->OwnerNode->IsVisible())
            return null;
        for (uint id = 5; id <= 10; id++)
        {
            var option = panel->GetNodeById(id);
            if (option == null || !option->IsVisible())
                continue;
            var group = option->GetComponent();
            if (group == null)
                continue;

            var index = 0;
            for (; index < chiTiles.Length; index++)
            {
                var cell = group->GetNodeById((uint)index + 3);
                if (cell == null)
                    break;
                if (FaceIndex(cell->GetComponent()) != chiTiles[index])
                    break;
            }

            if (index == chiTiles.Length)
                return group->OwnerNode;
        }

        return null;
    }

    private unsafe AtkComponentNode* GetMenuRow(AtkUnitBase* window, int index)
    {
        var panel = window->GetNodeById(104);
        if (panel == null || !panel->IsVisible())
            return null;
        var component = panel->GetComponent();
        if (component == null)
            return null;
        var node = component->GetNodeById(3);
        if (node == null || !node->IsVisible())
            return null;
        var menu = node->GetAsAtkComponentList();
        if (menu == null || menu->ListLength != menuLength)
            return null;
        var row = menu->GetItemRenderer(index);
        if (row == null || row->ListItemIndex != index || row->OwnerNode == null || !row->OwnerNode->IsVisible())
            return null;
        return row->OwnerNode;
    }

    private void DrawMenu(Vector2 origin, Vector2 size, float unit, uint color)
    {
        var list = ImGui.GetForegroundDrawList();
        var left = origin + new Vector2(2) * unit;
        var right = origin + size - new Vector2(2, 3) * unit;
        list.AddRect(left, right, 0xCC0F2514, 8 * unit, (settings.Thickness + 2.5f) * unit);
        list.AddRectFilled(left, right, color & 0x28FFFFFF, 8 * unit);
        list.AddRect(left, right, color, 8 * unit, settings.Thickness * unit);
    }

    #region 常量

    private const uint TRANSPARENT_WHITE = 0x00FFFFFF;

    #endregion
}
