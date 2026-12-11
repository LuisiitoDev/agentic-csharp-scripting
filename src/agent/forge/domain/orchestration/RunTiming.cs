// Times and budgets of the wait for agent runs (ADR-0018, ADR-0028). Pure.

using System.Globalization;
using System.Text.RegularExpressions;

static class RunTiming
{
    public const string TimeFormat = "yyyy'-'MM'-'dd'T'HH':'mm':'ss'Z'";

    // The App token lives an hour. A wait handed off later than this would find the token expired.
    public const long MaxTokenBudget = 3300;

    static readonly Regex Digits = new(@"\A[0-9]+\z", RegexOptions.CultureInvariant);

    public static bool TryTime(string text, out DateTime time) =>
        DateTime.TryParseExact(text, TimeFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out time);

    public static string Format(DateTime time) => time.ToString(TimeFormat, CultureInfo.InvariantCulture);

    // FORGE_TOKEN_BUDGET in seconds. Empty or malformed means the default, and the value never exceeds the maximum.
    public static long TokenBudget(string raw)
    {
        raw = raw.Trim();
        if (!Digits.IsMatch(raw)) return MaxTokenBudget;
        return long.TryParse(raw, CultureInfo.InvariantCulture, out var seconds) ? Math.Min(seconds, MaxTokenBudget) : MaxTokenBudget;
    }
}
