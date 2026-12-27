---
name: challenge-design
description: Test a design decision critically before it is accepted. Use when choosing or changing a tech stack, architecture, data model, API shape or major dependency, before a design change is proposed to the user, or when the user asks for criticism, a second opinion or what could go wrong.
argument-hint: "[decision or proposal]"
---

# Challenge a design decision

Goal: find the serious problems while they are still cheap to fix. Be direct about the design, including when the user or you proposed it.

Decision, if one was given: $ARGUMENTS

1. State the decision in one or two sentences, with the problem it solves and the constraints it must meet. If the problem itself is unclear, use the `clarify` skill first.
2. Send that statement to these agents, at the same time and separately, with the relevant file paths and the alternatives considered so far:
   - `design-critic`: is this the right choice, and is there a simpler one?
   - `security-reviewer`: how could this design be attacked, or leak personal data?
   - `performance-reviewer`: does this design hold up at the size we design for?

   Do not tell them which option you prefer or what another reviewer said, so that each view stays independent.
3. The reviewers can only read. Run any check or measurement they ask for to settle a finding. Check their findings yourself. Point out where two of them pull in different directions. Drop any that do not apply to this project, and say so if you disagree with one.
4. Report to the user in plain words:
   - **Verdict**: keep, change or reject, with the main reason
   - **Problems that matter**: at most five, worst first, each with what would go wrong, a fix and which review found it. Go over five rather than leave out a **must fix**
   - **Security** and **performance**: one sentence each, even when nothing was found
   - **Best alternative**: what it gains and what it costs
   - **Hard to undo**: which parts would be expensive to change later
5. If the design is sound, say so. Do not invent problems to fill the list.
6. If the design changes because of a **must fix**, have a fresh copy of the reviewer that found it check the new version. After three rounds, stop and show the user what remains.
7. The user makes the decision. Once they have, record it in `docs/decisions.md` by following the `update-docs` skill.
