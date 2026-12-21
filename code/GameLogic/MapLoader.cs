using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SlackStrategyGame.GameLogic;

// Builds the Map from a JSON map file (default: Maps/ireland.json next to the app).
// See Maps/README.md for the file format. Every problem found in the file is reported at once,
// so a broken map stops the bot at startup instead of misbehaving mid-game.
public static class MapLoader
{
    public const string DefaultMapFile = "Maps/ireland.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static Map Load(string? path = null)
    {
        path ??= DefaultMapFile;
        if (!Path.IsPathRooted(path))
            path = Path.Combine(AppContext.BaseDirectory, path);
        if (!File.Exists(path))
            throw new MapValidationException($"Map file not found: {path}", []);

        MapFile? file;
        try { file = JsonSerializer.Deserialize<MapFile>(File.ReadAllText(path), JsonOptions); }
        catch (JsonException ex) { throw new MapValidationException($"Map file {path} is not valid JSON: {ex.Message}", []); }
        if (file == null) throw new MapValidationException($"Map file {path} is empty.", []);

        return Build(file, Path.GetFileName(path));
    }

    public static Map LoadFromJson(string json, string sourceName = "map")
    {
        var file = JsonSerializer.Deserialize<MapFile>(json, JsonOptions)
                   ?? throw new MapValidationException($"{sourceName} is empty.", []);
        return Build(file, sourceName);
    }

    private static Map Build(MapFile file, string sourceName)
    {
        var errors = new List<string>();
        var map = new Map(file.Name ?? "Unnamed map");
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // name -> what it is
        var cells = new HashSet<(int, int)>();
        var abbrevs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var linkDays = file.LinkDays ?? 1.0;

        bool Claim(string? name, string kind)
        {
            if (string.IsNullOrWhiteSpace(name)) { errors.Add($"A {kind} has no name."); return false; }
            if (names.TryGetValue(name, out var other)) { errors.Add($"'{name}' is used twice ({other} and {kind})."); return false; }
            names[name] = kind;
            return true;
        }

        void Link(Region a, Region b, double days, string where)
        {
            if (a == b) { errors.Add($"{where}: '{a.Name}' is linked to itself."); return; }
            if (days <= 0) { errors.Add($"{where}: '{a.Name}' to '{b.Name}' must take more than 0 days."); return; }
            a.AddNeighbor(b, days);
            b.AddNeighbor(a, days);
        }

        foreach (var p in file.Provinces ?? [])
        {
            if (!Claim(p.Name, "province")) continue;
            if (string.IsNullOrWhiteSpace(p.Abbrev) || p.Abbrev.Length > 3)
                errors.Add($"Province '{p.Name}' needs an abbreviation of 1 to 3 letters.");
            else if (!abbrevs.Add(p.Abbrev))
                errors.Add($"Abbreviation '{p.Abbrev}' is used by two provinces.");
            if (p.Row < 0 || p.Col < 0) errors.Add($"Province '{p.Name}' has a negative grid position.");
            else if (!cells.Add((p.Row, p.Col))) errors.Add($"Province '{p.Name}' shares grid cell {p.Row},{p.Col} with another province.");

            var province = new Province(p.Name!, (p.Abbrev ?? "?").ToUpperInvariant(), p.Row, p.Col, p.Terrain ?? TerrainType.Plain);
            map.AddProvince(province);

            if (p.Tuatha is not { Count: > 0 }) errors.Add($"Province '{p.Name}' has no tuatha.");
            foreach (var t in p.Tuatha ?? [])
            {
                if (!Claim(t.Name, "tuath")) continue;
                var tuath = new Tuath(t.Name!, province);
                map.AddTuath(tuath);
                var terrain = t.Terrain ?? province.Terrain;
                var where = $"Tuath '{t.Name}'";

                if (t.Layout != null)
                {
                    if (file.Layouts == null || !file.Layouts.TryGetValue(t.Layout, out var layout))
                    {
                        errors.Add($"{where} uses layout '{t.Layout}', which isn't defined under \"layouts\".");
                        continue;
                    }
                    var bySuffix = new Dictionary<string, Region>(StringComparer.OrdinalIgnoreCase);
                    foreach (var suffix in layout.Cells ?? [])
                    {
                        var name = $"{t.Name} {suffix}";
                        if (!Claim(name, "tricha cét")) continue;
                        bySuffix[suffix] = AddTC(map, tuath, name, terrain);
                    }
                    foreach (var link in layout.Links ?? [])
                    {
                        if (link.Count < 2 || !bySuffix.TryGetValue(link[0], out var a) || !bySuffix.TryGetValue(link[1], out var b))
                        {
                            errors.Add($"Layout '{t.Layout}' has a link [{string.Join(", ", link)}] that doesn't name two of its cells.");
                            continue;
                        }
                        Link(a, b, linkDays, where);
                    }
                }
                else
                {
                    foreach (var tc in t.TrichaCeata ?? [])
                        if (Claim(tc.Name, "tricha cét"))
                            AddTC(map, tuath, tc.Name!, tc.Terrain ?? terrain);
                    foreach (var link in t.Links ?? [])
                    {
                        var a = map.GetRegion(link.From ?? "");
                        var b = map.GetRegion(link.To ?? "");
                        if (a == null || b == null || a.ParentTuath != tuath || b.ParentTuath != tuath)
                        {
                            errors.Add($"{where} has a link '{link.From}' to '{link.To}' that doesn't name two of its own tricha cét.");
                            continue;
                        }
                        Link(a, b, link.Days ?? linkDays, where);
                    }
                }

                if (tuath.TrichaCeata.Count == 0) errors.Add($"{where} has no tricha cét (give it a \"layout\" or \"trichaCeata\").");
            }
        }

        foreach (var border in file.Borders ?? [])
        {
            var a = map.GetRegion(border.From ?? "");
            var b = map.GetRegion(border.To ?? "");
            if (a == null) errors.Add($"Border from '{border.From}': no tricha cét has that name.");
            if (b == null) errors.Add($"Border to '{border.To}': no tricha cét has that name.");
            if (a == null || b == null) continue;
            Link(a, b, border.Days ?? linkDays, "Border");
        }

        if (!map.AllRegions.Any()) errors.Add("The map has no tricha cét.");
        else
        {
            var unreachable = map.UnreachableFrom(map.AllRegions.First()).Select(r => r.Name).ToList();
            if (unreachable.Count > 0)
                errors.Add($"Not every place can be reached. Cut off from the rest: {string.Join(", ", unreachable.Take(10))}" +
                           (unreachable.Count > 10 ? $" and {unreachable.Count - 10} more." : "."));
        }

        if (errors.Count > 0)
            throw new MapValidationException(
                $"{sourceName} has {errors.Count} problem(s):\n- " + string.Join("\n- ", errors), errors);

        return map;
    }

