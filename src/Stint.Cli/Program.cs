using System.CommandLine;
using Stint.Cli;
using Stint.Core;

Console.OutputEncoding = System.Text.Encoding.UTF8;
var app = new StintApp(Console.Out);
var root = new RootCommand("Manage native AI CLI sessions (Claude, Codex, ...) per project and worktree.");

var listProject = new Argument<string?>("project") { Arity = ArgumentArity.ZeroOrOne, Description = "Show only this project." };
var list = new Command("list", "List projects and their sessions, most recently active first.") { listProject };
list.SetAction(r => app.List(r.GetValue(listProject)));
root.Add(list);

var addName = new Argument<string?>("name") { Arity = ArgumentArity.ZeroOrOne, Description = "Project name (default: the project folder's name)." };
var addPath = new Option<string?>("--path") { Description = "Project folder (default: current folder, or its main git repository)." };
var addProfile = new Option<string?>("--profile") { Description = "Default profile for new sessions." };
var add = new Command("add", "Register a project.") { addName, addPath, addProfile };
add.SetAction(r => app.Add(r.GetValue(addName), r.GetValue(addPath), r.GetValue(addProfile)));
root.Add(add);

var removeProject = new Argument<string>("project");
var removeForce = new Option<bool>("--force") { Description = "Remove even if sessions are attached (the agents keep them)." };
var remove = new Command("remove", "Remove a project from stint.") { removeProject, removeForce };
remove.SetAction(r => app.Remove(r.GetValue(removeProject)!, r.GetValue(removeForce)));
root.Add(remove);

var sessionsAll = new Option<bool>("--all", "-a") { Description = "Sessions from every folder, not only the current one.", Recursive = true };
var sessions = new Command("sessions", "List native sessions of every agent and profile for the current folder.") { sessionsAll };
sessions.SetAction(r => app.Sessions(r.GetValue(sessionsAll)));
var searchText = new Argument<string[]>("text") { Arity = ArgumentArity.OneOrMore, Description = "Words that must all appear in title, project, folder, id or agent." };
var search = new Command("search", "Search native sessions of every agent and profile for the current folder.") { searchText };
search.SetAction(r => app.Search(string.Join(' ', r.GetValue(searchText)!), r.GetValue(sessionsAll)));
sessions.Add(search);
root.Add(sessions);

var attachRef = new Argument<string[]>("ids") { Arity = ArgumentArity.OneOrMore, Description = "Session ids, or enough of their start to be unique (as shown by 'stint sessions')." };
var attachProject = new Option<string?>("--project") { Description = "Project to attach to (default: the one containing each session's folder)." };
var attach = new Command("attach", "Add sessions to their projects.") { attachRef, attachProject };
attach.SetAction(r => app.Attach(r.GetValue(attachRef)!, r.GetValue(attachProject)));
root.Add(attach);

var openProject = new Argument<string>("project");
var open = new Command("open", "Reopen the project's sessions as Windows Terminal tabs.") { openProject };
open.SetAction(r => app.Open(r.GetValue(openProject)!));
root.Add(open);

var resumeRef = new Argument<string>("id") { Description = "Session id, or enough of its start to be unique." };
var resumeTab = new Option<bool>("--tab") { Description = "Open in a new Windows Terminal tab instead of this console." };
var resume = new Command("resume", "Resume a session with its agent, profile and folder.") { resumeRef, resumeTab };
resume.SetAction(r => app.Resume(r.GetValue(resumeRef)!, r.GetValue(resumeTab)));
root.Add(resume);

var handoffRef = new Argument<string>("id") { Description = "Session to hand over: its id, or enough of its start to be unique." };
var handoffAgent = new Argument<string>("agent") { Description = "Agent to continue in: claude or codex." };
var handoffProfile = new Option<string?>("--profile") { Description = "Profile for the new session (default: the source session's)." };
var handoffTab = new Option<bool>("--tab") { Description = "Open in a new Windows Terminal tab instead of this console." };
var handoff = new Command("handoff", "Continue a session in another agent or profile, pointing it at the original transcript.")
    { handoffRef, handoffAgent, handoffProfile, handoffTab };
handoff.SetAction(r => app.Handoff(r.GetValue(handoffRef)!, r.GetValue(handoffAgent)!, r.GetValue(handoffProfile), r.GetValue(handoffTab)));
root.Add(handoff);

var detachRef = new Argument<string>("id") { Description = "Attached session id, or enough of its start to be unique." };
var detach = new Command("detach", "Remove a session from its project; 'stint sessions' still finds it.") { detachRef };
detach.SetAction(r => app.Detach(r.GetValue(detachRef)!));
root.Add(detach);


try
{
    return root.Parse(args).Invoke(new InvocationConfiguration { EnableDefaultExceptionHandler = false });
}
catch (StintException ex)
{
    Console.Error.WriteLine($"stint: {ex.Message}");
    return 1;
}
