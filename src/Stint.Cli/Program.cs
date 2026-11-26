using System.CommandLine;
using Stint.Cli;
using Stint.Core;

Console.OutputEncoding = System.Text.Encoding.UTF8;
var app = new StintApp(Console.Out);
var root = new RootCommand("Find, resume and continue native AI CLI sessions (Claude, Codex) across agents and accounts.");

var sessionsAll = new Option<bool>("--all", "-a") { Description = "Sessions from every folder, not only the current one.", Recursive = true };
var sessions = new Command("sessions", "List native sessions of every agent and profile for the current folder.") { sessionsAll };
sessions.SetAction(r => app.Sessions(r.GetValue(sessionsAll)));
var searchText = new Argument<string[]>("text") { Arity = ArgumentArity.OneOrMore, Description = "Words that must all appear in title, groups, folder, id or agent." };
var search = new Command("search", "Search native sessions of every agent and profile for the current folder.") { searchText };
search.SetAction(r => app.Search(string.Join(' ', r.GetValue(searchText)!), r.GetValue(sessionsAll)));
sessions.Add(search);
root.Add(sessions);

var resumeRef = new Argument<string>("id") { Description = "Session id, or enough of its start to be unique." };
var resumeTab = new Option<bool>("--tab") { Description = "Open in a new Windows Terminal tab instead of this console." };
var resume = new Command("resume", "Resume a session with its agent, profile and folder.") { resumeRef, resumeTab };
resume.SetAction(r => app.Resume(r.GetValue(resumeRef)!, r.GetValue(resumeTab)));
root.Add(resume);

var continueRef = new Argument<string>("id") { Description = "Session to continue: its id, or enough of its start to be unique." };
var continueIn = new Option<string?>("--in") { Description = "Agent to continue in: claude or codex (default: the source's)." };
var continueProfile = new Option<string?>("--profile") { Description = "Profile for the new session (default: the source's)." };
var continueTo = new Option<string?>("--to") { Description = "Group for the new session (default: the source's groups, or its repo's)." };
var continueTab = new Option<bool>("--tab") { Description = "Open in a new Windows Terminal tab instead of this console." };
var continueDryRun = new Option<bool>("--dry-run") { Description = "Write the export and show what would run, without launching or recording anything." };
var @continue = new Command("continue", "Continue a session in another agent or profile, from an export of its conversation.")
    { continueRef, continueIn, continueProfile, continueTo, continueTab, continueDryRun };
@continue.SetAction(r => app.Continue(r.GetValue(continueRef)!, r.GetValue(continueIn), r.GetValue(continueProfile),
                                      r.GetValue(continueTo), r.GetValue(continueTab), r.GetValue(continueDryRun)));
root.Add(@continue);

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
var open = new Command("open", "Reopen a group's sessions as tabs in a new Windows Terminal window.") { openGroup };
open.SetAction(r => app.Open(r.GetValue(openGroup)!));
root.Add(open);

var removeGroup = new Argument<string>("group");
var removeForce = new Option<bool>("--force") { Description = "Remove even if it has sessions (the agents keep them)." };
var remove = new Command("remove", "Remove a group.") { removeGroup, removeForce };
remove.SetAction(r => app.Remove(r.GetValue(removeGroup)!, r.GetValue(removeForce)));
root.Add(remove);

try
{
    return root.Parse(args).Invoke(new InvocationConfiguration { EnableDefaultExceptionHandler = false });
}
catch (StintException ex)
{
    Console.Error.WriteLine($"stint: {ex.Message}");
    return 1;
}
