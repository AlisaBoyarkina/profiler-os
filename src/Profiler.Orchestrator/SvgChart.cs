using System.Globalization;
using System.Security;
using System.Text;

namespace ProfilerOs.Orchestrator;

/// <summary>
/// Минимальный генератор SVG без внешних библиотек. Оркестратор получает
/// только числа из JSON, поэтому графики можно строить на Mac и Windows
/// одинаково.
/// </summary>
public static class SvgChart
{
    private const int Width = 920;
    private const int Height = 420;
    private const int Left = 80;
    private const int Right = 30;
    private const int Top = 55;
    private const int Bottom = 60;

    public static void Line(
        string path,
        string title,
        string yLabel,
        IReadOnlyList<(double X, double? Y)> points,
        string color)
    {
        var values = points.Where(p => p.Y.HasValue).ToList();
        var sb = new StringBuilder();
        sb.AppendLine($"""<svg xmlns="http://www.w3.org/2000/svg" width="{Width}" height="{Height}" viewBox="0 0 {Width} {Height}">""");
        sb.AppendLine("""<rect width="100%" height="100%" fill="#ffffff"/>""");
        sb.AppendLine($"""<text x="{Width / 2}" y="28" text-anchor="middle" font-family="Arial, sans-serif" font-size="18" font-weight="bold">{Escape(title)}</text>""");

        if (values.Count == 0)
        {
            sb.AppendLine($"""<text x="{Width / 2}" y="{Height / 2}" text-anchor="middle" font-family="Arial, sans-serif" font-size="16" fill="#888">Нет данных</text>""");
            sb.AppendLine("</svg>");
            File.WriteAllText(path, sb.ToString());
            return;
        }

        var minX = 0.0;
        var maxX = Math.Max(points.Count == 0 ? 1 : points.Max(p => p.X), 1);
        var maxY = NiceCeil(values.Max(p => p.Y!.Value));
        var plotW = Width - Left - Right;
        var plotH = Height - Top - Bottom;

        // Сетка и подписи оси Y.
        for (var i = 0; i <= 5; i++)
        {
            var value = maxY * i / 5.0;
            var y = Top + plotH - (value / maxY) * plotH;
            sb.AppendLine($"""<line x1="{Left}" y1="{y:F1}" x2="{Width - Right}" y2="{y:F1}" stroke="#e5e5e5" stroke-width="1"/>""");
            sb.AppendLine($"""<text x="{Left - 10}" y="{y + 4:F1}" text-anchor="end" font-family="Arial, sans-serif" font-size="12" fill="#333">{value:F1}</text>""");
        }

        // Ось X.
        for (var i = 0; i <= 5; i++)
        {
            var value = minX + (maxX - minX) * i / 5.0;
            var x = Left + (value - minX) / (maxX - minX) * plotW;
            sb.AppendLine($"""<line x1="{x:F1}" y1="{Top}" x2="{x:F1}" y2="{Top + plotH}" stroke="#f0f0f0" stroke-width="1"/>""");
            sb.AppendLine($"""<text x="{x:F1}" y="{Top + plotH + 22}" text-anchor="middle" font-family="Arial, sans-serif" font-size="12" fill="#333">{value:F1}</text>""");
        }

        // Оси.
        sb.AppendLine($"""<line x1="{Left}" y1="{Top}" x2="{Left}" y2="{Top + plotH}" stroke="#333" stroke-width="1.5"/>""");
        sb.AppendLine($"""<line x1="{Left}" y1="{Top + plotH}" x2="{Width - Right}" y2="{Top + plotH}" stroke="#333" stroke-width="1.5"/>""");

        // Линия.
        var polyline = new StringBuilder();
        foreach (var p in points)
        {
            if (!p.Y.HasValue) continue;
            var x = Left + (p.X - minX) / (maxX - minX) * plotW;
            var y = Top + plotH - (p.Y.Value / maxY) * plotH;
            polyline.Append($"{x:F1},{y:F1} ");
        }
        sb.AppendLine($"""<polyline points="{polyline.ToString().Trim()}" fill="none" stroke="{color}" stroke-width="2.5"/>""");

        // Точки — только если их немного, иначе график превращается в кашу.
        if (points.Count <= 80)
        {
            foreach (var p in points)
            {
                if (!p.Y.HasValue) continue;
                var x = Left + (p.X - minX) / (maxX - minX) * plotW;
                var y = Top + plotH - (p.Y.Value / maxY) * plotH;
                sb.AppendLine($"""<circle cx="{x:F1}" cy="{y:F1}" r="2.5" fill="{color}"/>""");
            }
        }

        sb.AppendLine($"""<text x="22" y="{Top + plotH / 2}" transform="rotate(-90 22 {Top + plotH / 2})" text-anchor="middle" font-family="Arial, sans-serif" font-size="13">{Escape(yLabel)}</text>""");
        sb.AppendLine($"""<text x="{Width / 2}" y="{Height - 15}" text-anchor="middle" font-family="Arial, sans-serif" font-size="13">Время, с</text>""");
        sb.AppendLine("</svg>");
        File.WriteAllText(path, sb.ToString());
    }

