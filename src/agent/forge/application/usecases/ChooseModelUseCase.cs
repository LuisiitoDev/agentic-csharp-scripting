using System;
using System.Collections.Generic;
using System.Linq;

static class ChooseModelUseCase
{
    // Python: results is the file argv[1] when given (empty when it cannot be read); the rest from the environment. The
    // tier is written as `level`, and the catalog's model for it as `model`.
    public static int Execute(IList<string> args, IDictionary<string, string> env, IWorkspace workspace, IModelCatalog catalog)
    {
        var agent = Env(env, "AGENT");
        var results = args.Count > 0 ? workspace.TryReadText(args[0]) : null;
        results ??= "";

        string level;
        try
        {
            level = ModelRouter.Choose(agent, results, Env(env, "PR"), env);
        }
        catch (ArgumentException e)
        {
            workspace.WriteOut($"::error::{e.Message}\n");
            return 1;
        }

        var lines = $"level={level}\nmodel={catalog.ModelIdFor(level)}\n";
        var output = Env(env, "GITHUB_OUTPUT");
        if (output.Length > 0) workspace.AppendText(output, lines);
        workspace.WriteOut(lines);
        return 0;
    }

    static string Env(IDictionary<string, string> env, string name) =>
        env.TryGetValue(name, out var value) ? value ?? "" : "";
}
