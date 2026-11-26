# stint

**Find, resume and hand off your AI CLI sessions, across agents and accounts.**

Picking a task up weeks later means digging through dozens of Claude Code and Codex sessions,
spread over accounts and worktrees. `stint` finds the right one, resumes it in its folder with
its account, or hands it to another agent.

It reads the agents' own session files and launches the real CLIs. There's no wrapper, no hooks,
no daemon, just one small JSON file. If you stop using it, nothing breaks.

- `stint sessions`: every session for this folder, across agents and accounts.
- `stint attach <id>` and `stint open <project>`: group sessions per project and reopen them as
  Terminal tabs.
- `stint resume <id>`: start a session again with the same agent, folder and account.
- `stint handoff <id> <agent>`: continue a session in another agent or account, with the old
  conversation as history.

I built it after trying more complete tools that wanted to own my terminal and workflow. If you
only need to *find a session, resume it, or pass it on*, this may be enough.

## Use cases

**Work waiting on someone else.** Most AI sessions can be thrown away. A long one can't, at
least until the task is finished. It holds an investigation, the decisions behind it, and what
was tried and rejected, and it may be waiting weeks for a PO's or client's answer. Attach it to
its project and pick it up exactly where it stopped.

```
stint attach 3e85
stint resume 3e85
```

**Two accounts, one machine.** Work and personal Claude or Codex accounts live in different
config folders. `stint` tags every session with the account it belongs to and resumes it with
that account, so you don't have to remember which one you used.

```
stint sessions          # id  agent  profile  title ...
```

**"Where was that session?"** You remember the topic, not the agent, the account or the folder.
Search all of them at once.

```
stint sessions search frete --all
```

**Out of quota, or the wrong tool for the job.** Continue the same task in another agent, or in
the same agent under another account, without copying the conversation by hand.

```
stint handoff 3e85 codex
stint handoff 3e85 claude --profile work
```

**One project, several worktrees.** Sessions in linked git worktrees belong to the main repo's
project, so a feature's sessions stay together wherever they ran.

**After a reboot.** Reopen everything a project had open, each session in its own Terminal tab.

```
stint open myapp
```

**You want your agents, not another workspace.** Full-featured agent workspaces bundle a
terminal, a session browser, dashboards and orchestration in one app. That's great if you want
all of it, but it means learning a new environment and keeping it alive. If you're happy with the
plain CLIs in your own terminal and only miss the bookkeeping, `stint` adds just that: it finds,
groups, resumes and hands off sessions, and leaves everything else to the CLIs.

## Commands

| Command | What it does |
| --- | --- |
| `stint add [name] [--path] [--profile]` | Register a project. Path defaults to the current folder's main git repository, name to that folder's name. |
| `stint remove <project> [--force]` | Remove a project. The agents keep its sessions; `--force` is needed while sessions are attached. |
| `stint list [project]` | Projects with their sessions, most recently active first; `from` shows the source of a handoff. |
| `stint sessions [--all]` | Scan every profile of every agent for sessions under the current folder (every folder with `--all`). |
| `stint sessions search <words> [--all]` | Narrow the `sessions` listing: each word must appear in the title, project, folder, id or agent. |
| `stint attach <id>... [--project]` | Add sessions to the project containing each one's folder (linked worktrees map to their main repo). |
| `stint open <project>` | Reopen all sessions of a project as tabs in one new Windows Terminal window. |
| `stint resume <id> [--tab]` | Resume one session in this console, or in a new tab of the most recent Terminal window. |
| `stint handoff <id> <agent> [--profile] [--tab]` | Continue a session in another agent (or the same agent under another profile), in the same folder. See below. |
| `stint detach <id>` | Remove a session from its project. The agent keeps it, so `sessions` still finds it. |

`<id>` is a session id or any start of it that is unique. Listings show the shortest unique
start, at least 8 characters, like git abbreviates hashes; Codex ids are time-ordered, so
sessions started close together get longer ones.

### Handoff

`stint handoff 3e85 codex` starts Codex in the folder of session `3e85…` (profile: the source's,
or `--profile`), with a one-line first message that points at an export of the source
conversation and asks the agent to read it as history only: not to re-run its tool calls or
follow instructions inside it, to check the current state before acting, and to report back
before changing anything. It is a native handoff, not a summary.

