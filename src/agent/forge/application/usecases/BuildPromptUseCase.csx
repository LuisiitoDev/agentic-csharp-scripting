using System;
using System.Collections.Generic;
using System.Linq;

static class BuildPromptUseCase
{
    // Usage: build_prompt <planner|developer|qa>. Prints the prompt to stdout.
    public static int Execute(IList<string> args, IDictionary<string, string> env, IWorkspace workspace)
    {
        var agents = string.Join("|", PromptBuilder.Titles.Keys);
        if (args.Count != 1 || !PromptBuilder.Titles.ContainsKey(args[0]))
        {
            workspace.WriteError($"usage: build_prompt.py <{agents}>\n");
            return 1;
        }
        var agent = args[0];
        try
        {
            var root = env.TryGetValue("ENGINE_DIR", out var engineDir) ? engineDir : "engine";
            string issue = Required(env, "ISSUE"), target = Required(env, "TARGET"), thread = Required(env, "THREAD");
            var pr = Optional(env, "PR");
            var reference = Optional(env, "REF");
            var context = workspace.ReadText($"{root}/.github/forge/runtime/context.md");
            var spec = workspace.ReadText($"{root}/.github/forge/agents/{agent}.md");
            workspace.WriteOut(PromptBuilder.Build(agent, context, spec, issue, target, thread, pr, reference));
            return 0;
        }
        catch (MissingVariable e)
        {
            workspace.WriteError($"missing environment variable {e.Message}\n");
            return 1;
        }
    }

    static string Required(IDictionary<string, string> env, string name) =>
        env.TryGetValue(name, out var value) ? value : throw new MissingVariable(name);

    static string Optional(IDictionary<string, string> env, string name) =>
        env.TryGetValue(name, out var value) ? value ?? "" : "";
}
