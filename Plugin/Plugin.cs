using System;
using System.IO;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using DomanIchihime.Core;

namespace DomanIchihime;

public sealed class Plugin : IDalamudPlugin
{
    private readonly IDalamudPluginInterface pluginInterface;
    private readonly ICommandManager commands;
    private readonly IFramework framework;
    private readonly IGameGui gui;
    private readonly Advisor advisor;
    private readonly Session session = new();
    private readonly WindowSystem windows = new("DomanIchihime");
    private readonly SettingsWindow settingsWindow;
    private readonly AdviceWindow adviceWindow;
    private readonly TableOverlay overlay;
    private long nextRead;

    public Plugin(IDalamudPluginInterface pluginInterface, ICommandManager commands, IFramework framework, IGameGui gui,
        ITextureProvider textures, IAddonLifecycle lifecycle)
    {
        this.pluginInterface = pluginInterface;
        this.commands = commands;
        this.framework = framework;
        this.gui = gui;
        advisor = new Advisor(pluginInterface.ConfigDirectory.FullName, pluginInterface.AssemblyLocation);
        var settings = pluginInterface.GetPluginConfig() as HighlightSettings ?? new HighlightSettings
        {
            ShowHintsOnce = true
        };
        settingsWindow = new SettingsWindow(pluginInterface, settings, advisor, session);
        windows.AddWindow(settingsWindow);
        adviceWindow = new AdviceWindow(gui, textures, settings, advisor, session, lifecycle, pluginInterface);
        windows.AddWindow(adviceWindow);
        overlay = new TableOverlay(gui, settings);
        commands.AddHandler(COMMAND, new CommandInfo((_, _) => settingsWindow.Toggle())
        {
            HelpMessage = "打开或关闭多玛一姬设置"
        });
        pluginInterface.UiBuilder.Draw += Draw;
        pluginInterface.UiBuilder.OpenMainUi += Open;
        pluginInterface.UiBuilder.OpenConfigUi += Open;
        framework.Update += Update;
    }

    public void Dispose()
    {
        framework.Update -= Update;
        pluginInterface.UiBuilder.Draw -= Draw;
        pluginInterface.UiBuilder.OpenMainUi -= Open;
        pluginInterface.UiBuilder.OpenConfigUi -= Open;
        commands.RemoveHandler(COMMAND);
        overlay.Dispose();
        adviceWindow.Dispose();
        windows.RemoveAllWindows();
        advisor.Dispose();
    }

    private void Open() => settingsWindow.IsOpen = true;

    private void Update(IFramework sender)
    {
        var now = Environment.TickCount64;
        if (now < nextRead)
            return;
        nextRead = now + 100;
        Snapshot? snapshot;
        try
        {
            snapshot = TableReader.Read(gui);
            session.Update(snapshot);
        }
        catch (InvalidDataException error)
        {
            snapshot = null;
            session.Pause(error.Message);
        }

        advisor.Update(session, snapshot);
        settingsWindow.Frame = snapshot;
        overlay.Update(snapshot, session.Current, advisor.Suggestions);
    }

    private void Draw()
    {
        overlay.Draw();
        windows.Draw();
    }

    #region 常量

    private const string COMMAND = "/ichihime";

    #endregion
}
