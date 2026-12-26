# Review & retrospective practice

Status: accepted (practice)

Every release closes with a review & retrospective document in this folder:
`<version>.md` (e.g. `8.10.0.md`). It captures the development cycle itself —
what shipped, the evidence, what went well, what didn't, lessons, follow-ups.
The changelog and the commit log do not record the hypotheses we discarded or
the detours we took; this is where they live.

## During development

Append short bullets to `next.md` (running notes) as things happen: surprises,
hardware findings, failed hypotheses, churn (tried and abandoned), incidents,
decisions, improvement ideas. One line per item, dated.

At release time: use the running notes to write `<version>.md`, then reset
`next.md` for the following cycle.

## Template

Copy `_template.md` to `<version>.md`. Sections: what shipped, validation
evidence, numbers, what went well, what didn't go well, lessons, actions and
follow-ups.

## Rules

- English only.
- Be honest about failures and detours — the value is in the cycle analysis.
- Process changes that come out of the retro (e.g. AGENTS.md updates) land in
  the same change as the retro doc.
