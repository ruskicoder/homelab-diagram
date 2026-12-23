using System.Globalization;
using HomelabDiagram.Core.Commands;
using HomelabDiagram.Core.Model;
using HomelabDiagram.Core.Rendering;
using HomelabDiagram.Core.Text;

namespace HomelabDiagram.Core.Tests;

/// <summary>The names under the jacks of a port row: they never run into each other, and a name cut short is whole in the tooltip.</summary>
public class PortRowTests
{
    private static Project Example() => ProjectJson.Deserialize(File.ReadAllText(Repo.Path_("examples", "example.homelab.json")));

    private sealed record Label(double Left, double Right, string Text, string? Title);

    private static IEnumerable<SvgEl> All(SvgEl e) => [e, .. (e.Children ?? []).SelectMany(All)];

    private static string? Attr(SvgEl e, string name) => e.Attrs.FirstOrDefault(a => a.Key == name).Value;

    /// <summary>The name under each jack of a card, in the row's order.</summary>
    private static List<Label> Labels(Project p, string id)
    {
        var card = NodeRenderer.Render(new RenderContext(p), p.Find(id)!).Element;
        return [.. All(card).Where(e => e.Tag == "g" && Attr(e, "class") == "jack").Select(jack =>
        {
            var text = jack.Children!.Last(c => c.Tag == "text" && Attr(c, "font-size") == "10.5");
            var cx = double.Parse(Attr(text, "x")!, CultureInfo.InvariantCulture);
            var w = TextMetrics.Width(text.Text, 10.5, 500);
            return new Label(cx - w / 2, cx + w / 2, text.Text!, jack.Children!.FirstOrDefault(c => c.Tag == "title")?.Text);
        })];
    }

    private static void NoneOverlap(List<Label> labels)
    {
        for (var i = 1; i < labels.Count; i++)
            Assert.True(labels[i - 1].Right <= labels[i].Left,
                $"“{labels[i - 1].Text}” ends at {labels[i - 1].Right:0.#}, after “{labels[i].Text}” starts at {labels[i].Left:0.#}");
    }

    /// <summary>A switch with a port row, and a device with a long name on each given port (null: the port stays free).</summary>
    private static Project Switch(params string?[] names)
    {
        var p = new Project { Meta = new Meta { Title = "Test" } };
        p = p.Run(new AddNode
        {
            Node = new DeviceNode
            {
                Id = "sw",
                Role = "switch",
                Name = "Switch",
                ShowPortRow = true,
                X = 0,
                Y = 0,
                Ports = [.. names.Select((_, i) => new Port { Id = $"p{i + 1}", Label = $"{i + 1}" })],
            },
        });
        for (var i = 0; i < names.Length; i++)
        {
            if (names[i] is not { } name) continue;
            p = p.Run(
                new AddNode { Node = new DeviceNode { Id = $"d{i}", Name = name, X = i * 300, Y = 400, Ports = [new Port { Id = "eth0" }] } },
                new Connect { Link = new Link { Id = $"c{i}", A = new("sw", $"p{i + 1}"), B = new($"d{i}", "eth0") } });
        }
        return p;
    }

    [Fact]
    public void No_two_port_names_overlap_in_the_example_lab()
    {
        var p = Example();
        var rows = p.Nodes.OfType<DeviceNode>().Where(n => n.ShowPortRow && n.Ports.Count > 1).ToList();
        Assert.NotEmpty(rows);
        foreach (var n in rows) NoneOverlap(Labels(p, n.Id));
    }

    [Fact]
    public void Long_names_on_neighbouring_ports_are_cut_short_and_whole_in_the_tooltip()
    {
        string[] names = ["Maple Gateway", "Studio Wi-Fi Access Point", "Automation Hub", "Living Room TV",
            "Office Printer Laser", "Garage Door Controller", "Backup NAS Synology", "Kitchen Display"];
        var labels = Labels(Switch(names), "sw");
        Assert.Equal(8, labels.Count);
        NoneOverlap(labels);
        for (var i = 0; i < names.Length; i++)
        {
            if (labels[i].Text == names[i]) continue;
            Assert.EndsWith("…", labels[i].Text);
            Assert.Equal($"{i + 1}: {names[i]}", labels[i].Title);
        }
        Assert.Contains(labels, l => l.Title is not null);
    }

    [Fact]
    public void A_long_name_between_free_ports_uses_their_room()
    {
        const string name = "Studio Wi-Fi";
        var between = Labels(Switch(null, name, null), "sw");
        NoneOverlap(between);
        Assert.Equal(name, between[1].Text);
        Assert.Null(between[1].Title);
        // beside another long name it gets only its share of the row
        var crowded = Labels(Switch("Maple Gateway", name, "Automation Hub"), "sw");
        NoneOverlap(crowded);
        Assert.EndsWith("…", crowded[1].Text);
    }

