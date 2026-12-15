using System;
using System.Numerics;
using Dalamud.Configuration;

namespace DomanIchihime;

[Serializable]
internal sealed class HighlightSettings : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    public bool Enabled = true;
    public bool Compact;
    public bool Alternatives = true;
    public bool Labels = true;
    public bool Furiten = true;
    public bool NoYaku = true;
    public bool CallPreview = true;
    public bool ReachScores = true;
    public bool Dora = true;
    public bool Matching = true;
    public bool TileCounts = true;
    public bool SnapBottomRight = true;
    public bool ShowHintsOnce;
    internal bool ReplaceHints => Labels && SnapBottomRight;
    public Vector3 PrimaryColor = new(85f / 255, 1, 145f / 255);
    public Vector3 AlternativeColor = new(1, 217f / 255, 105f / 255);
    public float Thickness = 3.5f;
}
