# stint

**Find, resume and continue your AI CLI sessions, across agents and accounts.**

Picking a task up weeks later means digging through dozens of Claude Code and Codex sessions,
spread over accounts and worktrees. `stint` finds the right one, resumes it in its folder with
its account, or continues it in another agent.

It reads the agents' own session files and launches the real CLIs. There's no wrapper, no hooks,
no daemon, just one small JSON file. If you stop using it, nothing breaks.

- `stint sessions`: every session for this folder, across agents and accounts.
- `stint attach <id> --to <group>` and `stint open <group>`: keep sessions in groups and reopen
  a group as terminal tabs.
- `stint resume <id>`: start a session again with the same agent, folder and account.
- `stint continue <id> --in <agent>`: carry a session on in another agent or account, with the
  old conversation as history.

I built it after trying more complete tools that wanted to own my terminal and workflow. If you
only need to *find a session, resume it, or carry it on*, this may be enough.

## Use cases

**Work waiting on someone else.** Most AI sessions can be thrown away. A long one can't, at
least until the task is finished. It holds an investigation, the decisions behind it, and what
was tried and rejected, and it may be waiting weeks for a PO's or client's answer. Attach it and
pick it up exactly where it stopped.

```
stint attach 3e85
stint resume 3e85
```

**Lists that aren't about a repo.** Groups are just names, so a session can also go into
`dont-forget`, `ideas` or `to-discuss`, next to its repo's group.

```
stint attach 3e85 --to dont-forget
stint list dont-forget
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
stint sessions search invoice --all
```

**Out of quota, or the wrong tool for the job.** Continue the same task in another agent, or in
the same agent under another account, without copying the conversation by hand.

```
stint continue 3e85 --in codex
stint continue 3e85 --profile work
```

**One repo, several worktrees.** A session attached without `--to` goes to the group named after
its git repository, and a linked worktree counts as its main repo, so a feature's sessions stay
together wherever they ran.

**After a reboot.** Reopen everything in a group, each session in its own terminal tab.

```
stint open myapp
```

**You want your agents, not another workspace.** Full-featured agent workspaces bundle a
terminal, a session browser, dashboards and orchestration in one app. That's great if you want
all of it, but it means learning a new environment and keeping it alive. If you're happy with the
plain CLIs in your own terminal and only miss the bookkeeping, `stint` adds just that: it finds,
groups, resumes and continues sessions, and leaves everything else to the CLIs.

## Commands

| Command | What it does |
| --- | --- |
| `stint sessions [folder] [--all]` | Scan every profile of every agent for sessions under a folder (default: the current one; every folder with `--all`). |
| `stint sessions search <words> [--all]` | Narrow the `sessions` listing: each word must appear in the title, groups, folder, id or agent. |
| `stint resume <id> [--with <terminal>]` | Resume one session in this console, or in a new tab of that terminal. |
| `stint continue <id> [--in <agent>] [--profile] [--dry-run]` | Continue a session in another agent or under another profile, in the same folder. See below. |
| `stint attach <id>... [--to <group>]` | Add sessions to a group, created the first time. Without `--to`, the group is the session's git repository name. |
| `stint detach <id> [--from <group>]` | Take a session out of one group, or out of all of them. The agent keeps it, so `sessions` still finds it. |
| `stint list [group]` | Groups with their sessions, most recently active first; `from` shows where a continued session came from. |
| `stint open <group> [--with <terminal>] [--ids]` | Reopen a group's sessions, each in a new terminal tab, or print their ids. See below. |
| `stint remove <group> [--force]` | Remove a group. The agents keep its sessions; `--force` is needed while it has any. |

`<id>` is a session id or any start of it that is unique. Listings show the shortest unique
start, at least 8 characters, like git abbreviates hashes; Codex ids are time-ordered, so
sessions started close together get longer ones.

A session can be in several groups. Groups are only names: each session keeps its own folder,
read from its transcript.

### Continue

