using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using DomanIchihime.Core;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace DomanIchihime;

internal sealed class AdviceWindow : Window, IDisposable
{
    private readonly IGameGui gui;
    private readonly IAddonLifecycle lifecycle;
    private readonly IDalamudPluginInterface pluginInterface;
    private int changedNodes;
    private bool showQuestion;
    private bool drawingHints;
    private (nint Node, float X, float Y)? bubblePosition;
    private byte panelAlpha = byte.MaxValue;
    private readonly HighlightSettings settings;
    private readonly Advisor advisor;
    private readonly Session session;
    private readonly ISharedImmediateTexture[] faces;
    private readonly ISharedImmediateTexture tileBase;
    private readonly ISharedImmediateTexture frameCorners;
    private readonly ISharedImmediateTexture frameHorizontal;
    private readonly ISharedImmediateTexture frameVertical;
    private readonly ISharedImmediateTexture frameCenter;
    private Vector2 origin;
    private float unit;
    private Vector2 tableStart;
    private float tableScale;
    private string readyTitle = string.Empty;
    private int[] lastWaits = [];
    private int lastEvent;
    private int[] waits = [];
    private int[] preview = [];
    private int previewDiscard = -1;
    private int[] riskTiles = [];
    private int riskEvent;
    private int riskDiscard;
    private bool riskFuriten;
    private bool riskYaku;
    private ulong furiten;
    private ulong missingYaku;
    private ulong selfOnly;
    private string warning = string.Empty;
    private float inset;
    private static readonly string[] Counts = ["0 张", "1 张", "2 张", "3 张", "4 张"];

    public AdviceWindow(IGameGui gui, ITextureProvider textures, HighlightSettings settings, Advisor advisor,
        Session session, IAddonLifecycle lifecycle, IDalamudPluginInterface pluginInterface) : base(FREE_WINDOW_NAME,
        ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.AlwaysAutoResize |
        ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoBackground, true)
    {
        this.gui = gui;
        this.lifecycle = lifecycle;
        this.pluginInterface = pluginInterface;
        this.settings = settings;
        this.advisor = advisor;
        this.session = session;
        faces =
        [
            .. Enumerable.Range(76041, 37).Select(id =>
                textures.GetFromGameIcon(new GameIconLookup((uint)id, hiRes: false)))
        ];
        tileBase = textures.GetFromGame("ui/uld/EmjTile.tex");
        frameCorners = textures.GetFromGame("ui/uld/EmjHintWindow_BgCorner.tex");
        frameHorizontal = textures.GetFromGame("ui/uld/EmjHintWindow_BgNormal_H.tex");
        frameVertical = textures.GetFromGame("ui/uld/EmjHintWindow_BgNormal_V.tex");
        frameCenter = textures.GetFromGame("ui/uld/EmjHintWindow_BgNormal_HV.tex");
        RespectCloseHotkey = false;
        ShowCloseButton = false;
        DisableWindowSounds = true;
        IsOpen = true;
        lifecycle.RegisterListener(AddonEvent.PreUpdate, "Emj", UpdateHintPanel);
        lifecycle.RegisterListener(AddonEvent.PreFinalize, "Emj", UpdateHintPanel);
        lifecycle.RegisterListener(AddonEvent.PreDraw, "Emj", DrawHintPanel);
        lifecycle.RegisterListener(AddonEvent.PostDraw, "Emj", DrawHintPanel);
    }

    public unsafe void Dispose()
    {
        lifecycle.UnregisterListener(UpdateHintPanel);
        lifecycle.UnregisterListener(DrawHintPanel);
        if (bubblePosition != null)
            PositionBubble(gui.GetAddonByName<AtkUnitBase>("Emj"), false);
    }

