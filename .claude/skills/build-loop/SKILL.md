---
name: build-loop
description: Build a feature or fix in small steps that are planned, tested, reviewed and documented. Use for any code change larger than a small, obvious edit.
argument-hint: "[feature or fix]"
---

# Build loop

Goal: small, working, checked steps that the user can follow.

Work to do, if given: $ARGUMENTS

## 1. Plan

- Read the related docs and code. If the goal or the "done when" is unclear, use the `clarify` skill first.
- If the plan needs a decision that is hard to undo, use the `challenge-design` skill.
- If the plan covers something the `security-reviewer` and `performance-reviewer` agents have not seen as an idea or a design, ask both to review the plan before you show it.
- Split the work into steps that each leave the project working. Show the user the steps and how each will be checked, and wait for their agreement before you write code.

## 2. Repeat for each step

1. **Test first, where practical.** Write a test for the new behaviour and see it fail for the expected reason. For a bug, reproduce the bug in a test.
2. **Build** the smallest change that makes it pass. Follow the patterns already in the code, and leave unrelated code alone.
3. **Check.** Run the commands listed in `AGENTS.md`. For something visible, run the app and look at it as well.
4. **Fix** what failed by finding the cause. Never weaken, skip or delete a test to make it pass. After three failed attempts at the same problem, stop and tell the user what you tried and what you think is wrong.

## 3. Review

Every code change gets three independent reviews. The only exception is a change to wording or comments that cannot affect how anything behaves. Agent instructions, settings and packages do affect behaviour. Do not skip a review because the change looks harmless. A reviewer with nothing to report says so quickly.

The reviewers can only read, so prepare what they need:

- Save the full change since the work started, including anything already committed, as `.review/change.diff`. Git ignores that folder. Leave out generated files, such as package lock files, generated API types and EF Core snapshot and designer files, and list their names instead. Keep the migrations themselves.
- List the new files, because `git diff` leaves out files Git does not track yet.
- Save the output of the tests and checks in `.review/` too. If packages changed, include `dotnet list package --vulnerable --include-transitive` or `npm audit`. If speed could be affected, include measurements with made-up data at the target size, each run several times: the script, the data size, the machine, and the typical and slowest results.
- Pass on all results, including bad ones.

Then:

1. Ask these agents, at the same time and separately:
   - `code-reviewer`: does it work, and is it tested?
   - `security-reviewer`: can it be attacked, or leak personal data?
   - `performance-reviewer`: is it fast enough at the size we design for?
2. Give each one the goal, the "done when", the changed files and the paths in `.review/`. Do not share your own opinion or another reviewer's findings, so that each view stays independent.
3. Run what a reviewer asked for to settle a finding, and save the result in `.review/`. If you use a result to reject a **must fix**, let a fresh copy of that reviewer judge it. Check each finding yourself. Fix the real ones, with a test where practical, and run the checks again. If you reject a finding, note why.
4. Every fix is a code change, so it gets reviewed too, also after the last round and also when it was only a **should fix**. Ask a fresh copy of the reviewer that found the problem. Ask the others again too if the fix changed code they cover. Two fixes can pull against each other, for example a security check that slows an import.
5. Repeat until no **must fix** is left and no fix is unreviewed. If a review of small fixes finds only small things, you may note those for later instead of fixing them. If a **must fix** is left after three rounds, stop and show the user what remains. Only the user can accept a **must fix** that stays, and it is then recorded in `docs/decisions.md`.

## 4. Finish

- Follow the `update-docs` skill.
- Tell the user what now works, how they can try it, what each of the three reviews found, what you checked and what is still open. Report failures and skipped checks plainly.
- Propose a commit message, and wait for approval before committing.
