using System.Globalization;

namespace ProfilerOs.Core.Tests;

/// <summary>
/// Детерминированная «русская» культура для проверки форматирования и разбора
/// чисел. Реальная ru-RU берётся, если ICU её знает; иначе собирается клон
/// Invariant с запятой — тест не зависит от установленных локалей.
/// </summary>
internal static class TestCulture
{
    public static CultureInfo CommaCulture()
    {
        try
        {
            var ru = CultureInfo.GetCultureInfo("ru-RU");
            if (ru.NumberFormat.NumberDecimalSeparator == ",")
                return ru;
        }
        catch (CultureNotFoundException)
        {
            // ниже соберём культуру вручную
        }

        var clone = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        clone.NumberFormat.NumberDecimalSeparator = ",";
        clone.NumberFormat.NumberGroupSeparator = " ";
        return clone;
    }

    public static IDisposable UseCommaCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CommaCulture();
        return new RestoreCulture(previous);
    }

    private sealed class RestoreCulture(CultureInfo previous) : IDisposable
    {
        public void Dispose() => CultureInfo.CurrentCulture = previous;
    }
}
