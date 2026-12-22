// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace NCWE.Core;

// The game's walls, floors and ceilings that rooms can be drawn with, by look: a style is one look in all
// the sizes it comes in. The sizes are measured on the meshes (Data/build-pieces.tsv), not read from the
// names, which are often wrong. Lengths in metres.
public static class BuildCatalog
{
    public enum Kind { Wall, Floor, Ceiling }

    // Width: how thick a wall is, how deep a tile. Height: from the foot of a wall to its top; 0 for tiles.
    public sealed record Piece(Kind Kind, string Path, float Length, float Width, float Height);

    public sealed record Style(Kind Kind, string Key, string Name, ImmutableArray<Piece> Pieces, bool Outside, bool Windows)
    {
        public IReadOnlyList<float> Lengths => [.. Pieces.Select(p => p.Length).Distinct().Order()];
        public IReadOnlyList<float> Heights => [.. Pieces.Select(p => MathF.Round(p.Height, 1)).Distinct().Order()];
        // The piece that shows the style: three metres long when there is one, of a room's height.
        public Piece Shown => Pieces.OrderBy(p => MathF.Abs(p.Length - 3) + MathF.Abs(p.Width - (Kind == Kind.Wall ? p.Width : 3)) + (Kind == Kind.Wall ? MathF.Abs(p.Height - 4) : 0)).First();
    }

    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.Compiled;
    public static readonly Regex WallName = new(@"^(?<kit>.*?)_?wall(?<rest>_.*)?$", Loose);
    public static readonly Regex HeightToken = new(@"_h(\d+)(?=_|$)", Loose);
    public static readonly Regex LengthToken = new(@"_l(\d+)(?=_|$)", Loose);
    private static readonly Regex WidthToken = new(@"_w(\d+)(?=_|$)", Loose);
    // Not a straight run of wall: turned pieces, corners, trims, what hangs on walls.
    public static readonly Regex NotRun = new(@"corner|_a\d+(_|$)|_c\d+(_|$)|floor|ceiling|light|pipe|cable|trim|skirting|ledge|lamp|decal|wallpaper|shelf|_dmg", Loose);
    // Walls and tiles, but not what a whole room is made of.
    private static readonly Regex Special = new(@"door|stairs|addon|protector|deco|duct|pillar|frame|hatch|beam|vent|fountain|slope|transition|ending|entrance|gate|_left|_right|_side|_end(_|$)", Loose);
    private static readonly Regex NotTile = new(@"corner|wall|light|pipe|cable|trim|lamp|decal|stair|_a\d\d|_c\d", Loose);

    // A mesh (its box in game axes) as a piece rooms can be drawn with, or null.
    public static Piece? Measure(string path, Vector3 min, Vector3 max)
    {
        string name = NameOnly(path); var size = max - min;
        if (LengthToken.Match(name) is not { Success: true } token || Special.IsMatch(name)) return null;
        float length = int.Parse(token.Groups[1].Value, CultureInfo.InvariantCulture) / 100f;
        if (length <= 0) return null;
        if (WallName.IsMatch(name) && !NotRun.IsMatch(name))
        {
            if (MathF.Abs(size.X - length) > .15f || size.Y > .8f || max.Z < 1.8f || MathF.Abs(min.Z) > .3f || !Starts(min.X, length)) return null;
            return new(Kind.Wall, path, length, size.Y, max.Z);
        }
        bool ceiling = name.Contains("ceiling", StringComparison.OrdinalIgnoreCase);
        if (!ceiling && !name.Contains("floor", StringComparison.OrdinalIgnoreCase) || NotTile.IsMatch(name)) return null;
        float width = WidthToken.Match(name) is { Success: true } w ? int.Parse(w.Groups[1].Value, CultureInfo.InvariantCulture) / 100f : length;
        // Whole metres, flat, and lying where a tile of the game lies: a floor under its origin, a ceiling over it.
        if (length % 1 != 0 || width % 1 != 0 || width <= 0 || MathF.Abs(size.X - length) > .1f || MathF.Abs(size.Y - width) > .1f || size.Z > .35f) return null;
        if (!Starts(min.X, length) || !Starts(min.Y, width) || (ceiling ? min.Z is < -.1f or > .1f : max.Z is < -.05f or > .12f)) return null;
        return new(ceiling ? Kind.Ceiling : Kind.Floor, path, length, width, 0);
    }

    private static bool Starts(float min, float length) => MathF.Min(MathF.Abs(min), MathF.Min(MathF.Abs(min + length), MathF.Abs(min + length / 2))) < .12f;

