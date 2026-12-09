static class ChooseModelUseCase
{
    // Python: results is the file argv[1] when given (empty when it cannot be read); the rest from the environment. The
    // tier is written as `level`, and the catalog's model for it as `model`.
    public static int Execute(IList<string> args, IDictionary<string, string> env, IWorkspace workspace, IModelCatalog catalog)
    {
        var agent = EnvVars.Optional(env, "AGENT");
        var results = args.Count > 0 ? workspace.TryReadText(args[0]) : null;
        results ??= "";

        Tier tier;
        try
        {
            var pinned = EnvVars.Optional(env, $"FORGE_MODEL_{agent.ToUpperInvariant()}");
            var input = new RoutingInput(pinned, results, EnvVars.Optional(env, "PR"),
                EnvVars.Optional(env, "FORGE_SENSITIVE_PATHS"));
            tier = ModelRouter.Choose(agent, input);
        }
        catch (ArgumentException e)
        {
            workspace.WriteOut($"::error::{e.Message}\n");
            return 1;
        }

        string model;
        try
        {
            model = catalog.ModelIdFor(tier);
        }
        catch (Unsupported e)
        {
            workspace.WriteOut($"::error::{e.Message}\n");
            return 1;
        }

        var lines = $"level={ModelRouter.NameOf(tier)}\nmodel={model}\n";
        var output = EnvVars.Optional(env, "GITHUB_OUTPUT");
        if (output.Length > 0) workspace.AppendText(output, lines);
        workspace.WriteOut(lines);
        return 0;
    }
}
