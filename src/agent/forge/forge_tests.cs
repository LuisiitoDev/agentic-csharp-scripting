#!/usr/bin/env -S dotnet --
#:include domain/**/*.cs
#:include application/**/*.cs
#:include infrastructure/**/*.cs
#:property PublishAot=false
#:package Octokit@14.0.0
#:property Nullable=enable
// Host: .NET 10 file-based app (SDK 10.0.300+). Run: dotnet run --file src/agent/forge/forge_tests.cs
//
// Checks the effort pin (FORGE_EFFORT_<ROLE>) and what choose_model writes for it. Prints one line per failed check
// and exits 1 when any fails.

var failures = new List<string>();

void Check(bool condition, string name)
{
    if (!condition) failures.Add(name);
}

bool Throws(Action action)
{
    try
    {
        action();
        return false;
    }
    catch (ArgumentException)
    {
        return true;
    }
}

// The pin itself.
Check(EffortPin.Choose("qa", "") == "", "pin: unset keeps the default");
Check(EffortPin.Choose("qa", " medium ") == "medium", "pin: surrounding spaces ignored");
foreach (var level in EffortPin.Levels) Check(EffortPin.Choose("planner", level) == level, $"pin: {level}");
Check(Throws(() => EffortPin.Choose("qa", "Medium")), "pin: case-sensitive");
Check(Throws(() => EffortPin.Choose("qa", "minimal")), "pin: unknown level");
Check(Throws(() => EffortPin.Choose("qa", "low\nmodel=x")), "pin: newline refused");

// choose_model's output: effort= on every run, empty unless pinned; a bad pin fails without echoing it.
string ChooseOutput(Dictionary<string, string> extra, out int code)
{
    var output = Path.GetTempFileName();
    var env = new Dictionary<string, string> { ["AGENT"] = "qa", ["GITHUB_OUTPUT"] = output };
    foreach (var pair in extra) env[pair.Key] = pair.Value;
    code = ChooseModelUseCase.Execute([], env, new FileWorkspace(), new ClaudeModelCatalog());
    var text = File.ReadAllText(output);
    File.Delete(output);
    return text;
}

var plain = ChooseOutput(new(), out var plainCode);
Check(plainCode == 0 && plain.Contains("model=") && plain.EndsWith("effort=\n"), "choose: no pin, empty effort");
var pinned = ChooseOutput(new() { ["FORGE_EFFORT_QA"] = "low" }, out var pinnedCode);
Check(pinnedCode == 0 && pinned.Contains("effort=low\n"), "choose: effort pinned");
var other = ChooseOutput(new() { ["FORGE_EFFORT_PLANNER"] = "low" }, out _);
Check(other.Contains("effort=\n"), "choose: another role's pin is ignored");
var bad = ChooseOutput(new() { ["FORGE_EFFORT_QA"] = "turbo" }, out var badCode);
Check(badCode == 1 && bad.Length == 0, "choose: bad pin fails and writes nothing");

foreach (var failure in failures) Console.WriteLine($"FAIL {failure}");
Console.WriteLine(failures.Count == 0 ? "all forge checks passed" : $"{failures.Count} check(s) failed");
return failures.Count == 0 ? 0 : 1;
