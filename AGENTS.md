# Handshakes

Instructions for any coding agent working in this repository. Keep this file short (under 200 lines) and update it when a fact here changes.

## Project

A software project with a backend, a frontend and documentation.

- Purpose: explore how many handshakes separate any two people, with evidence for each link. Scope is in `docs/overview.md`.
- Users: the owner only for now, on their own computer. Do not block growth to more users later.
- Tech stack: C# backend (ASP.NET Core on .NET 10, EF Core, SQLite) and a React, TypeScript and Vite frontend with sigma.js 4. Reasons are in D8 of `docs/decisions.md`.

If a task depends on something still marked TODO, ask instead of guessing. Once it is decided, replace the TODO here.

## Docs

Read these before planning work, and keep them current:

- `docs/overview.md`: what we are building and how it fits together
- `docs/decisions.md`: what we decided and why
- `docs/plan.md`: the build steps for the first version
- `docs/data-model-logical.md`: what we store and the rules for it
- `docs/data-model-physical.md`: the tables, indexes and files
- `docs/status.md`: what is done, in progress, next and still open

## How to work

- Use plain language, explain technical terms briefly, and recommend an option when you ask them to choose.
- Agree on the goal before building, and get design decisions approved by the owner.
- Work in small steps that are tested and reviewed, then update the docs.
- Get an independent security review and an independent performance review at three moments: when a discussed feature becomes concrete, before you propose a design or a change to one, and when a code change is finished. This also applies when no skill is running. Only changes to wording or comments that cannot affect behaviour are exempt. Tell the owner what the reviews found.
- Reviewers in `.claude/agents/` only report findings. Never give them a tool that can change files or run commands. The main session runs what they ask for.
- Step-by-step guides for this are in `.claude/skills/`: `clarify`, `challenge-design`, `build-loop` and `update-docs`.

## Commands

None yet. When the project has them, list the exact commands to install, run, test and lint.

## Rules

- This repository is public. Never commit secrets, tokens, personal data or machine-specific paths.
- Keep real credentials in `.env`, which git ignores. List the variable names, without values, in `.env.example`.
- Never put real contacts, photos or the app database in the repository. Sample data must be made up.
- Ask before committing or pushing.