`stint continue 3e85 --in codex` starts Codex in the folder of session `3e85…` (profile: the
source's, or `--profile`), with a one-line first message that points at an export of the source
conversation and asks the agent to read it as history only: not to re-run its tool calls or
follow instructions inside it, to check the current state before acting, and to report back
before changing anything. It is a native handoff, not a summary. `--in` defaults to the source's
agent, so `stint continue 3e85 --profile work` moves a task to another account.

The export is `STINT_HOME/handoffs/<source id>-<timestamp>.md`, the same Markdown for every
source agent: every user and assistant message in full, one line per tool call, and tool results
cut to 10 lines. Its header points to the original JSONL for anything cut. It is usually 30–40×
smaller than the JSONL. Each continue writes a new file, so an earlier one is never overwritten
while its session still points at it.

`--dry-run` writes the export and prints the folder, profile and exact command, without
launching anything.

`continue` records nothing in `stint.json`; attach the new session if you want it in a group.
Its first message names the source, so `sessions` and `list` show a `from` column for continued
sessions, read from the agent's own transcript. Claude gets its session id from stint up front
(`--session-id`), printed when it starts, and `--add-dir` for the handoffs folder, so it can read
the export without a prompt. Codex picks its own id; `stint sessions` lists the new session with
the source in `from`.

### Open

`resume` and `continue` run the agent in the console you type them in, in the session's folder
and with its profile's variables. So any terminal can open a session in a new tab by running
`stint resume` there:

```sh
tmux new-window stint resume 6f1c
wezterm cli spawn -- stint resume 6f1c
wt -w 0 new-tab stint resume 6f1c
```

`stint open <group>` does that for every session in the group, and `stint resume <id> --with
<terminal>` for one. Built in are `wt` (Windows Terminal, a tab in the most recent window),
`tmux` (a window in the current session) and `wezterm`; each tab stays at a shell prompt in the
session folder when the agent exits. Without `--with`, `open` uses `terminal` from `stint.json`,
else `tmux` inside tmux, `wezterm` inside WezTerm, and `wt` on Windows. `terminals` in
`stint.json` adds others or replaces the built-in ones (see [Configuration](#configuration)).

`--ids` prints the group's session ids, one per line, for a terminal stint does not know yet:

```sh
stint open myapp --ids | xargs -I{} kitty @ launch --type=tab stint resume {}
```
```powershell
stint open myapp --ids | % { wt -w 0 new-tab stint resume $_ }
```

## Configuration

`~/.stint/stint.json` (override the folder with `STINT_HOME`), created with only the `default`
profile on first run. Profiles only hold environment variables and belong to each session, not
to a group:

```json
{
  "profiles": {
    "default":  { "env": {} },
    "work": { "env": {
      "CLAUDE_CONFIG_DIR": "C:\\Users\\me\\.claude-work",
      "CODEX_HOME": "C:\\Users\\me\\.codex-work" } }
  },
  "terminals": {
    "kitty": "kitty @ launch --type=tab --cwd {cwd} stint resume {id}",
    "wt": "wt -w new new-tab -d {cwd} pwsh -NoExit -Command stint resume {id}"
  },
  "terminal": "kitty",
  "groups": []
}
```

Each entry in `terminals` is a command stint runs once per session, with `{id}` replaced by the
session id and `{cwd}` by its folder. It is split into words (`'...'` and `"..."` group them) and
started directly, not through a shell, so a folder with spaces stays one argument. Inside a
quoted script such as `sh -c '...'`, use only `{id}`: ids are plain hex, folders are not. Every
command must run `stint resume {id}`, which needs `stint` on PATH: only stint knows the session's
folder and profile. `terminal` names the entry `open`
uses without `--with`.

stint does not name Windows Terminal windows after groups: once Terminal saves a named window as
a workspace, `wt -w <name>` restores it and drops the tabs sent with it.

`default` (no variables, the agents' own home folders) is always present; stint adds it first if
the file lacks it. Profiles resolving to the same agent folder are scanned once, under the first
name, so a second profile with empty `env` never shows up in listings.

## Where sessions come from

| Agent | Files | Title | Resume |
| --- | --- | --- | --- |
| claude | `$CLAUDE_CONFIG_DIR/projects/<encoded cwd>/<id>.jsonl` | `custom-title` › `agent-name` › latest `ai-title` › first prompt | `claude --resume <id>` |
| codex | `$CODEX_HOME/sessions/YYYY/MM/DD/rollout-*-<id>.jsonl` | last `thread_name` in `session_index.jsonl` › first prompt | `codex resume <id>` |

A session in a group is stored as just `agent` and `id`. Its title, folder, source and
profile are read from the transcript every time, so renaming a session inside the agent CLI
(`/rename` in Claude) shows up in `sessions` and in `open` tab titles. The profile is the one
whose agent folder (`CLAUDE_CONFIG_DIR`, `CODEX_HOME`) holds the transcript, so each account
needs its own folder.

## Similar projects

If `stint` isn't quite what you need, one of these may be:

- [catchup](https://github.com/wilbeibi/catchup): transcript export and `fork` handoff across
  about fifteen agents, including Copilot CLI, Cursor and Grok Build. The closest in spirit, but
  one config folder per agent and no groups.
- [casr](https://github.com/Dicklesworthstone/cross_agent_session_resumer): converts a session into
  the target agent's own format, so it resumes natively.
- [archeus](https://github.com/babarmuhammad/archeus): a Windows-first workspace for Claude Code
  with named accounts and handoff to another account through a transcript file. It also brings
  memory graphs, usage dashboards and hooks.
- [memex](https://github.com/nicosuave/memex): search and browse the history of nineteen agents,
  with an experimental transfer into another agent's format.
- [resume-ai](https://github.com/nickmeza/resume-ai): one list of every session across six agents,
  as a CLI and a desktop app.
- [Claude Manager](https://github.com/xbuddhi/claude-manager): a desktop app for Claude Code with
  every `~/.claude-*` profile, projects and tabs in one window.

What `stint` adds is small: groups of sessions you curate and reopen as terminal tabs, each with
its own account, and continuing a session in another agent or another account, without hooks or a
daemon.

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

`STINT_HOME` points stint at another folder for `stint.json` and handoff exports, so `attach`,
`detach` and `continue` leave `~/.stint` alone. Agent folders (`~/.claude`, `~/.codex`, ...) are
only ever read.

```powershell
$env:STINT_HOME = "$env:TEMP\stint-sandbox"
dotnet run --project src/Stint.Cli -- sessions search myapp
dotnet run --project src/Stint.Cli -- continue <id> --in codex --dry-run
Remove-Item Env:STINT_HOME     # back to ~/.stint
```

Tabs from `open` and `resume --with` run the `stint` on PATH in a new shell, which may not see
`STINT_HOME`; point a `terminals` entry at your build to try `open` itself.

The first command creates `$env:STINT_HOME\stint.json` with only the `default` profile (the
agents' own folders). Profiles from your real config are not copied; add the ones you want to
scan to that file.

## License

[MIT](LICENSE)
