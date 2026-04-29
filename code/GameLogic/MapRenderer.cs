using System.Linq;
using System.Text;

namespace SlackStrategyGame.GameLogic;

public static class MapRenderer
{
    public static string RenderMap(Map map)
    {
        var provinces = map.AllProvinces.ToList();
        int maxRow = provinces.Max(p => p.GridRow);
        int maxCol = provinces.Max(p => p.GridCol);

        var grid = new string[maxRow + 1, maxCol + 1];
        for (int r = 0; r <= maxRow; r++)
            for (int c = 0; c <= maxCol; c++)
                grid[r, c] = "    ";

        foreach (var p in provinces)
        {
            var owner = p.OwnerFactionId;
            var cell = (owner != null ? "*" : " ") + p.Abbrev;
            grid[p.GridRow, p.GridCol] = cell.PadRight(4);
        }

        var sb = new StringBuilder();
        sb.AppendLine("```");
        sb.Append("     ");
        for (int c = 0; c <= maxCol; c++) sb.Append($"  {c} ");
        sb.AppendLine();

        for (int r = 0; r <= maxRow; r++)
        {
            sb.Append($" {r}  ");
            for (int c = 0; c <= maxCol; c++) sb.Append(grid[r, c]);
            sb.AppendLine();
        }
        sb.AppendLine("```");
        sb.AppendLine();

        foreach (var p in provinces.OrderBy(p => p.Name))
        {
            var owner = p.OwnerFactionId ?? "neutral";
            sb.AppendLine($"{p.Abbrev} = {p.Name} ({p.Terrain}) — {owner}");
        }

        return sb.ToString();
    }

    public static string RenderProvince(Province province)
    {
        var sb = new StringBuilder();
        var owner = province.OwnerFactionId ?? "neutral";
        sb.AppendLine($"*{province.Name}* ({province.Terrain}) — {owner}");
        sb.AppendLine();
        sb.AppendLine("Tuatha:");
        foreach (var tuath in province.Tuatha)
        {
            var tuathOwner = tuath.OwnerFactionId ?? "neutral";
            sb.AppendLine($"• {tuath.Name} — {tuath.TrichaCeata.Count} TC — {tuathOwner}");
        }
        return sb.ToString();
    }

    public static string RenderTuath(Tuath tuath)
    {
        var sb = new StringBuilder();
        var owner = tuath.OwnerFactionId ?? "neutral";
        sb.AppendLine($"*{tuath.Name}* ({tuath.Province.Name}, {tuath.Province.Terrain}) — {owner}");
        sb.AppendLine();
        sb.AppendLine("Tricha Ceata:");
        foreach (var tc in tuath.TrichaCeata)
        {
            var tcOwner = tc.OwnedByFactionId ?? "neutral";
            sb.AppendLine($"• {tc.Name} ({tc.Terrain}) — {tcOwner}");
        }
        return sb.ToString();
    }
}
