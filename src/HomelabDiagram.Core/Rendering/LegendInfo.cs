using HomelabDiagram.Core.Model;

namespace HomelabDiagram.Core.Rendering;

/// <summary>What a legend can explain, and which of it the diagram actually uses.</summary>
public sealed record LegendInfo(IReadOnlyList<string> Used, IReadOnlyList<string> Speeds)
{
    /// <summary>Every row, in the standard order. "logical" is the tunnel row (its key from before links had kinds).</summary>
    public static readonly IReadOnlyList<string> AllKeys =
        ["trunk", "access", "bond", "console", "logical", "wireless", "powerline", "power", "flow", "speed", "public", "internal", "lan", "ticks", "overlay"];

    /// <summary>The row key of a link type: "type:" and its key ("type:hdmi"). Its text is the link type's name.</summary>
    public static string TypeKey(string id) => "type:" + id;

    /// <summary>The link type key in a row key made by <see cref="TypeKey"/>, else null.</summary>
    public static string? TypeOfKey(string key) => key.StartsWith("type:", StringComparison.Ordinal) ? key[5..] : null;

    /// <summary>Every row a legend can show in this project: the standard ones, with a row per link type after the console row.</summary>
    public static IReadOnlyList<string> KeysFor(Project p) =>
        [.. AllKeys.SelectMany(k => k == "console" ? [k, .. p.LinkTypes.Select(t => TypeKey(t.Id))] : new[] { k })];

    /// <summary>English default text of a row (translate with RenderContext.L).</summary>
    public static string DefaultText(string key) => key switch
    {
        "trunk" => "802.1Q trunk (tagged VLANs)",
        "access" => "access link, coloured by network",
        "bond" => "link aggregation (LACP): cables bonded into one link",
        "console" => "console (HDMI + USB)",
        "logical" => "over the internet (not a cable)",
        "wireless" => "Wi-Fi",
        "powerline" => "powerline (network over the mains wiring)",
        "power" => "power (plug at the powered device)",
        "flow" => "data flow or dependency",
        "speed" => "line width = speed",
        "public" => "public via reverse proxy",
        "internal" => "local DNS only",
        "lan" => "only from LAN / VPN",
        "ticks" => "port networks (tall = untagged)",
        "overlay" => "member of an overlay network (Tailscale…)",
        _ => key,
    };

    /// <summary>Rows for everything the project uses, in the standard order; speeds fastest first.</summary>
    public static LegendInfo Of(Project p)
    {
        var ctx = new RenderContext(p);
        var used = new HashSet<string>();
        var speeds = new HashSet<string>();
        foreach (var c in p.Links.Where(p.Shows))
        {
            if (p.TypeOf(c) is { } type)
            {
                used.Add(TypeKey(type.Id));
                continue;
            }
            switch (c.Kind)
            {
                case LinkKind.Console: used.Add("console"); break;
                case LinkKind.Tunnel: used.Add("logical"); break;
                case LinkKind.Wireless: used.Add("wireless"); break;
                case LinkKind.Power: used.Add("power"); break;
                case LinkKind.Powerline: used.Add("powerline"); break;
                case LinkKind.Flow: used.Add("flow"); break;
                default:
                    used.Add(LinkRenderer.LookOf(ctx, c).Trunk ? "trunk" : "access");
                    if (string.IsNullOrEmpty(c.Speed)) break; // not known yet (imported files): nothing to explain
                    used.Add("speed");
                    speeds.Add(c.Speed);
                    break;
            }
        }
        if (p.Shows(LinkKind.Cable) && Bonds.Of(p).Count > 0) used.Add("bond");
        if (p.Nodes.Any(n => n.OverlayIds.Any(o => p.FindVlan(o) is not null))) used.Add("overlay");
        foreach (var n in p.Nodes)
        {
            switch (n)
            {
                case DeviceNode d:
                    if (d.Host is not null) used.Add("public");
                    if (d.Internal is not null) used.Add("internal");
                    if (d.ShowPortRow && d.Ports.Any(x => x.Untagged is not null || x.Tagged.Count > 0)) used.Add("ticks");
                    break;
                case ItemNode i:
                    if (i.Host is not null || i.Rows.Any(r => r.Host is not null)) used.Add("public");
                    if (i.Internal is not null) used.Add("internal");
                    if (i.Exposure == "local") used.Add("lan");
                    break;
            }
        }
        var theme = ctx.Theme;
        return new LegendInfo(
            KeysFor(p).Where(used.Contains).ToList(),
            speeds.OrderByDescending(theme.SpeedWidth).ThenBy(s => s).ToList());
    }
}
