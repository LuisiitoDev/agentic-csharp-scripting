// Deterministic defenses against prompt injection (ADR-0026). No model is involved, so none of this can be talked out of
// its job. Port of .github/forge/claude/guard.py. Four jobs:
//
//   CleanUntrusted   text a person wrote, before an agent reads it: no hidden HTML comments, no invisible or
//                    bidirectional control characters (the usual way to hide an instruction from the human reviewer)
//   FindSecrets      credentials in what an agent produced, before anything is published
//   NeutralizeResult what the engine posts as a comment: no image or HTML that fetches a URL when someone opens the
//                    page, and no @mention that notifies a stranger
//   RiskyFiles       files whose change deserves a human look whatever the plan said (dependencies, build, CI, runtime)
//
// Pure: text in, text out.

using System.Text.RegularExpressions;

static class Guard
{
    // Zero-width and bidirectional controls, the BOM, and the Unicode "tag" block (U+E0000-U+E007F, a surrogate pair
    // in UTF-16) that can spell hidden ASCII. Code points as in guard.py: U+200B-U+200F, U+202A-U+202E, U+2060-U+2064,
    // U+2066-U+2069, U+FEFF.
    static readonly Regex Invisible = new(
        "(?:[\\u200B-\\u200F\\u202A-\\u202E\\u2060-\\u2064\\u2066-\\u2069\\uFEFF]|\\uDB40[\\uDC00-\\uDC7F])",
        RegexOptions.CultureInvariant);

    // NonBacktracking: the backtracking engine rescans to the end of the text for every unclosed "<!--", which is
    // quadratic on agent-written text. The match results are the same (checked against the backtracking patterns).
    static readonly Regex HtmlComment = new("<!--.*?-->",
        RegexOptions.Singleline | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    static readonly (string Name, Regex Pattern)[] SecretPatterns =
    {
        ("an Anthropic key or token", new Regex("sk-ant-[A-Za-z0-9_-]{20,}", RegexOptions.CultureInvariant)),
        ("a GitHub token", new Regex(@"\bgh[pousr]_[A-Za-z0-9]{30,}", RegexOptions.CultureInvariant)),
        ("a GitHub token", new Regex(@"\bgithub_pat_[A-Za-z0-9_]{30,}", RegexOptions.CultureInvariant)),
        ("a private key", new Regex("-----BEGIN [A-Z ]*PRIVATE KEY-----", RegexOptions.CultureInvariant)),
        ("an AWS access key", new Regex(@"\bAKIA[0-9A-Z]{16}\b", RegexOptions.CultureInvariant)),
        ("a Slack token", new Regex("\\bxox[abprs]-[A-Za-z0-9-]{20,}", RegexOptions.CultureInvariant)),
    };

    // NonBacktracking for the same reason as HtmlComment: an unclosed "![" rescans to the end of the text.
    static readonly Regex Image = new(@"!\[([^\]]*)\]\([^)]*\)",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    static readonly Regex HtmlTag = new(
        @"</?" + PyCompat.Space + @"*(img|a|iframe|script|style|link|object|embed|svg|video|audio|source|form|input|meta|base)\b[^>]*>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // An @ that is not part of a word or code span, and that is followed by a letter or digit: the mention to break.
    static readonly Regex Mention = new(@"(?<![\w`])@(?=[A-Za-z0-9])", RegexOptions.CultureInvariant);

    static readonly Regex[] Risky =
    {
        new Regex(@"(^|/)(package(-lock)?\.json|yarn\.lock|pnpm-lock\.yaml|npm-shrinkwrap\.json|\.npmrc|\.yarnrc(\.yml)?)$"),
        new Regex(@"(^|/)(requirements[^/]*\.txt|Pipfile(\.lock)?|pyproject\.toml|poetry\.lock|setup\.py|setup\.cfg|tox\.ini)$"),
        new Regex(@"(^|/)(NuGet\.config|Directory\.(Build|Packages)\.(props|targets)|global\.json|packages\.lock\.json)$"),
        new Regex(@"\.(csproj|vbproj|fsproj|sln|props|targets)$"),
        new Regex(@"(^|/)(Dockerfile[^/]*|docker-compose[^/]*\.ya?ml|Makefile|makefile|Jenkinsfile|\.gitlab-ci\.yml|azure-pipelines\.ya?ml)$"),
        new Regex(@"(^|/)(go\.(mod|sum)|Cargo\.(toml|lock)|pom\.xml|build\.gradle(\.kts)?|Gemfile(\.lock)?|composer\.(json|lock))$"),
        new Regex(@"(^|/)(\.husky|\.githooks|\.devcontainer|\.vscode)/"),
        new Regex(@"(^|/)(CODEOWNERS|\.gitmodules|\.gitattributes)$"),
        new Regex(@"\.(sh|bash|ps1|bat|cmd)$"),
    };

    // Removes the HTML comments (the hidden text of a person's comment or of an agent's result).
    public static string StripHtmlComments(string text) => HtmlComment.Replace(text, "");

    public static string? CleanUntrusted(string? text)
    {
        if (text is null) return null;
        return Invisible.Replace(StripHtmlComments(text), "");
    }

    // clean_untrusted on every string of a JSON value. Keys are kept as they are, as the Python dict comprehension does.
    public static object? CleanTree(object? value)
    {
        switch (value)
        {
            case string s: return CleanUntrusted(s);
            case List<object?> items: return items.Select(CleanTree).ToList();
            case JObject obj:
                var copy = new JObject();
                foreach (var pair in obj.Items) copy.Set(pair.Key, CleanTree(pair.Value));
                return copy;
            default: return value;
        }
    }

    public static bool HasInvisible(string text) => !string.IsNullOrEmpty(text) && Invisible.IsMatch(text);

    // The kinds of secret found (never the value). `literals` are exact values the engine itself holds.
    public static List<string> FindSecrets(string text, IEnumerable<string>? literals = null)
    {
        List<string> found = [];
        foreach (var (name, pattern) in SecretPatterns)
        {
            if (!string.IsNullOrEmpty(text) && pattern.IsMatch(text) && !found.Contains(name)) found.Add(name);
        }
        foreach (var value in literals ?? [])
        {
            if (!string.IsNullOrEmpty(value) && PyCompat.CodePointLength(value) >= 8 && (text ?? "").Contains(value, StringComparison.Ordinal)
                && !found.Contains("a token the engine holds"))
            {
                found.Add("a token the engine holds");
            }
        }
        return found;
    }

    // What the engine posts. Images and fetching HTML are removed (the page would request the URL, with whatever the
    // agent put in it, as soon as anyone opens it), and @mentions are broken so the agent cannot notify people.
    public static string NeutralizeResult(string text)
    {
        text = Image.Replace(text, m => $"[image removed: {(m.Groups[1].Value.Length > 0 ? m.Groups[1].Value : "no description")}]");
        text = HtmlTag.Replace(text, "");
        return Mention.Replace(text, "@\u200B");
    }

    // The paths a human should look at twice: dependencies, build and CI definitions, hooks, scripts.
    public static List<string> RiskyFiles(IEnumerable<string> paths) =>
        paths.Where(p => !string.IsNullOrEmpty(p) && Risky.Any(r => r.IsMatch(p))).ToList();
}
