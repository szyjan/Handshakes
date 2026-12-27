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
- Split the work into steps that each leave the project working. Show the user the steps and how each will be checked, and wait for their agreement before you write code.

## 2. Repeat for each step

1. **Test first, where practical.** Write a test for the new behaviour and see it fail for the expected reason. For a bug, reproduce the bug in a test.
2. **Build** the smallest change that makes it pass. Follow the patterns already in the code, and leave unrelated code alone.
3. **Check.** Run the commands listed in `AGENTS.md`. For something visible, run the app and look at it as well.
4. **Fix** what failed by finding the cause. Never weaken, skip or delete a test to make it pass. After three failed attempts at the same problem, stop and tell the user what you tried and what you think is wrong.

## 3. Review

Every code change gets three independent reviews. Do not skip one because the change looks harmless. A reviewer with nothing to report says so quickly.

1. Ask these agents, at the same time and separately:
   - `code-reviewer`: does it work, and is it tested?
   - `security-reviewer`: can it be attacked, or leak personal data?
   - `performance-reviewer`: is it fast enough at the size we design for?
2. Give each one the goal, the "done when" and the changed files. Do not share your own opinion or another reviewer's findings, so that each view stays independent.
3. Check each finding yourself. Fix the real ones, with a test where practical, and run the checks again. If you reject a finding, note why.
4. If you fixed a **must fix**, ask a fresh copy of the reviewer that found it to review the new version. Ask the others again too if the fix changed code they cover. Two fixes can pull against each other, for example a security check that slows an import.
5. Repeat until no **must fix** is left. After three rounds, stop and show the user what remains. Only the user can accept a **must fix** that stays, and it is then recorded in `docs/decisions.md`.

## 4. Finish

- Follow the `update-docs` skill.
- Tell the user what now works, how they can try it, what each of the three reviews found, what you checked and what is still open. Report failures and skipped checks plainly.
- Propose a commit message, and wait for approval before committing.
