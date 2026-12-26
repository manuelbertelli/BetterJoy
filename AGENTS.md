# AGENTS.md — Working agreement

Standing rules for any agent in this repo. Follow them proactively.

## Language
- Everything committed to this repository — code, comments, docs, commit
  messages, task files — is written in **English**. Conversation with the user may
  be in any language; the repository itself is English-only. Never ship
  non-English content.

## Authorization
- Publishing to GitHub — push, pull request, issue, wiki, release, tag — needs
  the user's explicit, unambiguous approval for that specific action: state the
  exact GitHub action and wait for a clear "yes"; never act on implied consent.
  Local edits and commits in this working tree are free.

## Pull requests
- Every change enters `develop` and `master` through a pull request; no direct
  pushes to those branches.
- Keep each PR small and single-purpose, with no unrelated working-tree changes.
- The PR description states what changed, why, and the validation evidence
  (test, log or hardware), including anything not validated.
- Treat the PR as a review checkpoint: review the final diff and the required
  checks before merging. Opening a PR does not authorize merging it.
- Delete the branch after merge.
- Squash feature branches into `develop`; a release PR (`develop` → `master`) is
  merged with a merge commit — never squash it (keeps the history continuous).

## Before any release, push or tag
1. Sync with upstream and integrate its moves before publishing.
2. Build and tests green.
3. Artifacts produced from the committed code.
4. Documentation is consistent and current.

## Code
- Prefer the documented native path over compensation (retries, timers).
- Drive commands on events/transitions, not polling loops. A blocking read or a
  queue/channel drain is already event-driven — leave it as is.
- Read controller parameters from the device; make any gain explicit and
  configurable.
- Shutdown uses the native power-off command; never hand-clear the LEDs.
- Cross-check against the canonical references and measure before/after before
  claiming an improvement or "nothing left to do"; never change a parameter
  without evidence.

## Tests
- Fixes start with a failing test that reproduces the bug, then the fix, then green.
- A finding that does not reproduce in a test is "invalid / already fixed", not "fixed".

## Documentation
- Single source of truth: each fact lives in one place; the other files link to it.
- Every design/analysis doc has a Status line (draft → accepted → implemented →
  superseded); superseded docs are marked, not deleted.
- Update the docs in the same change that changes the behavior.

## Review and retrospective
- Every release closes with a review & retrospective doc at
  `docs/retrospectives/<version>.md` (see `docs/retrospectives/README.md`).
- While developing, record notable items in `docs/retrospectives/next.md`
  (surprises, hardware findings, failed hypotheses, churn, incidents,
  decisions, improvement ideas); use them to write the release retrospective.

## Issues
- Every work issue carries a milestone (target release), one type label
  (`hardening` / `refactor` / `ci` / `feature` / `decision`), and an assignee
  (`@me`).
- Commit messages that implement an issue reference it with `(#N)` so GitHub
  links the commit and its CI run to the issue timeline.

## Validation and publishing
- Claim something works only with evidence: a log, a test, or real hardware
  (official Pro Controller, USB and Bluetooth).
- Keep builds out of git; the changelog lives in the GitHub Release page (tag
  `vX.Y.Z`), not in a repo file.
- Track pending work as issues; run build and tests automatically.