    // Pieces of one look, whatever their size, in one folder.
    public static IReadOnlyList<Style> Group(IEnumerable<Piece> pieces)
    {
        var styles = new List<Style>();
        foreach (var set in pieces.GroupBy(p => (p.Kind, Key: KeyOf(p.Path)), p => p))
        {
            // A room of any size needs a small tile (RoomPlan.Fill); walls of three metres and less.
            var all = set.OrderBy(p => p.Length).ThenBy(p => p.Width).ThenBy(p => p.Height).ThenBy(p => p.Path, StringComparer.Ordinal).ToImmutableArray();
            if (set.Key.Kind == Kind.Wall ? all[0].Length > 3 : all.Min(p => p.Length * p.Width) > RoomPlan.LargestCut) continue;
            string path = all[0].Path, name = NameOnly(path);
            bool inside = path.Contains(@"\int\", StringComparison.OrdinalIgnoreCase) || path.Contains("interior", StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(name, @"(^|_)int_|drywall|room", RegexOptions.IgnoreCase);
            styles.Add(new(set.Key.Kind, set.Key.Key, Title(name), all, !inside, name.Contains("window", StringComparison.OrdinalIgnoreCase)));
        }
        // Two looks whose names read the same are told apart by a number.
        foreach (var same in styles.GroupBy(s => (s.Kind, s.Name.ToLowerInvariant())).Where(g => g.Count() > 1).ToArray())
            foreach (var (style, i) in same.OrderBy(s => s.Key, StringComparer.Ordinal).Select((s, i) => (s, i)).Skip(1)) styles[styles.IndexOf(style)] = style with { Name = $"{style.Name} {i + 1}" };
        // Those that come in most sizes first: they fit most rooms.
        return [.. styles.OrderBy(s => s.Kind).ThenByDescending(s => Math.Min(s.Lengths.Count, 4)).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Key, StringComparer.Ordinal)];
    }

    public static string KeyOf(string path) => WidthToken.Replace(HeightToken.Replace(LengthToken.Replace(path[..^Path.GetExtension(path).Length], "_l#"), "_h#"), "").ToLowerInvariant();

    private static readonly Dictionary<string, string> Fashions = new(StringComparer.OrdinalIgnoreCase) { ["ent"] = "Entropism", ["kts"] = "Kitsch", ["nkt"] = "Neokitsch", ["mlt"] = "Neomilitarism" };
    // The game's shorthand.
    private static readonly Dictionary<string, string> Words = new(StringComparer.OrdinalIgnoreCase)
    {
        ["jp"] = "Japanese", ["jpn"] = "Japanese",
        ["gf"] = "ground", ["mf"] = "middle", ["tf"] = "top", ["uf"] = "upper", ["int"] = "", ["ext"] = "", ["wall"] = "", ["floor"] = "", ["ceiling"] = "", ["dst"] = "", ["base"] = "",
        ["bls"] = "Badlands", ["wat"] = "Watson", ["wbr"] = "Westbrook", ["std"] = "Santo Domingo", ["pac"] = "Pacifica", ["hey"] = "Heywood", ["cct"] = "City Center", ["mb"] = "megabuilding", ["ind"] = "industrial"
    };

    // `int_ent_industrial_a_wall_gf_h400_l300_a` reads "Industrial A ground A (Entropism)".
    public static string Title(string name)
    {
        name = WidthToken.Replace(HeightToken.Replace(LengthToken.Replace(name, ""), ""), "");
        var parts = name.Split('_', StringSplitOptions.RemoveEmptyEntries); string? fashion = parts.Select(Fashions.GetValueOrDefault).FirstOrDefault(f => f is not null);
        var words = parts.Where(w => !Fashions.ContainsKey(w)).Select(w => Words.TryGetValue(w, out var known) ? known : w.Length <= 2 ? w.ToUpperInvariant() : w).Where(w => w.Length > 0);
        string title = string.Join(' ', words);
        return title.Length == 0 ? name : char.ToUpperInvariant(title[0]) + title[1..] + (fashion is null ? "" : $" ({fashion})");
    }

    private static string NameOnly(string path)
    {
        int slash = path.LastIndexOf('\\'), dot = path.LastIndexOf('.');
        return dot > slash ? path[(slash + 1)..dot] : path[(slash + 1)..];
    }

    // --- The game's -----------------------------------------------------------------------------------

    private static readonly Lazy<(IReadOnlyList<Style> Styles, Dictionary<string, (Style Style, Piece Piece)> ByPath)> s_game = new(() =>
    {
        using var stream = typeof(BuildCatalog).Assembly.GetManifestResourceStream("NCWE.Core.Data.build-pieces.tsv") ?? throw new InvalidOperationException("The table of building pieces is missing.");
        using var reader = new StreamReader(stream);
        var pieces = new List<Piece>();
        while (reader.ReadLine() is { } line) if (Read(line) is { } piece) pieces.Add(piece);
        var styles = Group(pieces); var byPath = new Dictionary<string, (Style, Piece)>(StringComparer.OrdinalIgnoreCase);
        foreach (var style in styles) foreach (var piece in style.Pieces) byPath[piece.Path] = (style, piece);
        return (styles, byPath);
    });

    public static IReadOnlyList<Style> Styles => s_game.Value.Styles;
    public static (Style Style, Piece Piece)? Of(string path) => s_game.Value.ByPath.TryGetValue(path, out var found) ? found : null;

    public static string Write(Piece p) => string.Create(CultureInfo.InvariantCulture, $"{p.Kind}\t{p.Path}\t{p.Length:0.##}\t{p.Width:0.##}\t{p.Height:0.##}");
    public static Piece? Read(string line)
    {
        var cells = line.Split('\t');
        return cells.Length != 5 || !Enum.TryParse<Kind>(cells[0], out var kind) ? null
            : new(kind, cells[1], float.Parse(cells[2], CultureInfo.InvariantCulture), float.Parse(cells[3], CultureInfo.InvariantCulture), float.Parse(cells[4], CultureInfo.InvariantCulture));
    }
}