    private unsafe void PositionBubble(AtkUnitBase* table, bool active)
    {
        if (table == null || !table->IsReady || (!active && bubblePosition == null))
            return;
        var portrait = table->GetComponentByNodeId(PORTRAIT);
        if (portrait == null)
            return;
        var bubble = portrait->GetNodeById(SPEECH_BUBBLE);
        if (bubble == null)
            return;
        if (!active)
        {
            if (bubblePosition is { } original && original.Node == (nint)bubble)
                bubble->SetPositionFloat(original.X, original.Y);
            bubblePosition = null;
            return;
        }

        var score = portrait->GetNodeById(10);
        var badge = portrait->GetNodeById(3);
        if (score == null || badge == null)
            return;
        if (bubblePosition?.Node != (nint)bubble)
            bubblePosition = ((nint)bubble, bubble->X, bubble->Y);
        var x = (score->X + score->Width + badge->X - bubble->Width) / 2;
        var y = score->Y + score->Height - bubble->Height;
        if (!bubble->X.Equals(x) || !bubble->Y.Equals(y))
            bubble->SetPositionFloat(x, y);
    }

    private unsafe void UpdateHintPanel(AddonEvent type, AddonArgs args)
    {
        if (type == AddonEvent.PreFinalize)
        {
            bubblePosition = null;
            drawingHints = false;
            changedNodes = 0;
            return;
        }

        var table = args.GetAddonPointer<AtkUnitBase>();
        var enabled = settings.ReplaceHints && table->IsReady && table->IsVisible &&
                      session.Current is not { Ended: true };
        var hint = enabled ? table->GetNodeById(HINT_PANEL) : null;
        PositionBubble(table, hint != null && hint->IsVisible());
    }

    private unsafe void DrawHintPanel(AddonEvent type, AddonArgs args)
    {
        var table = args.GetAddonPointer<AtkUnitBase>();
        if (type == AddonEvent.PostDraw)
        {
            if (changedNodes == 0)
                return;
            var changed = changedNodes;
            changedNodes = 0;
            var original = table->GetComponentByNodeId(HINT_PANEL);
            if (original == null)
                return;
            for (var id = 2; id <= QUESTION_MARK; id++)
            {
                if ((changed & (1 << id)) == 0)
                    continue;
                var child = original->GetNodeById((uint)id);
                if (child != null)
                    child->ToggleVisibility(id != QUESTION_MARK || !showQuestion);
            }

            return;
        }

        drawingHints = false;
        if (!settings.ReplaceHints || !table->IsReady || !table->IsVisible)
            return;
        var button = table->GetNodeById(HINT_BUTTON);
        var slot = table->GetNodeById(HINT_PANEL);
        if (button == null || slot == null || !button->IsVisible())
            return;
        var bulb = button->GetAsAtkComponentCheckBox();
        var panel = slot->GetComponent();
        if (bulb == null || panel == null)
            return;

        if (settings.ShowHintsOnce && bulb->IsEnabled)
        {
            var module = EmjModule.Instance();
            if (module == null)
                return;
            if (module->HideHints)
            {
                module->HideHints = false;
                module->HasChanges = true;
                module->SaveFile(false);
            }

            if (!bulb->IsChecked)
                bulb->SetChecked(true);
            if (!slot->IsVisible())
                slot->ToggleVisibility(true);
            settings.ShowHintsOnce = false;
            pluginInterface.SavePluginConfig(settings);
        }

        if (!bulb->IsChecked || !slot->IsVisible() || session.Current is { Ended: true })
            return;
        showQuestion = session.Current != null && advisor is
        {
            CanDownload: false,
            Suggestions.Count: 0,
            Waits.Length: 0
        };
        for (var id = 2; id <= QUESTION_MARK; id++)
        {
            var child = panel->GetNodeById((uint)id);
            if (child == null)
                continue;
            var visible = id == QUESTION_MARK && showQuestion;
            if (child->NodeFlags.HasFlag(NodeFlags.Visible) == visible)
                continue;
            changedNodes |= 1 << id;
            child->ToggleVisibility(visible);
        }

        drawingHints = !showQuestion;
    }

