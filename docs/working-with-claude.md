# Working with Claude

A short guide for the person running this project.

## The three kinds of files

- **`AGENTS.md`**: standing instructions, read at the start of every session. `CLAUDE.md` only points to it.
- **Skills** (`.claude/skills/`): step-by-step recipes. Claude picks one when it fits, or you start it by typing `/` and its name.
- **Agents** (`.claude/agents/`): separate helpers that start with a fresh view and report back. Claude calls them for you.

## Skills

| Type this | When |
| :- | :- |
| `/clarify` and your idea | You have an idea and want Claude to ask the right questions |
| `/challenge-design` and a decision | You want criticism before you commit to something |
| `/build-loop` and a feature | You are ready to build |
| `/update-docs` | You want the docs brought up to date, or to know where things stand |

## Agents

- **design-critic** looks for weak points in a design. It has no tools for changing files.
- **code-reviewer** checks finished code. It is told not to change anything, but it can run commands, so read any permission prompt it causes.
- **security-reviewer** looks for ways a design or code could be attacked or leak personal data.
- **performance-reviewer** looks for what would be slow or heavy at the size we design for, and measures it when it can.

The last two review both designs and code. Like code-reviewer, they can run commands but are told not to change the project. Reviewers work separately and do not see each other's findings.

## A typical feature

1. `/clarify` until you agree on what "done" means.
2. `/challenge-design` if there is a big choice to make. It gets a general, a security and a performance review.
3. `/build-loop` to plan, build and test in small steps. The finished code gets the same three kinds of review, repeated until nothing serious is left.
4. Try the result yourself, then approve the commit.

## Tips

- Start a new session for each new feature. The docs carry over what matters.
- Ask "explain that more simply" whenever something is unclear.
- If Claude repeats a mistake, ask it to add a rule to `AGENTS.md`.
