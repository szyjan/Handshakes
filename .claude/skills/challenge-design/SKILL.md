---
name: challenge-design
description: Test a design decision critically before it is accepted. Use when choosing a tech stack, architecture, data model, API shape or major dependency, or when the user asks for criticism, a second opinion or what could go wrong.
argument-hint: "[decision or proposal]"
---

# Challenge a design decision

Goal: find the serious problems while they are still cheap to fix. Be direct about the design, including when the user or you proposed it.

Decision, if one was given: $ARGUMENTS

1. State the decision in one or two sentences, with the problem it solves and the constraints it must meet. If the problem itself is unclear, use the `clarify` skill first.
2. Send that statement to the `design-critic` agent, with the relevant file paths and the alternatives considered so far. Do not tell it which option you prefer, so that its view stays independent.
3. Check its findings yourself. Drop any that do not apply to this project, and say so if you disagree with one.
4. Report to the user in plain words:
   - **Verdict**: keep, change or reject, with the main reason
   - **Problems that matter**: at most five, worst first, each with what would go wrong and a fix
   - **Best alternative**: what it gains and what it costs
   - **Hard to undo**: which parts would be expensive to change later
5. If the design is sound, say so. Do not invent problems to fill the list.
6. The user makes the decision. Once they have, record it in `docs/decisions.md` by following the `update-docs` skill.
