using System.Text.RegularExpressions;

// The shapes of the inputs a use case takes from the environment: a repository (owner/name) and a number.
static class InputRules
{
    static readonly Regex Repository = new(@"\A[A-Za-z0-9._-]+/[A-Za-z0-9._-]+\z", RegexOptions.CultureInvariant);
    static readonly Regex Digits = new(@"\A[0-9]+\z", RegexOptions.CultureInvariant);

    public static bool IsRepository(string value) => Repository.IsMatch(value);

    public static bool IsNumber(string value) => Digits.IsMatch(value);
}
