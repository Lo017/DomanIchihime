using System.Linq;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using DomanIchihime.Core;

namespace DomanIchihime;

internal sealed class SettingsWindow(
    IDalamudPluginInterface pluginInterface,
    HighlightSettings settings,
    Advisor advisor,
    Session session) : Window("多玛一姬", ImGuiWindowFlags.AlwaysAutoResize)
{
    public Snapshot? Frame { get; set; }

    public override void Draw()
    {
        var replacing = settings.ReplaceHints;
        var changed = ImGui.Checkbox("牌桌高亮", ref settings.Enabled);
        ImGui.SameLine();
        changed |= ImGui.Checkbox("显示建议", ref settings.Labels);
        changed |= ImGui.Checkbox("精简模式（仅首选）", ref settings.Compact);
        ImGui.BeginDisabled(!settings.Labels);
        changed |= ImGui.Checkbox("替换游戏「显示提示」", ref settings.SnapBottomRight);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("勾选后自动点亮一次牌桌上的灯泡，之后用灯泡开关建议。");
        ImGui.EndDisabled();
        if (replacing != settings.ReplaceHints)
            settings.ShowHintsOnce = settings.ReplaceHints;
        if (ImGui.CollapsingHeader("牌局辅助"))
        {
            changed |= ImGui.Checkbox("振听提醒", ref settings.Furiten);
            ImGui.SameLine();
            changed |= ImGui.Checkbox("副露无役提醒", ref settings.NoYaku);
            changed |= ImGui.Checkbox("吃碰预演", ref settings.CallPreview);
            ImGui.SameLine();
            changed |= ImGui.Checkbox("立直与默听评分", ref settings.ReachScores);
            changed |= ImGui.Checkbox("宝牌扫光", ref settings.Dora);
            ImGui.SameLine();
            changed |= ImGui.Checkbox("同牌联动", ref settings.Matching);
            changed |= ImGui.Checkbox("悬停显示余牌张数", ref settings.TileCounts);
        }

        if (ImGui.CollapsingHeader("高亮外观"))
        {
            ImGui.BeginDisabled(settings.Compact);
            changed |= ImGui.Checkbox("高亮次选牌", ref settings.Alternatives);
            ImGui.EndDisabled();
            ImGui.SetNextItemWidth(190);
            changed |= ImGui.ColorEdit3("首选颜色", ref settings.PrimaryColor, ImGuiColorEditFlags.NoInputs);
            ImGui.SameLine();
            changed |= ImGui.ColorEdit3("次选颜色", ref settings.AlternativeColor, ImGuiColorEditFlags.NoInputs);
            ImGui.SetNextItemWidth(190);
            changed |= ImGui.SliderFloat("操作菜单描边粗细", ref settings.Thickness, 1.5f, 6, "%.1f",
                ImGuiSliderFlags.AlwaysClamp);
        }

        if (changed)
            pluginInterface.SavePluginConfig(settings);

        ImGui.Separator();
        ImGui.TextUnformatted(advisor.Status);
        if (advisor.CanDownload)
        {
            if (ImGui.Button("下载 Mortal-S42（43.67 MB）"))
                advisor.Load(true);
        }
        else if (advisor.Received < ModelStore.SIZE)
        {
            ImGui.ProgressBar((float)advisor.Received / ModelStore.SIZE);
        }

        if (!ImGui.CollapsingHeader("牌局调试"))
            return;
        ImGui.TextUnformatted(session.Status);
        var replay = session.Current;
        if (Frame == null || replay == null)
            return;
        var round = Frame.Round;
        var wind = round.Wind == 0 ? "东" : "南";
        ImGui.TextUnformatted($"{wind} {round.Dealer + 1} 局　{round.Honba} 本场　余 {replay.Wall} 张");
        ImGui.TextUnformatted($"手牌　{string.Join(" ", replay.Hand.Select(Tile.Name))}");
        if (advisor.Suggestions.Count > 0)
        {
            foreach (var move in advisor.Suggestions)
            {
                var defence = move.Action < 37 && Frame.Stage == 14 ? replay.Defence(move.Action) : string.Empty;
                ImGui.TextUnformatted($"{move.Title}　{move.Waiting}　{move.Progress}　{move.Effective}　{defence}");
            }

            ImGui.Separator();
        }

        ImGui.TextUnformatted($"点数　{string.Join("　", round.Scores)}");
        ImGui.TextUnformatted(
            $"指示牌　{string.Join(" ", Frame.Indicators.Select(Tile.FromGame).Select(Tile.Name))}");
        ImGui.TextUnformatted($"局号 {session.Number}　记录 {Frame.Records.Length}　阶段 {Frame.Stage}");
        if (replay.Events.Count > 1)
            ImGui.TextUnformatted(replay.Events[^1]);
        if (ImGui.Button("复制本局 MJAI 牌谱"))
            ImGui.SetClipboardText(string.Join('\n', replay.Events));
    }
}
