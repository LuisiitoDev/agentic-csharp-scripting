static class ChooseModelUseCase
{
    // Python: results is the file argv[1] when given (empty when it cannot be read); the rest from the environment. The
    // tier is written as `level`, and the catalog's model for it as `model`.
    public static int Execute(IList<string> args, IDictionary<string, string> env, IWorkspace workspace, IModelCatalog catalog)
    {
        var agent = EnvVars.Optional(env, "AGENT");
        var results = args.Count > 0 ? workspace.TryReadText(args[0]) : null;
        results ??= "";

        string level;
        try
        {
            var pinned = EnvVars.Optional(env, $"FORGE_MODEL_{agent.ToUpperInvariant()}");
            level = ModelRouter.Choose(agent, pinned, results, EnvVars.Optional(env, "PR"),
                EnvVars.Optional(env, "FORGE_SENSITIVE_PATHS"));
        }
        catch (ArgumentException e)
        {
            workspace.WriteOut($"::error::{e.Message}\n");
            return 1;
        }

        var lines = $"level={level}\nmodel={catalog.ModelIdFor(level)}\n";
        var output = EnvVars.Optional(env, "GITHUB_OUTPUT");
        if (output.Length > 0) workspace.AppendText(output, lines);
        workspace.WriteOut(lines);
        return 0;
    }
}