    public static void Bars(
        string path,
        string title,
        string valueLabel,
        IReadOnlyList<(string Label, double Value)> bars,
        string color)
    {
        const int width = 920;
        const int height = 420;
        const int left = 250;
        const int right = 40;
        const int top = 55;
        const int bottom = 30;
        const int gap = 8;

        var sb = new StringBuilder();
        sb.AppendLine($"""<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" viewBox="0 0 {width} {height}">""");
        sb.AppendLine("""<rect width="100%" height="100%" fill="#ffffff"/>""");
        sb.AppendLine($"""<text x="{width / 2}" y="28" text-anchor="middle" font-family="Arial, sans-serif" font-size="18" font-weight="bold">{Escape(title)}</text>""");

        if (bars.Count == 0)
        {
            sb.AppendLine($"""<text x="{width / 2}" y="{height / 2}" text-anchor="middle" font-family="Arial, sans-serif" font-size="16" fill="#888">Нет данных</text>""");
            sb.AppendLine("</svg>");
            File.WriteAllText(path, sb.ToString());
            return;
        }

        var max = Math.Max(bars.Max(b => b.Value), 1);
        var plotH = height - top - bottom;
        var barH = Math.Max(8, (plotH - gap * (bars.Count - 1)) / bars.Count);

        for (var i = 0; i < bars.Count; i++)
        {
            var bar = bars[i];
            var y = top + i * (barH + gap);
            var w = bar.Value / max * (width - left - right);
            sb.AppendLine($"""<text x="{left - 10}" y="{y + barH * 0.7:F1}" text-anchor="end" font-family="Arial, sans-serif" font-size="12">{Escape(bar.Label)}</text>""");
            sb.AppendLine($"""<rect x="{left}" y="{y:F1}" width="{w:F1}" height="{barH:F1}" fill="{color}"/>""");
            sb.AppendLine($"""<text x="{left + w + 6:F1}" y="{y + barH * 0.7:F1}" font-family="Arial, sans-serif" font-size="12">{bar.Value:F2}</text>""");
        }

        sb.AppendLine($"""<text x="22" y="{top + plotH / 2}" transform="rotate(-90 22 {top + plotH / 2})" text-anchor="middle" font-family="Arial, sans-serif" font-size="13">{Escape(valueLabel)}</text>""");
        sb.AppendLine("</svg>");
        File.WriteAllText(path, sb.ToString());
    }

    private static double NiceCeil(double value)
    {
        if (!double.IsFinite(value) || value <= 0) return 1;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(value)));
        var normalized = value / magnitude;
        var nice = normalized <= 1 ? 1 : normalized <= 2 ? 2 : normalized <= 5 ? 5 : 10;
        return nice * magnitude;
    }

    private static string Escape(string value) => SecurityElement.Escape(value) ?? string.Empty;
}