    public override unsafe bool DrawConditions()
    {
        if (!settings.Labels || session.Current is { Ended: true })
            return false;
        var table = gui.GetAddonByName<AtkUnitBase>("Emj");
        if (table == null || !table->IsVisible || table->RootNode == null)
            return false;

        var root = table->RootNode;
        tableScale = root->ScaleX;
        if (tableScale <= 0)
            return false;
        preview = [];
        previewDiscard = -1;
        if (session.Current is { } replay && advisor.DiscardFrame is { } frame)
        {
            previewDiscard = TableOverlay.RaisedDiscard(table, frame, replay.Hand.Count);
            if (previewDiscard >= 0)
                preview = advisor.PreviewWaits(replay, previewDiscard);
        }

        if (!settings.SnapBottomRight)
        {
            panelAlpha = byte.MaxValue;
            return true;
        }

        var slot = table->GetNodeById(HINT_PANEL);
        if (!drawingHints || slot == null || !slot->IsVisible())
            return false;
        panelAlpha = slot->Alpha_2;
        if (panelAlpha == 0)
            return false;
        tableStart = ImGui.GetMainViewport().Pos + new Vector2(slot->ScreenX, slot->ScreenY);
        return true;
    }

    public override void PreDraw()
    {
        waits = advisor.Waits;
        inset = settings.SnapBottomRight && waits.Length == 0 ? 0 : 52;
        if (settings.SnapBottomRight)
        {
            WindowName = FREE_WINDOW_NAME + "Table";
            Flags |= ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings;
            ImGui.SetNextWindowPos(tableStart - new Vector2(inset * tableScale, 0));
            ImGui.SetNextWindowSize(new Vector2(TABLE_WIDTH + inset, TABLE_HEIGHT) * tableScale);
            return;
        }

        WindowName = FREE_WINDOW_NAME;
        Flags &= ~(ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);
        var viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos + new Vector2(24, viewport.Size.Y * 0.36f), ImGuiCond.FirstUseEver);
    }

    public override void Draw()
    {
        var replay = session.Current;
        var moves = advisor.Suggestions;
        var count = moves.Count;
        if (count > 0 && (settings.Compact || moves[0].Waiting.Length == 0))
            count = 1;

        var embedded = settings.SnapBottomRight;
        unit = embedded ? tableScale : ImGui.GetFontSize() / 17;
        var left = embedded ? ImGui.GetWindowPos() : ImGui.GetCursorScreenPos();
        origin = left + new Vector2(inset * unit, 0);
        var ready = waits.Length > 0 && replay != null;
        if (ready && replay != null && (waits != lastWaits || lastEvent != replay.Events.Count))
        {
            lastWaits = waits;
            lastEvent = replay.Events.Count;
            var total = waits.Sum(kind => replay.Unseen[kind]);
            readyTitle = $"听牌 · {waits.Length} 种 · {total} 张";
        }

        var first = count > 0 ? moves[0] : null;
        var shown = ready ? waits : preview;
        var discard = previewDiscard;
        if (!ready && discard < 0 && first is { Waits.Length: > 0 })
        {
            shown = first.Waits;
            discard = first.Action;
        }

        if (replay != null && shown.Length > 0)
        {
            if (riskTiles != shown || riskEvent != replay.Events.Count || riskDiscard != discard ||
                riskFuriten != settings.Furiten || riskYaku != settings.NoYaku)
            {
                riskTiles = shown;
                riskEvent = replay.Events.Count;
                riskDiscard = discard;
                riskFuriten = settings.Furiten;
                riskYaku = settings.NoYaku;
                var (discarded, noYaku, tsumoOnly) = replay.WaitRisks(shown, discard);
                var labels = new List<string>(3);
                furiten = 0;
                if (settings.Furiten)
                {
                    furiten = discarded;
                    if (discarded != 0)
                        labels.Add("舍牌振听");
                    if (replay.MissedTile >= 0)
                    {
                        labels.Add(replay.LocalReached ? "立直振听" : "同巡振听");
                        furiten |= 1UL << replay.MissedTile;
                    }
                }

                missingYaku = settings.NoYaku ? noYaku : 0;
                selfOnly = settings.NoYaku ? tsumoOnly : 0;
                if (missingYaku != 0)
                    labels.Add(shown.All(tile => (missingYaku & (1UL << tile)) != 0) ? "无役" : "部分无役");
                if (selfOnly != 0)
                    labels.Add("须自摸成役");
                warning = string.Join("  ·  ", labels);
                if (discard >= 0 && warning.Length > 0)
                    warning = $"打{Suggestion.TileName(discard)}后  {warning}";
            }
        }
        else
        {
            riskTiles = [];
            warning = string.Empty;
            furiten = 0;
        }

        DrawDetails(first);
        var message = "等待下一次操作";
        if (advisor.CanDownload)
            message = "请在 /ichihime 设置模型";
        else if (replay == null)
            message = "等待下一局配牌";

        if (embedded)
            DrawTable(moves, count, ready, message);
        else
            DrawFloating(moves, count, ready, message);
        if (replay == null)
            return;
        if (!ready)
        {
            if (preview.Length > 0)
                DrawWaits(replay, preview);
            return;
        }

        var height = embedded ? TABLE_HEIGHT : ROW_HEIGHT;
        var center = left + new Vector2(23, height / 2f) * unit;
        var radius = 19 * unit;
        ImGui.SetCursorScreenPos(center - new Vector2(radius));
        ImGui.InvisibleButton("##ShowWaits", new Vector2(2 * radius), ImGuiButtonFlags.MouseButtonLeft);
        var held = ImGui.IsItemActive() && ImGui.IsMouseDown(ImGuiMouseButton.Left);
        var list = ImGui.GetWindowDrawList();
        list.AddCircleFilled(center, radius + 2 * unit, Fade(0xEE13101A));
        list.AddCircleFilled(center, radius, Fade(held ? 0xFF163D7Du : 0xFF2158BBu));
        var ring = ImGui.IsItemHovered() || held ? IVORY : GOLD;
        list.AddCircle(center, radius - unit, Fade(furiten != 0 ? ALERT : ring), 0, 2.5f * unit);
        list.AddCircle(center, radius - 4 * unit, Fade(0x9970ACDF), 0, unit);
        list.AddLine(center - new Vector2(0, 9 * unit), center + new Vector2(0, 2 * unit), Fade(IVORY), 4 * unit);
        list.AddCircleFilled(center + new Vector2(0, 8 * unit), 2.4f * unit, Fade(IVORY));
        if (held && ImGui.GetIO().MouseDownDuration[0] >= 0.15f)
            DrawWaits(replay, waits);
    }

    private void DrawDetails(Suggestion? move)
    {
        var comparison = settings.ReachScores ? move?.ReachComparison : null;
        var plans = settings.CallPreview ? move?.CallPlans : null;
        var lines = plans?.Length ?? 0;
        if (!string.IsNullOrEmpty(comparison))
            lines++;
        if (warning.Length > 0)
            lines++;
        if (lines == 0)
            return;

        var saved = origin;
        var height = Math.Max(46, 22 * lines + 18);
        var width = settings.SnapBottomRight ? TABLE_WIDTH : WIDTH;
        var offset = settings.SnapBottomRight ? 113 : 5;
        origin.Y -= (height + offset) * unit;
        var viewport = ImGui.GetMainViewport();
        origin.Y = Math.Max(origin.Y, viewport.Pos.Y);
        var list = ImGui.GetWindowDrawList();
        list.PushClipRect(viewport.Pos, viewport.Pos + viewport.Size, false);
        try
        {
            Frame(width, height, 0xDFFFFFFF);
            var y = (height - 22 * (lines - 1)) / 2f;
            if (warning.Length > 0)
            {
                Label(warning, width / 2f, y, 17, ALERT);
                y += 22;
            }

            if (!string.IsNullOrEmpty(comparison))
            {
                Label(comparison, width / 2f, y, 15, GOLD);
                y += 22;
            }

            if (plans == null)
                return;
            foreach (var plan in plans)
            {
                Label(plan, width / 2f, y, 15, IVORY);
                y += 22;
            }
        }
        finally
        {
            list.PopClipRect();
            origin = saved;
        }
    }

    private void DrawTable(IReadOnlyList<Suggestion> moves, int count, bool ready, string message)
    {
        if (count == 0)
        {
            Label(ready ? readyTitle : message, TABLE_WIDTH / 2f, 36, 19, ready ? GOLD : IVORY);
            return;
        }

        var first = moves[0];
        if (first.Meld.Tiles.Length > 0)
        {
            Label("推荐", 52, 36, 19, GOLD);
            DrawMeld(first, 36, 234, 0.94f);
            return;
        }

        if (first.Waiting.Length == 0)
        {
            Label("推荐", 82, 36, 19, GOLD);
            Label(first.Title, 213, 36, 20, IVORY);
            return;
        }

        Label("推荐", 46, 22, 18, GOLD);
        Label(first.Title, 46, 47, 16, IVORY);
        Face(first.Action, 84, 10, 1, 0.95f);
        var mouse = (ImGui.GetMousePos() - origin) / unit;
        var choice = first;
        for (var index = 1; index < count; index++)
        {
            var move = moves[index];
            var x = 137 + (index - 1) * 40;
            if (move.Action >= 37)
            {
                Label(move.Title, x + 15, 36, 14, IVORY);
                continue;
            }

            var hovered = !ready && mouse.Y is >= 12 and < 60 && mouse.X >= x && mouse.X < x + 35 &&
                          ImGui.IsWindowHovered();
            if (hovered)
                choice = move;
            Face(move.Action, x, hovered ? 13 : 16, 1);
        }

        var list = ImGui.GetWindowDrawList();
        list.AddLine(origin + new Vector2(221, 13) * unit, origin + new Vector2(221, 59) * unit, Fade(0x806A92A6),
            unit);
        if (ready)
        {
            Label("听牌", 283, 23, 19, GOLD);
            Label(first.Progress, 283, 48, 16, IVORY);
        }
        else
        {
            Label(choice.Waiting, 283, 23, 18, GOLD);
            Label(choice.Progress, 283, 48, 16, IVORY);
        }
    }

    private void DrawFloating(IReadOnlyList<Suggestion> moves, int count, bool ready, string message)
    {
        var height = Math.Max(count, 1) * ROW_HEIGHT;
        ImGui.Dummy(new Vector2(WIDTH + inset, height) * unit);
        Frame(WIDTH, height, 0xFFFFFFFF);
        if (count == 0)
            Label(ready ? readyTitle : message, WIDTH / 2f, ROW_HEIGHT / 2f, 17, ready ? GOLD : IVORY);
        var primary = ImGui.ColorConvertFloat4ToU32(new Vector4(settings.PrimaryColor, 1));
        var secondary = ImGui.ColorConvertFloat4ToU32(new Vector4(settings.AlternativeColor, 1));
        for (var index = 0; index < count; index++)
        {
            var move = moves[index];
            var y = index * ROW_HEIGHT;
            var accent = index == 0 ? primary : secondary;
            var middle = y + ROW_HEIGHT / 2f;
            if (move.Meld.Tiles.Length > 0)
            {
                Label("推荐", 43, middle, 18, GOLD);
                DrawMeld(move, middle, 212, 0.73f);
                continue;
            }

            if (move.Action < 37)
                Face(move.Action, 12, y + 6, 1);
            if (move.Waiting.Length == 0)
            {
                Label(move.Title, move.Action < 37 ? 102 : WIDTH / 2f, middle, 19, accent);
                continue;
            }

            Label(move.Title, 90, middle, 17, accent);
            Label(move.Waiting, 175, middle, 17, IVORY);
            Label(move.Progress, 261, middle, 16, IVORY);
        }
    }

    private void DrawMeld(Suggestion move, float middle, float center, float scale)
    {
        var (tiles, called) = move.Meld;
        var title = move.Action switch
        {
            >= 38 and <= 40 => "吃",
            41 => "碰",
            _ when called == 0 => "明杠",
            _ when called == 3 => "加杠",
            _ => "暗杠"
        };
        var step = 44 * scale;
        var left = center - tiles.Length * step / 2;
        Label(title, left - 36, middle, 21, IVORY);
        for (var index = 0; index < tiles.Length; index++)
        {
            var x = left + step * index;
            var y = middle - 26 * scale;
            if (index == called)
                y -= 5 * scale;
            Face(tiles[index], x, y, 1, scale);
            if (index != called)
                continue;
            var start = origin + new Vector2(x + 4 * scale, y + 57 * scale) * unit;
            ImGui.GetWindowDrawList().AddRectFilled(start, start + new Vector2(34, 3) * (unit * scale),
                Fade(GOLD), unit);
        }
    }

    private unsafe void DrawWaits(Replay replay, int[] tiles)
    {
        var table = gui.GetAddonByName<AtkUnitBase>("Emj");
        if (table == null || !table->IsVisible)
            return;
        var first = table->GetNodeById(134);
        var sticks = table->GetNodeById(99);
        if (first == null || sticks == null)
            return;

        var viewport = ImGui.GetMainViewport();
        var center = sticks->ScreenX + sticks->Width * tableScale / 2;
        var bottom = first->ScreenY - 12 * tableScale;
        var spacing = Math.Min(48f, 480f / tiles.Length);
        var width = 24 + tiles.Length * spacing;
        unit = tableScale;
        origin = viewport.Pos + new Vector2(center - width * unit / 2, bottom - 94 * unit);
        var list = ImGui.GetWindowDrawList();
        list.PushClipRect(viewport.Pos, viewport.Pos + viewport.Size, false);
        try
        {
            Frame(width, 94, 0xBFFFFFFF);
            var factor = Math.Min(1, (spacing - 3) / 42);
            for (var index = 0; index < tiles.Length; index++)
            {
                var tile = tiles[index];
                var remaining = replay.Unseen[tile];
                var x = 12 + (index + 0.5f) * spacing;
                Face(tile, x - 21 * factor, 37 - 27.5f * factor, remaining == 0 ? 0.4f : 1, factor);
                var bit = 1UL << tile;
                var color = remaining == 0 ? FADED : IVORY;
                if ((missingYaku & bit) != 0)
                    color = 0xFF52ACFF;
                else if ((selfOnly & bit) != 0)
                    color = GOLD;
                if ((furiten & bit) != 0)
                {
                    var top = origin + new Vector2(x - 21 * factor, 37 - 27.5f * factor) * unit;
                    list.AddRect(top, top + new Vector2(42, 55) * (unit * factor), Fade(ALERT), 4 * unit, 2.5f * unit);
                }

                Label(Counts[remaining], x, 75, 17, color);
            }
        }
        finally
        {
            list.PopClipRect();
        }
    }

    private void Frame(float width, float height, uint tint)
    {
        tint = Fade(tint);
        var corners = frameCorners.GetWrapOrDefault();
        var horizontal = frameHorizontal.GetWrapOrDefault();
        var vertical = frameVertical.GetWrapOrDefault();
        var center = frameCenter.GetWrapOrDefault();
        if (corners == null || horizontal == null || vertical == null || center == null)
            return;
        var list = ImGui.GetWindowDrawList();
        var cap = Math.Min(height / 2, 32);
        for (var row = 0; row < 2; row++)
        {
            var y = row == 0 ? 0 : height - cap;
            var v = row == 0 ? 0 : 1 - cap / 64;
            for (var col = 0; col < 2; col++)
            {
                var x = col == 0 ? 0 : width - 16;
                var u = col * 0.5f;
                list.AddImage(corners.Handle, origin + new Vector2(x, y) * unit,
                    origin + new Vector2(x + 16, y + cap) * unit, new Vector2(u, v),
                    new Vector2(u + 0.5f, v + cap / 64), tint);
            }

            for (var x = 16f; x < width - 16; x += 16)
            {
                var w = Math.Min(16, width - 16 - x);
                list.AddImage(horizontal.Handle, origin + new Vector2(x, y) * unit,
                    origin + new Vector2(x + w, y + cap) * unit, new Vector2(0, v),
                    new Vector2(w / 16, v + cap / 64), tint);
            }
        }

        for (var y = cap; y < height - cap; y += 16)
        {
            var h = Math.Min(16, height - cap - y);
            for (var col = 0; col < 2; col++)
            {
                var x = col == 0 ? 0 : width - 16;
                var u = col * 0.5f;
                list.AddImage(vertical.Handle, origin + new Vector2(x, y) * unit,
                    origin + new Vector2(x + 16, y + h) * unit, new Vector2(u, 0.5f),
                    new Vector2(u + 0.5f, 0.5f + h / 32), tint);
            }

            for (var x = 16f; x < width - 16; x += 16)
            {
                var w = Math.Min(16, width - 16 - x);
                list.AddImage(center.Handle, origin + new Vector2(x, y) * unit,
                    origin + new Vector2(x + w, y + h) * unit, Vector2.Zero, new Vector2(w / 32, h / 32), tint);
            }
        }
    }

    private void Face(int tile, float x, float y, float opacity, float factor = 0.75f)
    {
        var face = faces[tile].GetWrapOrDefault();
        var background = tileBase.GetWrapOrDefault();
        if (face == null || background == null)
            return;
        var list = ImGui.GetWindowDrawList();
        var start = origin + new Vector2(x, y) * unit;
        var tint = Fade(ImGui.ColorConvertFloat4ToU32(new Vector4(1, 1, 1, opacity)));
        var scale = unit * factor;
        var atlas = new Vector2(196, 172);
        var size = new Vector2(42, 55);
        if (panelAlpha == byte.MaxValue)
        {
            list.AddImage(background.Handle, start, start + size * scale, Vector2.Zero, size / atlas, tint);
            list.AddImage(face.Handle, start, start + new Vector2(40, 52) * scale, Vector2.Zero, Vector2.One, tint);
            return;
        }

        var innerStart = new Vector2(2, 3);
        var innerEnd = new Vector2(38, 49);
        ReadOnlySpan<Vector4> strips =
        [
            new(0, 0, size.X, innerStart.Y),
            new(0, innerEnd.Y, size.X, size.Y),
            new(0, innerStart.Y, innerStart.X, innerEnd.Y),
            new(innerEnd.X, innerStart.Y, size.X, innerEnd.Y)
        ];
        foreach (var strip in strips)
        {
            var min = new Vector2(strip.X, strip.Y);
            var max = new Vector2(strip.Z, strip.W);
            list.AddImage(background.Handle, start + min * scale, start + max * scale, min / atlas, max / atlas, tint);
        }

        var icon = new Vector2(40, 52);
        list.AddImage(face.Handle, start + innerStart * scale, start + innerEnd * scale,
            innerStart / icon, innerEnd / icon, tint);
    }

    private uint Fade(uint color)
    {
        if (panelAlpha == byte.MaxValue)
            return color;
        var alpha = ((color >> 24) * panelAlpha + 127) / 255;
        return (color & 0x00FFFFFF) | (alpha << 24);
    }

    private void Label(string text, float x, float y, float pixels, uint color)
    {
        var list = ImGui.GetWindowDrawList();
        var extent = ImGui.CalcTextSize(text) * (pixels * unit / ImGui.GetFontSize());
        var center = origin + new Vector2(x, y) * unit - extent * 0.5f;
        var pos = new Vector2(MathF.Round(center.X), MathF.Round(center.Y));
        list.AddText(ImGui.GetFont(), pixels * unit, pos + new Vector2(unit), Fade(0xFF120C08), text);
        list.AddText(ImGui.GetFont(), pixels * unit, pos, Fade(color), text);
    }

    #region 常量

    private const uint PORTRAIT = 38;
    private const uint SPEECH_BUBBLE = 2;
    private const uint HINT_BUTTON = 9;
    private const uint HINT_PANEL = 45;
    private const int QUESTION_MARK = 8;
    private const string FREE_WINDOW_NAME = "多玛一姬 · 建议###DomaIchihimeAdvice";
    private const uint ALERT = 0xFF776DFF;
    private const uint GOLD = 0xFF8AE7FF;
    private const uint IVORY = 0xFFDDF4FF;
    private const uint FADED = 0xFF938F89;
    private const int TABLE_WIDTH = 350;
    private const int TABLE_HEIGHT = 72;
    private const int WIDTH = 316;
    private const int ROW_HEIGHT = 52;

    #endregion
}
