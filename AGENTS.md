# Instructions for agents

## Clean up after a merge

Once a pull request is merged into `main`, remove its branch, locally and on GitHub, and any
worktree that has it checked out. Only touch the branch of the pull request that was merged.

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

4. Delete the branch on both sides:

   ```
   git branch -D <branch>
   git push origin --delete <branch>
   git fetch --prune origin
   ```

   `-D` is needed because pull requests are squash-merged, so `-d` sees the branch as unmerged.
   Step 1 is what makes it safe.

Never delete `main`, or a branch whose pull request is open or was closed without merging.