    /// <summary>A switch with <paramref name="rj45"/> ports "1"… and <paramref name="sfp"/> SFP ports after them, its port row in two rows.</summary>
    private static (DeviceNode Node, HomelabDiagram.Core.Layout.NodeLayout Layout) TwoRows(int rj45, int sfp, PortOrder? order)
    {
        var node = new DeviceNode
        {
            Id = "sw",
            Role = "switch",
            Name = "Switch",
            ShowPortRow = true,
            PortRows = 2,
            PortOrder = order,
            X = 0,
            Y = 0,
            Ports = [.. Enumerable.Range(1, rj45).Select(i => new Port { Id = $"p{i}", Label = $"{i}" }),
                .. Enumerable.Range(1, sfp).Select(i => new Port { Id = $"s{i}", Type = PortType.Sfp })],
        };
        var p = new Project { Meta = new Meta { Title = "Test" } }.Run(new AddNode { Node = node });
        return (node, NodeRenderer.Render(new RenderContext(p), p.Find("sw")!));
    }

    [Fact]
    public void Two_rows_put_odd_ports_on_top_and_even_ports_below_them()
    {
        var (_, l) = TwoRows(24, 2, null);
        Rect J(string id) => l.Ports[id].Jack!.Value;
        Assert.Equal(J("p1").X, J("p2").X);
        Assert.True(J("p2").Y > J("p1").Bottom);
        Assert.Equal(J("p1").Y, J("p3").Y);
        Assert.True(J("p3").X > J("p1").Right);
        // the SFP ports follow in their own column, after a gap
        Assert.Equal(J("s1").X, J("s2").X);
        Assert.True(J("s1").X > J("p24").Right + 10);
        Assert.Equal(J("p1").Y, J("s1").Y);
        // half as wide as one row of the same ports, and every jack inside the card
        var one = NodeRenderer.Render(new RenderContext(new Project()), TwoRows(24, 2, null).Node with { PortRows = null });
        Assert.True(l.Width < one.Width * 0.6 && l.Height > one.Height);
        Assert.All(l.Ports.Values, a => Assert.True(a.Jack!.Value.Right < l.Width && a.Jack.Value.Bottom < l.Height));
    }

    [Fact]
    public void Two_rows_along_the_rows_put_the_first_half_on_top()
    {
        var (_, l) = TwoRows(48, 0, PortOrder.Rows);
        Rect J(string id) => l.Ports[id].Jack!.Value;
        Assert.Equal(J("p1").Y, J("p24").Y);
        Assert.Equal(J("p25").Y, J("p48").Y);
        Assert.True(J("p25").Y > J("p1").Bottom);
        Assert.Equal(J("p1").X, J("p25").X);
        Assert.Equal(J("p24").X, J("p48").X);
        // an odd number of ports: the longer row is on top
        var (_, odd) = TwoRows(5, 0, PortOrder.Rows);
        Assert.Equal(3, odd.Ports.Values.Count(a => a.Jack!.Value.Y == odd.Ports["p1"].Jack!.Value.Y));
    }

    [Fact]
    public void Cables_to_two_jacks_above_each_other_meet_the_card_edge_side_by_side()
    {
        var (_, l) = TwoRows(8, 0, null);
        var xs = l.Ports.Values.Select(a => a.Top.X).OrderBy(x => x).ToList();
        for (var i = 1; i < xs.Count; i++) Assert.True(xs[i] - xs[i - 1] >= 14, $"{xs[i - 1]} and {xs[i]}");
        Assert.All(l.Ports.Values, a => Assert.True(a.Top.X > a.Jack!.Value.X && a.Top.X < a.Jack.Value.Right && a.Bottom.X == a.Top.X));
        // the names under the jacks of each row keep clear of each other
        var p = new Project { Meta = new Meta { Title = "Test" } }.Run(new AddNode { Node = TwoRows(8, 0, null).Node });
        Assert.Equal(8, Labels(p, "sw").Count);
    }

    [Fact]
    public void Port_rows_are_kept_in_the_file_and_checked()
    {
        var p = Switch(null, null).Run(new SetNodeProps { Id = "sw", Props = new() { ["portRows"] = 2, ["portOrder"] = "rows" } });
        var json = ProjectJson.Serialize(p);
        Assert.Contains("\"portRows\": 2", json);
        Assert.Contains("\"portOrder\": \"rows\"", json);
        var back = ProjectJson.Deserialize(json).Find<DeviceNode>("sw")!;
        Assert.Equal((2, PortOrder.Rows), (back.PortRows, back.PortOrder));
        Assert.DoesNotContain("portRows", ProjectJson.Serialize(Switch(null, null)));
        Assert.False(new SetNodeProps { Id = "sw", Props = new() { ["portRows"] = 3 } }.Apply(p).Ok);
    }
}
