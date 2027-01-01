using System.CommandLine;
using Stint.Cli;
using Stint.Core;

Console.OutputEncoding = System.Text.Encoding.UTF8;
var app = new StintApp(Console.Out, Console.Error);
var root = new RootCommand("Find, resume and hand off native AI CLI sessions (Claude, Codex, Copilot) across agents and accounts.");

var sessionsAll = new Option<bool>("--all", "-a") { Description = "Sessions from every folder, not only the current one.", Recursive = true };
var sessionsFolder = new Argument<string?>("folder") { Arity = ArgumentArity.ZeroOrOne, Description = "Folder to list instead of the current one; its subfolders are included." };
var sessions = new Command("sessions", "List native sessions of every agent and profile for a folder (default: the current one).") { sessionsFolder, sessionsAll };
sessions.SetAction(r => app.Sessions(r.GetValue(sessionsFolder), r.GetValue(sessionsAll)));
var searchText = new Argument<string[]>("text") { Arity = ArgumentArity.OneOrMore, Description = "Words that must all appear in title, groups, folder, id or agent." };
// Zero arity: a word such as "true" after one of these is a word to search for, not its value.
var searchContent = new Option<bool>("--text") { Arity = ArgumentArity.Zero, Description = "Also look in the conversation: messages and tool calls." };
var searchUser = new Option<bool>("--user") { Arity = ArgumentArity.Zero, Description = "Like --text, but in the conversation only what you typed." };
var searchTools = new Option<bool>("--tools") { Arity = ArgumentArity.Zero, Description = "Like --text, and also in what the tools returned." };
var search = new Command("search", "Search native sessions of every agent and profile for the current folder.")
    { searchText, searchContent, searchUser, searchTools };
search.SetAction(r =>
{
    var (user, tools) = (r.GetValue(searchUser), r.GetValue(searchTools));
    if (user && tools)
        throw new StintException("Pass --user or --tools, not both.");
    SearchScope? scope = user ? SearchScope.User
        : tools ? SearchScope.WithToolResults
        : r.GetValue(searchContent) ? SearchScope.Conversation
        : null;
    return app.Search(string.Join(' ', r.GetValue(searchText)!), r.GetValue(sessionsAll), scope);
});
sessions.Add(search);
root.Add(sessions);

var resumeRef = new Argument<string?>("id") { Arity = ArgumentArity.ZeroOrOne, Description = "Session id, or enough of its start to be unique (default: the newest session under the current folder)." };
var resumeWith = new Option<string?>("--with") { Description = "Open it in this terminal (a name from 'terminals' in stint.json, or wt, tmux, wezterm) instead of this console." };
var resume = new Command("resume", "Resume a session with its agent, profile and folder.") { resumeRef, resumeWith };
resume.SetAction(r => app.Resume(r.GetValue(resumeRef), r.GetValue(resumeWith)));
root.Add(resume);

var handoffRef = new Argument<string?>("id") { Arity = ArgumentArity.ZeroOrOne, Description = "Session to hand off: its id, or enough of its start to be unique (default: the newest session under the current folder)." };
var handoffTo = new Option<string?>("--to") { Description = "Agent to hand off to: claude, codex or copilot (default: the source's)." };
var handoffProfile = new Option<string?>("--profile") { Description = "Profile for the new session (default: the source's)." };
var handoffDryRun = new Option<bool>("--dry-run") { Description = "Write the export and show what would run, without launching or recording anything." };
var handoff = new Command("handoff", "Hand a session off to another agent or profile: a new session that starts from an export of its conversation.")
    { handoffRef, handoffTo, handoffProfile, handoffDryRun };
handoff.SetAction(r => app.Handoff(r.GetValue(handoffRef), r.GetValue(handoffTo), r.GetValue(handoffProfile),
                                   r.GetValue(handoffDryRun)));
root.Add(handoff);

var profiles = new Command("profiles", "Show where each agent looks for each profile's sessions, and how many it finds.");
profiles.SetAction(_ => app.Profiles());
root.Add(profiles);

var attachRef = new Argument<string[]>("ids") { Arity = ArgumentArity.OneOrMore, Description = "Session ids, or enough of their start to be unique (as shown by 'stint sessions')." };
var attachTo = new Option<string?>("--to") { Description = "Group to add to, created if new (default: each session's git repository name)." };
var attach = new Command("attach", "Add sessions to a group.") { attachRef, attachTo };
attach.SetAction(r => app.Attach(r.GetValue(attachRef)!, r.GetValue(attachTo)));
root.Add(attach);

var detachRef = new Argument<string>("id") { Description = "Session id, or enough of its start to be unique." };
var detachFrom = new Option<string?>("--from") { Description = "Group to remove it from (default: every group it is in)." };
var detach = new Command("detach", "Remove a session from its groups; 'stint sessions' still finds it.") { detachRef, detachFrom };
detach.SetAction(r => app.Detach(r.GetValue(detachRef)!, r.GetValue(detachFrom)));
root.Add(detach);

var listGroup = new Argument<string?>("group") { Arity = ArgumentArity.ZeroOrOne, Description = "Show only this group." };
var list = new Command("list", "List groups and their sessions, most recently active first.") { listGroup };
list.SetAction(r => app.List(r.GetValue(listGroup)));
root.Add(list);

var openGroup = new Argument<string>("group");
var openWith = new Option<string?>("--with") { Description = "Terminal to open them in: a name from 'terminals' in stint.json, or wt, tmux, wezterm (default: 'terminal' in stint.json, else a guess)." };
var openIds = new Option<bool>("--ids") { Description = "Print the session ids, one per line, instead of opening them." };
var open = new Command("open", "Reopen a group's sessions, each in its own terminal tab.") { openGroup, openWith, openIds };
open.SetAction(r => app.Open(r.GetValue(openGroup)!, r.GetValue(openWith), r.GetValue(openIds)));
root.Add(open);

var removeGroup = new Argument<string>("group");
var removeForce = new Option<bool>("--force") { Description = "Remove even if it has sessions (the agents keep them)." };
var remove = new Command("remove", "Remove a group.") { removeGroup, removeForce };
remove.SetAction(r => app.Remove(r.GetValue(removeGroup)!, r.GetValue(removeForce)));
root.Add(remove);

var updateCheck = new UpdateCheck(StintStore.CreateDefault().Directory, typeof(StintApp).Assembly.GetName().Version!);
updateCheck.Start();
try
{
    return root.Parse(args).Invoke(new InvocationConfiguration { EnableDefaultExceptionHandler = false });
}
catch (StintException ex)
{
    Console.Error.WriteLine($"stint: {ex.Message}");
    return 1;
}
finally
{
    app.WarnUnreadable();
    if (updateCheck.Notice(TimeSpan.FromSeconds(2)) is { } notice)
    {
        Console.Error.WriteLine();
        Console.Error.WriteLine(notice);
    }
}
