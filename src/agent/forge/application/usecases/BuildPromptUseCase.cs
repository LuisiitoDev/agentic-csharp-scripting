static class BuildPromptUseCase
{
    // Usage: build_prompt <planner|developer|qa>. Prints the prompt to stdout.
    public static int Execute(IList<string> args, IDictionary<string, string> env, IWorkspace workspace)
    {
        var agents = string.Join("|", Roles.All);
        if (args.Count != 1 || !Roles.Headings.ContainsKey(args[0]))
        {
            workspace.WriteError($"usage: build_prompt.py <{agents}>\n");
            return 1;
        }
        var agent = args[0];
        try
        {
            var root = env.TryGetValue("ENGINE_DIR", out var engineDir) ? engineDir : "engine";
            string issue = EnvVars.Required(env, "ISSUE"), target = EnvVars.Required(env, "TARGET"), thread = EnvVars.Required(env, "THREAD");
            var pr = EnvVars.Optional(env, "PR");
            var reference = EnvVars.Optional(env, "REF");
            var context = workspace.ReadText($"{root}/.github/forge/runtime/context.md");
            var spec = workspace.ReadText($"{root}/.github/forge/agents/{agent}.md");
            var request = new PromptRequest(new IssueRef(target, issue), thread, new PlanRef(pr, reference));
            workspace.WriteOut(PromptBuilder.Build(agent, context, spec, request));
            return 0;
        }
        catch (MissingVariable e)
        {
            workspace.WriteError($"missing environment variable {e.Message}\n");
            return 1;
        }
    }
}
