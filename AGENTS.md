# Instructions for agents

## Releases

A push to `main` publishes a release when `<Version>` in `src/Stint.Cli/Stint.Cli.csproj` has
none yet. Work on a branch, never push or merge to `main` without the user's ok, and change the
version only when asked.

## Tests

Run them before opening a pull request. CI only runs on pushes to `main`, so a pull request
without failing checks proves nothing:

```
dotnet test tests/Stint.Agents.Tests --nologo
```

They run on Windows and Linux in CI. The fixtures were recorded on Windows; take their folders
from `Fixture.Folder`, which gives the path for the system the tests run on.

To try the CLI by hand, point `STINT_HOME`, `CLAUDE_CONFIG_DIR`, `CODEX_HOME` and `COPILOT_HOME`
at a temporary folder, so it never touches real sessions or the real `stint.json`. The folders in
`tests/Stint.Agents.Tests/Fixtures` can be copied there as sample homes.

## Code

- The agents' session files are read-only for stint.
- One unreadable file or folder must not break a listing. Read them through `Folders` and
  `Jsonl.ReadLines`, which record what was skipped for the warning.
- Warnings go to stderr, so piped output such as `stint open --ids` stays clean.
- Releases are built with Native AOT: no reflection-based JSON or other code it cannot compile.
- Update `README.md` when a command or its behaviour changes.

## Commits and pull requests

- Commit with the user's GitHub noreply email. A new clone needs it set in its git config.
- No AI attribution: no `Co-Authored-By` trailer or "Generated with" line.
- Put `Fixes #<issue>` in the pull request, and squash-merge it.

## Clean up after a merge

GitHub deletes a pull request's branch when it is merged, but not the local copy. Once a pull
request is merged into `main`, always delete its local branch too, and any worktree that has it
checked out. Only touch the branch of the pull request that was merged.

1. Check that it really was merged, and that nothing was committed after it:

   ```
   gh pr view <number> --json state,headRefName,headRefOid
   git fetch origin
   git rev-parse <branch> origin/<branch>
   ```

   `state` must be `MERGED` and both commits must equal `headRefOid`. A branch that is already
   gone on one side needs no check there. If a commit differs, stop and ask: there is work that
   is not in `main`.

2. Update `main` in the main checkout, outside the worktree being removed:

   ```
   git switch main
   git pull --ff-only
   ```

3. If `git worktree list` shows a worktree for the branch, remove it:

   ```
   git -C <path> status --short --ignored
   git worktree remove <path>
   ```

   If the status lists anything other than build output (`bin/`, `obj/`, `.vs/`), stop and ask,
   as removing the worktree deletes ignored files too. Never pass `--force` without an ok.

4. Delete the local branch and the leftover reference to the remote one:

   ```
   git branch -D <branch>
   git fetch --prune origin
   ```

   `-D` is needed because pull requests are squash-merged, so `-d` sees the branch as unmerged.
   Step 1 is what makes it safe. If `git ls-remote --heads origin <branch>` still shows the
   branch on GitHub, delete it with `git push origin --delete <branch>`.

Never delete `main`, or a branch whose pull request is open or was closed without merging.
