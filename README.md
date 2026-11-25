# stint

Personal CLI that keeps track of native AI CLI sessions (Claude Code, Codex; Copilot and agy
planned) per project and worktree, so a task can be resumed weeks later in the same agent,
profile and folder. No chat wrapper, no hooks, no tmux: it reads the agents' own session files
and launches the agents themselves in Windows Terminal.

## Commands

| Command | What it does |
| --- | --- |
| `stint add <name> [--path] [--profile]` | Register a project (default path: current folder's main git repository). |
| `stint list` | Projects with open/total session counts. |
| `stint sessions [--all]` | Scan every profile of every agent for sessions under the current folder. Numbers refer to this listing. |
| `stint sessions search <words>` | Search sessions of every agent and profile in every folder; each word must appear in the title, project, folder, id or agent. Numbers work like `sessions`. |
| `stint attach <n\|id-prefix> [--title] [--project]` | Save a session into the project containing its folder (linked worktrees map to their main repo). |
| `stint open <project>` | Reopen all open sessions of a project as tabs in one new Windows Terminal window. |
| `stint resume <id-prefix\|n> [--tab]` | Resume one session in this console, or in a new tab. |
| `stint close <id-prefix>` | Stop reopening a session with `open`; `attach` it again to undo. |

## Configuration

`~/.stint/stint.json` (override the folder with `STINT_HOME`). Profiles only hold environment
variables and belong to each session, not to the project:

```json
{
  "profiles": {
    "default":  { "env": {} },
    "trabalho": { "env": {
      "CLAUDE_CONFIG_DIR": "C:\\Users\\me\\.claude-work",
      "CODEX_HOME": "C:\\Users\\me\\.codex-work" } }
  },
  "projects": []
}
```

`default` (no variables, the agents' own home folders) is always present; stint adds it first if
the file lacks it. Profiles resolving to the same agent folder are scanned once, under the first
name, so a second profile with empty `env` never shows up in listings.

## Where sessions come from

| Agent | Files | Title | Resume |
| --- | --- | --- | --- |
| claude | `$CLAUDE_CONFIG_DIR/projects/<encoded cwd>/<id>.jsonl` | `custom-title` › `agent-name` › latest `ai-title` › first prompt | `claude --resume <id>` |
| codex | `$CODEX_HOME/sessions/YYYY/MM/DD/rollout-*-<id>.jsonl` | last `thread_name` in `session_index.jsonl` › first prompt | `codex resume <id>` |

Windows Terminal cannot set environment variables per tab, so each tab runs the hidden
`stint exec --env K=V -- <agent> ...`, which applies the profile and runs the agent in the same
console.

## Build

```
dotnet build stint.sln
dotnet test tests/Stint.Agents.Tests
dotnet pack src/Stint.Cli -o nupkg && dotnet tool install -g stint --add-source nupkg
```
