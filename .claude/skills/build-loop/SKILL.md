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

- Ask the `code-reviewer` agent to review the change. Give it the goal and the "done when".
- Check each finding, fix the real ones, and run the checks again.

## 4. Finish

- Follow the `update-docs` skill.
- Tell the user what now works, how they can try it, what you checked and what is still open. Report failures and skipped checks plainly.
- Propose a commit message, and wait for approval before committing.
