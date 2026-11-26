using System.CommandLine;
using Stint.Cli;
using Stint.Core;

Console.OutputEncoding = System.Text.Encoding.UTF8;
var app = new StintApp(Console.Out);
var root = new RootCommand("Manage native AI CLI sessions (Claude, Codex, ...) per project and worktree.");

var list = new Command("list", "List projects.");
list.SetAction(_ => app.List());
root.Add(list);

var addName = new Argument<string>("name") { Description = "Project name." };
var addPath = new Option<string?>("--path") { Description = "Project folder (default: current folder, or its main git repository)." };
var addProfile = new Option<string?>("--profile") { Description = "Default profile for new sessions." };
var add = new Command("add", "Register a project.") { addName, addPath, addProfile };
add.SetAction(r => app.Add(r.GetValue(addName)!, r.GetValue(addPath), r.GetValue(addProfile)));
root.Add(add);

var sessionsAll = new Option<bool>("--all", "-a") { Description = "Sessions from every folder, not only the current one.", Recursive = true };
var sessions = new Command("sessions", "List native sessions of every agent and profile for the current folder.") { sessionsAll };
sessions.SetAction(r => app.Sessions(r.GetValue(sessionsAll)));
var searchText = new Argument<string[]>("text") { Arity = ArgumentArity.OneOrMore, Description = "Words that must all appear in title, project, folder, id or agent." };
var search = new Command("search", "Search native sessions of every agent and profile for the current folder.") { searchText };
search.SetAction(r => app.Search(string.Join(' ', r.GetValue(searchText)!), r.GetValue(sessionsAll)));
sessions.Add(search);
root.Add(sessions);

var attachRef = new Argument<string>("id") { Description = "Session id, or enough of its start to be unique (as shown by 'stint sessions')." };
var attachTitle = new Option<string?>("--title") { Description = "Title to store instead of the agent's." };
var attachProject = new Option<string?>("--project") { Description = "Project to attach to (default: the one containing the session folder)." };
var attach = new Command("attach", "Save a native session into its project.") { attachRef, attachTitle, attachProject };
attach.SetAction(r => app.Attach(r.GetValue(attachRef)!, r.GetValue(attachTitle), r.GetValue(attachProject)));
root.Add(attach);

var openProject = new Argument<string>("project");
var open = new Command("open", "Reopen the project's open sessions as Windows Terminal tabs.") { openProject };
open.SetAction(r => app.Open(r.GetValue(openProject)!));
root.Add(open);

var resumeRef = new Argument<string>("id") { Description = "Session id, or enough of its start to be unique." };
var resumeTab = new Option<bool>("--tab") { Description = "Open in a new Windows Terminal tab instead of this console." };
var resume = new Command("resume", "Resume a session with its agent, profile and folder.") { resumeRef, resumeTab };
resume.SetAction(r => app.Resume(r.GetValue(resumeRef)!, r.GetValue(resumeTab)));
root.Add(resume);

var closeRef = new Argument<string>("id") { Description = "Attached session id, or enough of its start to be unique." };
var close = new Command("close", "Stop reopening a session with 'stint open' (attach it again to undo).") { closeRef };
close.SetAction(r => app.Close(r.GetValue(closeRef)!));
root.Add(close);

var execEnv = new Option<string[]>("--env") { Description = "KEY=VALUE to set for the agent.", AllowMultipleArgumentsPerToken = false };
var execCwd = new Option<string?>("--cwd");
var execCommand = new Argument<string[]>("command") { Arity = ArgumentArity.OneOrMore };
var exec = new Command("exec", "Run a command with extra environment variables (used by Terminal tabs).") { execEnv, execCwd, execCommand };
exec.Hidden = true;
exec.SetAction(r => StintApp.Exec(r.GetValue(execEnv) ?? [], r.GetValue(execCwd), r.GetValue(execCommand)!));
root.Add(exec);

try
{
    return root.Parse(args).Invoke(new InvocationConfiguration { EnableDefaultExceptionHandler = false });
}
catch (StintException ex)
{
    Console.Error.WriteLine($"stint: {ex.Message}");
    return 1;
}
