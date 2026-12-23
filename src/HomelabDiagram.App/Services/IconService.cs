using HomelabDiagram.Core.Commands;
using HomelabDiagram.Core.Model;
using HomelabDiagram.Core.Rendering;

namespace HomelabDiagram.App.Services;

/// <summary>
/// Icons: the built-in ones and the user's own images. An image is read from the file once and stored in the project,
/// so saved files and exports are complete. Nothing is downloaded. Also drives the icon picker dialog.
/// </summary>
public sealed class IconService(EditorState state, JsBridge js)
{
    /// <summary>The start of every name the user's own images get, so one never takes a built-in icon's name.</summary>
    public const string CustomPrefix = "custom-";

    private TaskCompletionSource<string?>? _pick;

    public bool PickerOpen => _pick is not null;
    public event Action? PickerChanged;

    /// <summary>Open the picker; completes with the chosen icon name (already stored in the project) or null.</summary>
    public Task<string?> PickAsync()
    {
        _pick?.TrySetResult(null);
        _pick = new TaskCompletionSource<string?>();
        PickerChanged?.Invoke();
        return _pick.Task;
    }

    public void ClosePicker(string? result)
    {
        var p = _pick;
        _pick = null;
        PickerChanged?.Invoke();
        p?.TrySetResult(result);
    }

    public static bool IsCustom(string name) => name.StartsWith(CustomPrefix, StringComparison.Ordinal);

    /// <summary>
    /// Let the user pick an image file and store it in the project as a new icon (<c>custom-</c> + the file name).
    /// Returns its name, or an error code ("not-image", "too-big", or the command's message); both null when cancelled.
    /// </summary>
    public async Task<(string? Name, string? Error)> UploadAsync()
    {
        var file = await js.Invoke<PickedIcon?>("pickIconFile");
        if (file is null) return (null, null);
        if (file.Error is not null || file.Svg is null) return (null, file.Error ?? "not-image");
        var stem = Ids.Slug(Path.GetFileNameWithoutExtension(file.Name ?? ""));
        var name = Ids.Unique(CustomPrefix + (stem == "item" ? "icon" : stem), n => IconStore.Exists(state.Project, n));
        var r = state.Dispatch(new AddIcon { Name = name, Svg = file.Svg });
        return r.Ok ? (name, null) : (null, r.Error);
    }

    private sealed record PickedIcon(string? Name, string? Svg, string? Error);

    /// <summary>How many cards use the icon (on the card, a hardware tile, a service or a row).</summary>
    public static int UsesOf(Project p, string name) => p.Nodes.Count(n => n switch
    {
        DeviceNode d => d.Icons.Contains(name) || d.Hardware.Any(h => h.Icon == name) || d.Services.Any(s => s.Icon == name),
        ItemNode i => i.Icons.Contains(name) || i.Rows.Any(r => r.Icon == name),
        _ => false,
    });

    /// <summary>Every icon name the project uses.</summary>
    public static IEnumerable<string> Used(Project p) => p.Nodes.SelectMany(n => n switch
    {
        DeviceNode d => d.Icons.Concat(d.Hardware.Select(h => h.Icon)).Concat(d.Services.Select(s => s.Icon)),
        ItemNode i => i.Icons.Concat(i.Rows.Select(r => r.Icon)),
        _ => [],
    }).OfType<string>().Distinct();
}
