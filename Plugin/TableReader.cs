using System;
using System.IO;
using Dalamud.Plugin.Services;
using DomanIchihime.Core;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace DomanIchihime;

internal static unsafe class TableReader
{
    public static Snapshot? Read(IGameGui gui)
    {
        var framework = Framework.Instance();
        if (framework == null || framework->GameVersionString != "2026.11.25.0000.0000")
            throw new InvalidDataException("当前国服版本与牌桌字段记录不一致。");
        var module = AgentModule.Instance();
        if (module == null || module->Initialized == 0)
            return null;
        var agent = (AgentEmj*)module->GetAgentByInternalId(AgentId.Emj);
        if (agent == null || agent->Game == null)
            return null;
        var game = agent->Game;
        if (game->Engine == null || game->Engine->Core == null)
            return null;
        var client = game->Engine->Core->Table;
        if (client == null || client->LocalSeat >= 4)
            return null;
        ref var table = ref client->Table;
        var board = table.Board;
        var history = *(byte**)((byte*)client + 0x13E8);
        if (board == null || history == null)
            return null;
        var count = *(int*)(history + HISTORY_COUNT);
        ref var state = ref board->RoundState;
        var rules = *(byte**)((byte*)&board->RoundState + 0x70);
        if (rules == null || count is < 0 or > 200 || state.DoraIndicatorCount is < 1 or > 5)
            throw new InvalidDataException("等待有效的牌局记录与宝牌。");

        var local = (int)client->LocalSeat;
        var seat = (local - state.StartSeatOffset - state.Dealer) & 3;
        ref var player = ref table.Players[local];
        if (player.Seat != seat || player.HandTileCount is < 0 or > 14)
            throw new InvalidDataException("等待本家座位与手牌同步。");
        var indicators = state.DoraIndicators[..state.DoraIndicatorCount].ToArray();
        var round = new Round(local, state.StartSeatOffset, state.Dealer, state.RoundWind, state.Honba,
            state.RiichiSticks, [.. state.Points], [.. player.HandTiles[..player.HandTileCount]],
            indicators[0], *(int*)(rules + 0xFC));
        var records = new ReadOnlySpan<ActionRecord>(history, count).ToArray();
        for (var i = 0; i < records.Length; i++)
        {
            var item = records[i];
            if (item.Code is 0x100 or 0x200)
                records[i] = new ActionRecord(item.Seat, item.Code, item.Seat == seat ? item.Tile : ushort.MaxValue);
        }

        var rivers = new int[4];
        var melds = new int[4];
        for (var i = 0; i < 4; i++)
        {
            ref var pile = ref board->DiscardPiles[i];
            if (pile.Count is < 0 or > 31 || board->MeldLists[i].Count is < 0 or > 4)
                throw new InvalidDataException("牌河或副露数量异常。");
            foreach (var flags in pile.Flags[..pile.Count])
                if ((flags & 0x2000) == 0)
                    rivers[i]++;
            melds[i] = board->MeldLists[i].Count;
        }

        var stage = *(int*)((byte*)game + 0xF8C);
        var length = *((byte*)game + 0xFA8);
        var menu = stage is 14 or 21 && length <= 5
            ? new ReadOnlySpan<int>((byte*)game + 8, length).ToArray()
            : [];
        var currentSeat = *(int*)(history + 0x1008);
        var drawn = -1;
        if (count > 0 && records[^1].Code is 0x100 or 0x200 && records[^1].Seat == seat)
            drawn = (int)table.DrawnTile.Tile;

        if (agent->Game != game || game->Engine->Core->Table != client || table.Board != board ||
            count != *(int*)(history + HISTORY_COUNT) || state.Dealer != round.Dealer ||
            state.RoundWind != round.Wind || state.Honba != round.Honba)
            throw new InvalidDataException("牌桌正在切换。");
        var choosingReach = stage == 14 && *((byte*)game + 0x1C + seat) != 0 && state.IsRiichi[seat] == 0;
        var window = gui.GetAddonByName<AtkUnitBase>("Emj");
        var chooser = window != null && window->IsReady && window->IsVisible ? window->GetNodeById(CHI_PANEL) : null;
        var choosingChi = chooser != null && chooser->IsVisible();
        return new Snapshot(round, records, state.WallTilesRemaining, indicators, *(int*)(rules + 0xE0),
            drawn, stage, menu, currentSeat, rivers, melds, choosingReach, choosingChi);
    }

    #region 常量

    internal const uint CHI_PANEL = 52;
    private const int HISTORY_COUNT = 0x1000;

    #endregion
}