    private static Region AddTC(Map map, Tuath tuath, string name, TerrainType terrain)
    {
        var tc = new Region(name, terrain, tuath);
        tuath.TrichaCeata.Add(tc);
        map.AddRegion(tc);
        return tc;
    }

    // ── File format ──────────────────────────────────────────────────────

    private sealed class MapFile
    {
        public string? Name { get; set; }
        public double? LinkDays { get; set; }
        public Dictionary<string, LayoutDef>? Layouts { get; set; }
        public List<ProvinceDef>? Provinces { get; set; }
        public List<LinkDef>? Borders { get; set; }
    }

    private sealed class LayoutDef
    {
        public List<string>? Cells { get; set; }
        public List<List<string>>? Links { get; set; }
    }

    private sealed class ProvinceDef
    {
        public string? Name { get; set; }
        public string? Abbrev { get; set; }
        public int Row { get; set; }
        public int Col { get; set; }
        public TerrainType? Terrain { get; set; }
        public List<TuathDef>? Tuatha { get; set; }
    }

    private sealed class TuathDef
    {
        public string? Name { get; set; }
        public TerrainType? Terrain { get; set; }
        public string? Layout { get; set; }
        public List<TCDef>? TrichaCeata { get; set; }
        public List<LinkDef>? Links { get; set; }
    }

    private sealed class TCDef
    {
        public string? Name { get; set; }
        public TerrainType? Terrain { get; set; }
    }

    private sealed class LinkDef
    {
        public string? From { get; set; }
        public string? To { get; set; }
        public double? Days { get; set; }
    }
}

public class MapValidationException(string message, IReadOnlyList<string> problems) : Exception(message)
{
    public IReadOnlyList<string> Problems { get; } = problems;
}
