---
name: update-docs
description: Bring the project docs in line with reality. Use after finishing a feature, making a design decision or changing scope, and when the user asks where the project stands.
---

# Update the docs

The docs are for two readers: the user, who wants to see where the project stands, and the next agent, who starts with no memory of this session.

| File | Holds | Change it when |
| :- | :- | :- |
| `docs/overview.md` | What the app does and how it fits together today | Scope or structure changes |
| `docs/design/` | Five views with diagrams: components, processes, information flow, security, infrastructure | See the table in its `README.md` |
| `docs/decisions.md` | Why we chose things | A decision is made or replaced |
| `docs/data-model-*.md` | What we store, its rules, and the tables | Stored data or a rule changes |
| `docs/status.md` | Where the project stands, what is next and still open | Any work finishes or priorities change |
| `docs/ideas.md` | Ideas for later, and what was already agreed about them | An idea is added, dropped or built |
| `AGENTS.md` | Rules, stack and exact commands for agents | A command, rule or the stack changes |

1. Compare the docs with the code and with what was agreed in this session. If the user only asked where things stand, answer that first.
2. Edit only what is out of date. Keep each fact in one file and link to it from the others.
3. Write in plain language and explain a technical term the first time it appears.
4. Describe the project as it is now, not how it got there. When a step or a plan is finished, move what is still true to the file that owns it and remove the rest. Git keeps the history.
5. Record as decided only what the user agreed to. Mark everything else as an assumption or an open question.
6. Never rewrite the reasons in an old decision. Add a new entry and mark the old one as replaced.
7. Tell the user in one or two sentences what changed in the docs.