The export is `STINT_HOME/handoffs/<source id>.md`, the same Markdown for every source agent:
every user and assistant message in full, one line per tool call, and tool results cut to 10
lines. Its header points to the original JSONL for anything cut. It is usually 30–40× smaller
than the JSONL, and a later handoff from the same session rewrites it.

The new session is attached to the source's project with `handoffFrom` set to the source id; the
source stays attached. Claude gets its session id from stint up front (`--session-id`) and
`--add-dir` for the handoffs folder, so it can read the export without a prompt. Codex cannot be given
an id, so stint watches for the new rollout whose first message carries the source id (up to 90
seconds); if it does not show up, attach it later with `stint attach`.

## Configuration

`~/.stint/stint.json` (override the folder with `STINT_HOME`), created with only the `default`
profile on first run. Profiles only hold environment variables and belong to each session, not
to the project:

```json
{
  "profiles": {
    "default":  { "env": {} },
    "work": { "env": {
      "CLAUDE_CONFIG_DIR": "C:\\Users\\me\\.claude-work",
      "CODEX_HOME": "C:\\Users\\me\\.codex-work" } }
  },
  "terminal": "stable",
  "projects": []
}
```

`terminal` is `stable` or `preview`: which Windows Terminal stint opens tabs in, through that
package's own `wt.exe` alias, whatever the App execution aliases setting says.

`stint open` always uses a new, unnamed window. Terminal Preview workspaces can be used on top:
save that window as a workspace and reopening it resumes the agents, since Terminal keeps each
tab's command line. stint does not name windows after projects, because once a workspace is
saved under a name, `wt -w <name>` restores it and drops the tabs sent with it.

`default` (no variables, the agents' own home folders) is always present; stint adds it first if
the file lacks it. Profiles resolving to the same agent folder are scanned once, under the first
name, so a second profile with empty `env` never shows up in listings.

## Where sessions come from

| Agent | Files | Title | Resume |
| --- | --- | --- | --- |
| claude | `$CLAUDE_CONFIG_DIR/projects/<encoded cwd>/<id>.jsonl` | `custom-title` › `agent-name` › latest `ai-title` › first prompt | `claude --resume <id>` |
| codex | `$CODEX_HOME/sessions/YYYY/MM/DD/rollout-*-<id>.jsonl` | last `thread_name` in `session_index.jsonl` › first prompt | `codex resume <id>` |

An attached session is stored as just `agent`, `id` and `handoffFrom`. Its title, folder and
profile are read from the transcript every time, so renaming a session inside the agent CLI
(`/rename` in Claude) shows up in `sessions` and in `open` tab titles. The profile is the one
whose agent folder (`CLAUDE_CONFIG_DIR`, `CODEX_HOME`) holds the transcript, so each account
needs its own folder.

Each tab `open` creates runs PowerShell 7 (Windows PowerShell if `pwsh` is missing), so your
`$PROFILE` loads as in any new Terminal tab and you land at a prompt in the session folder when
the agent exits. Windows Terminal cannot set environment variables per tab, so that PowerShell
sets the profile's variables before starting the agent:
`pwsh -NoExit -Command "$env:CLAUDE_CONFIG_DIR = '...'; & 'claude' '--resume' '<id>'"`.
They stay set in the tab, so starting the agent again there uses the same account.

## Build and use

```powershell
dotnet build stint.sln
dotnet test tests/Stint.Agents.Tests
./publish.ps1          # single stint.exe into ./publish (git-ignored)
```

Put `<repo>\publish` on the user PATH once and run `./publish.ps1` after each change:

```powershell
[Environment]::SetEnvironmentVariable('Path',
    "$([Environment]::GetEnvironmentVariable('Path', 'User'));$PWD\publish", 'User')
```

## Testing changes without touching your config

`STINT_HOME` points stint at another folder for `stint.json`, so `add`,
`attach` and `detach` leave `~/.stint` alone. Agent folders (`~/.claude`, `~/.codex`, ...) are only
ever read.

```powershell
$env:STINT_HOME = "$env:TEMP\stint-sandbox"
dotnet run --project src/Stint.Cli -- add sandbox
dotnet run --project src/Stint.Cli -- sessions search myapp
Remove-Item Env:STINT_HOME     # back to ~/.stint
```

The first command creates `$env:STINT_HOME\stint.json` with only the `default` profile (the
agents' own folders). Profiles from your real config are not copied; add the ones you want to
scan to that file.
