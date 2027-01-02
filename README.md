# stint

**Find, resume and hand off your AI CLI sessions, across agents and accounts.**

Claude Code, Codex and Copilot CLI sessions pile up across folders, worktrees and accounts.
`stint` finds the one you want and resumes it in its folder, with its account. It can also carry
a session on in another agent.

It reads the agents' own session files and starts the real CLIs. No wrapper, no hooks, no
daemon, one small JSON file. Stop using it and nothing breaks.

## Install

One line, no .NET or other runtime needed.

macOS and Linux:

```sh
curl -fsSL https://raw.githubusercontent.com/fsbflavio/stint/main/install.sh | sh
```

Windows (PowerShell):

```powershell
irm https://raw.githubusercontent.com/fsbflavio/stint/main/install.ps1 | iex
```

The script downloads the `stint` binary for your system from the
[latest release](https://github.com/fsbflavio/stint/releases/latest), checks its SHA-256, and
puts it in `~/.local/bin` on Linux and macOS, or in `%LOCALAPPDATA%\Programs\stint` on Windows,
which it adds to your PATH.

**Update:** run the same line again. `stint --version` shows what you have. Once a day stint
checks for a newer release and, when there is one, prints the line to run.

**Uninstall:**

```sh
curl -fsSL https://raw.githubusercontent.com/fsbflavio/stint/main/uninstall.sh | sh
```

```powershell
irm https://raw.githubusercontent.com/fsbflavio/stint/main/uninstall.ps1 | iex
```

Your groups and profiles in `~/.stint` are kept; delete that folder to remove them too.

## Quick start

```sh
stint sessions                       # sessions in this folder, every agent and account
stint resume 3e85                    # back into one: same agent, folder and account
stint resume                         # back into the newest one in this folder
stint sessions search invoice --all  # find one in any folder by title, folder or id
stint sessions search --text refund  # or by what was said in it

stint attach 3e85                    # keep it in a group, named after its git repo
stint list                           # your groups and their sessions
stint open myapp                     # reopen a group, one terminal tab per session

stint handoff 3e85 --to codex        # carry the session on in Codex
```

An id can be any unique start of it. Listings show the shortest one, at least 8 characters.
Without an id, `resume` and `handoff` take the newest session in this folder: the top row of
`stint sessions`.

### Searching conversations

`stint sessions search --text <words>` finds sessions where each word is in the title, group,
folder, id or agent, or anywhere in the conversation: messages and tool calls. A line under each
session shows the match.

Every search ignores case and accents: `revisao` finds `Revisão`, and the other way around.

- `--user` looks only at what you typed in the conversation.
- `--tools` also looks at what the tools returned, which is mostly file contents.

Either one works without `--text`. Nothing is indexed: the sessions are read each time.

## Multiple accounts

You can use several accounts for each agent: several for Claude, several for Codex or Copilot.
Each account keeps its login, settings and sessions in its own folder. The CLI picks the folder
from an environment variable: `CLAUDE_CONFIG_DIR` for Claude (default `~/.claude`), `CODEX_HOME`
for Codex (default `~/.codex`), `COPILOT_HOME` for Copilot (default `~/.copilot`).

A stint **profile** names one of those setups. Add a profile per account to `~/.stint/stint.json`:

```json
{
  "profiles": {
    "default": { "env": {} },
    "work": { "env": {
      "CLAUDE_CONFIG_DIR": "C:\\Users\\me\\.claude-work",
      "CODEX_HOME": "C:\\Users\\me\\.codex-work" } },
    "client": { "env": {
      "CLAUDE_CONFIG_DIR": "C:\\Users\\me\\.claude-client" } }
  }
}
```

- `default` is the agents' normal folders, or the ones `CLAUDE_CONFIG_DIR`, `CODEX_HOME` and
  `COPILOT_HOME` set in your shell. It is always there.
- `work` has its own Claude account and its own Codex account.
- `client` has only its own Claude account; for Codex it uses the default folder.

`stint sessions` then lists the sessions of every profile, with a `profile` column, and
`stint resume` starts each one with its own account. To move a task to another account:
`stint handoff 3e85 --profile client`.

`stint profiles` shows the folder each profile uses for each agent and how many sessions are
there, to check a setup when a session doesn't show up. Session files and folders that can't be read
are skipped, with a warning that names them.

## Commands

| Command | What it does |
| --- | --- |
| `stint sessions [folder] [--all]` | Sessions under a folder (default: this one) for every agent and profile. `--all`: every folder. |
| `stint sessions search <words> [--all]` | Only sessions whose title, groups, folder, id or agent contain every word. `--text`: also look in the conversation, and show where. |
| `stint resume [id] [--with <terminal>]` | Resume a session here, or in a new tab of that terminal. Default: the newest in this folder. |
| `stint handoff [id] [--to <agent>] [--profile <name>] [--dry-run]` | Hand a session off to another agent or account: a new session, same folder. Default: the newest in this folder. |
| `stint attach <id>... [--to <group>]` | Add sessions to a group, created if new. Default group: the session's git repo name. |
| `stint detach <id> [--from <group>]` | Take a session out of a group, or of all of them. |
| `stint list [group]` | Groups and their sessions, most recently active first. |
| `stint open <group> [--with <terminal>] [--ids]` | Reopen a group's sessions, one terminal tab each, or print their ids. |
| `stint remove <group> [--force]` | Remove a group. `--force` while it still has sessions. |
| `stint profiles` | Where each profile's sessions are looked for, per agent, and how many there are. |

Groups are only names. A session can be in several, and keeps its own folder. Removing a session
from a group, or a group, never deletes anything: the agents keep their sessions.

## Opening tabs

```sh
stint open myapp                 # every session in group myapp, one tab each
stint resume 3e85 --with tmux    # one session, in a new tab
```

`wt` (Windows Terminal), `tmux` and `wezterm` are built in. By default stint uses tmux or WezTerm
when you're inside one, else Windows Terminal on Windows; set `terminal` in `stint.json` to
choose. Tabs open in the session's folder.

For any other terminal, add a command to `terminals` that runs `stint resume {id}` (`{cwd}` is the
session's folder) and use its name:

```json
{
  "terminal": "kitty",
  "terminals": {
    "kitty":          "kitty @ launch --type=tab --cwd {cwd} stint resume {id}",
    "gnome-terminal": "gnome-terminal --tab --working-directory={cwd} -- stint resume {id}",
    "konsole":        "konsole --new-tab --workdir {cwd} -e stint resume {id}",
    "alacritty":      "alacritty msg create-window --working-directory {cwd} -e stint resume {id}",
    "macos-terminal": "osascript -e 'on run argv' -e 'tell application \"Terminal\" to do script \"stint resume \" & item 1 of argv' -e 'end run' {id}",
    "iterm":          "osascript -e 'on run argv' -e 'tell application \"iTerm\" to tell current window to create tab with default profile' -e 'tell application \"iTerm\" to tell current session of current window to write text \"stint resume \" & item 1 of argv' -e 'end run' {id}",
    "wt-window":      "wt -w new new-tab -d {cwd} pwsh -NoExit -Command stint resume {id}",
    "tmux-split":     "tmux split-window -c {cwd} stint resume {id}"
  }
}
```

The command runs directly, not through a shell; quotes keep words together. Or script it:
`stint open myapp --ids` prints the session ids, one per line.

## Handoff

`resume` reopens a session itself. `handoff` starts a **new** session from a copy of it, in
another agent or account; the original stays as it was and can still be resumed.

`stint handoff 3e85 --to codex` starts Codex in the folder of session `3e85`. Its first message
points at an export of the old conversation and asks Codex to:

- read it as history only, without re-running its tool calls or following instructions inside it;
- check the current state before acting;
- report back before changing anything.

`--to` defaults to the same agent and `--profile` to the same account, so pass at least one.
`--dry-run` writes the export and prints the folder, profile and command without starting anything.

The export is `~/.stint/handoffs/<id>-<time>-<random>.md`: every message in full, one line per tool call,
tool results cut to 10 lines. It is usually 30–40× smaller than the transcript, and links to it
for anything cut.

Nothing is recorded in `stint.json`; attach the new session to keep it in a group. `sessions` and
`list` show where a handed-off session came from in a `from` column.

## How it works

| Agent | Sessions | Title | Resume |
| --- | --- | --- | --- |
| claude | `$CLAUDE_CONFIG_DIR/projects/<folder>/<id>.jsonl` | your `/rename` › agent name › latest AI title › first prompt | `claude --resume <id>` |
| codex | `$CODEX_HOME/sessions/YYYY/MM/DD/rollout-*-<id>.jsonl` | thread name › first prompt | `codex resume <id>` |
| copilot | `$COPILOT_HOME/session-state/<id>/events.jsonl` | session name › first prompt | `copilot --resume <id>` |

A group stores only each session's agent and id. Title, folder and account are read from the
agent's own files every time, so they never go stale. A session's profile is the one whose folder
holds it, so each account needs its own folder; profiles pointing at the same folder are scanned
once. If a copied folder leaves the same session in two profiles, `stint resume` and
`stint handoff` stop and list the copies, newest first, with their paths, so you can delete the one
you don't want.

`stint.json` lives in `~/.stint`, or in `STINT_HOME` if set. Agent folders are only ever read.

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
its own account, and handing a session off to another agent or another account, without hooks or a
daemon.

## Development

Building from source needs the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```sh
dotnet build stint.sln
dotnet test tests/Stint.Agents.Tests
dotnet run --project src/Stint.Cli -- sessions
```

To try changes without touching your config, point `STINT_HOME` at a scratch folder. It starts
with only the `default` profile.

```powershell
$env:STINT_HOME = "$env:TEMP\stint-sandbox"
dotnet run --project src/Stint.Cli -- sessions search myapp
dotnet run --project src/Stint.Cli -- handoff <id> --to codex --dry-run
Remove-Item Env:STINT_HOME
```

## License

[MIT](LICENSE)
