using System.Collections.Immutable;
using HomelabDiagram.Core.Commands;
using HomelabDiagram.Core.Model;

namespace HomelabDiagram.Core.Templates;

/// <summary>New link and port types, and those of a template file (or another project) added to a project.</summary>
public static class TypeImport
{
    /// <summary>A new link type called <paramref name="name"/>, with a key made from the name that the project doesn't use yet.</summary>
    public static LinkType NewLinkType(Project p, string name) =>
        new() { Id = Ids.Unique(name, id => p.FindLinkType(id) is not null), Name = name };

    /// <summary>A key made from <paramref name="name"/> that no port type of the project has yet.</summary>
    public static string NewPortTypeId(Project p, string name) => Ids.Unique(name, id => p.FindPortType(id) is not null);

    /// <param name="Command">One undo step that adds the new ones; null when there is nothing to add.</param>
    /// <param name="LinkTypes">How many link types are added.</param>
    /// <param name="PortTypes">How many port types are added.</param>
    /// <param name="Same">How many the project has already, with the same name and look.</param>
    /// <param name="Kept">Names of those the project has under the same name with another look: the project's own stay.</param>
    /// <param name="Renamed">Names of those added under another key, because the project uses theirs for one of another name.</param>
    public sealed record Result(Command? Command, int LinkTypes, int PortTypes, int Same, ImmutableList<string> Kept, ImmutableList<string> Renamed)
    {
        public int Added => LinkTypes + PortTypes;
    }

    /// <summary>
    /// The link and port types of a template file, added to the project in one undo step. One the project has already (the same
    /// name and look, under any key) is left out; one with the name of a different one of the project is left out too, so the
    /// project's own stays and no two have one name; one whose key the project uses for another name gets a key of its own. A port
    /// type's link names the file's link type by its key: it is changed to the key that link type has in the project.
    /// </summary>
    public static Result Into(Project p, IEnumerable<LinkType> linkTypes, IEnumerable<CustomPortType>? portTypes = null)
    {
        var commands = new List<Command>();
        var kept = ImmutableList.CreateBuilder<string>();
        var renamed = ImmutableList.CreateBuilder<string>();
        var same = 0;

        // the file's key of each link type → its key in the project
        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        var links = Merge(linkTypes, p.LinkTypes, t => t.Id, t => t.Name, (t, id) => t with { Id = id }, keys, ref same, kept, renamed);
        commands.AddRange(links.Select(t => new AddLinkType { LinkType = t }));

        var given = (portTypes ?? []).Select(t => t.Link is { } l && keys.TryGetValue(l, out var here) ? t with { Link = here } : t);
        var ports = Merge(given, p.PortTypes, t => t.Id, t => t.Name, (t, id) => t with { Id = id }, [], ref same, kept, renamed);
        commands.AddRange(ports.Select(t => new AddPortType { PortType = t }));

        var command = commands.Count == 0 ? null : new Batch { Commands = [.. commands], Name = "Import types" };
        return new(command, links.Count, ports.Count, same, kept.ToImmutable(), renamed.ToImmutable());
    }

    /// <summary>Those of <paramref name="given"/> to add to <paramref name="have"/>, with their keys; <paramref name="keys"/>
    /// gets the key each given one has in the project (its own, the one it matched, or its new one).</summary>
    private static List<T> Merge<T>(IEnumerable<T> given, IReadOnlyList<T> have, Func<T, string> id, Func<T, string> name,
        Func<T, string, T> withId, Dictionary<string, string> keys, ref int same, ImmutableList<string>.Builder kept,
        ImmutableList<string>.Builder renamed) where T : class
    {
        var taken = have.Select(id).ToHashSet(StringComparer.Ordinal);
        var all = have.ToList();
        var added = new List<T>();
        foreach (var t in given)
        {
            if (all.FirstOrDefault(h => withId(h, id(t)).Equals(t)) is { } twin)
            {
                same++;
                keys[id(t)] = id(twin);
                continue;
            }
            if (all.FirstOrDefault(h => name(h).Equals(name(t), StringComparison.CurrentCultureIgnoreCase)) is { } namesake)
            {
                kept.Add(name(t));
                keys[id(t)] = id(namesake);
                continue;
            }
            var key = taken.Contains(id(t)) ? Ids.Unique(id(t), taken.Contains) : id(t);
            if (key != id(t)) renamed.Add(name(t));
            var add = withId(t, key);
            keys[id(t)] = key;
            taken.Add(key);
            all.Add(add);
            added.Add(add);
        }
        return added;
    }
}
