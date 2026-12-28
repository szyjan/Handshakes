# Handshakes

Instructions for any coding agent working in this repository. Keep this file short (under 200 lines) and update it when a fact here changes.

## Project

A software project with a backend, a frontend and documentation.

- Purpose: explore how many handshakes separate any two people, with evidence for each link. Scope is in `docs/overview.md`.
- Users: the owner only for now, on their own computer. The owner wants to put it online for more people next, see `docs/status.md`.
- Tech stack: C# backend (ASP.NET Core on .NET 10, EF Core, SQLite) and a React, TypeScript and Vite frontend with sigma.js 4. Reasons are in D8 of `docs/decisions.md`.

## Docs

Read the first four before planning work, and the others when the work touches them. Keep them all current:

- `docs/status.md`: where the project stands, what is next and still open
- `docs/overview.md`: what the app does and how it fits together
- `docs/decisions.md`: what we decided and why
- `docs/design/security.md`: what we protect, from whom, and the known gaps
- `docs/data-model-logical.md`: what we store and the rules for it
- `docs/data-model-physical.md`: the tables, indexes and files
- `docs/design/`: the component, process, information flow and infrastructure views, beside the security view above. Its `README.md` says which one to update when
- `docs/ideas.md`: ideas for later, and what was already agreed about them

## How to work

- Use plain language, explain technical terms briefly, and recommend an option when you ask them to choose.
- Agree on the goal before building, and get design decisions approved by the owner.
- Work in small steps that are tested and reviewed, then update the docs.
- Get an independent security review and an independent performance review at three moments: when a discussed feature becomes concrete, before you propose a design or a change to one, and when a code change is finished. This also applies when no skill is running. Only changes to wording or comments that cannot affect behaviour are exempt. Tell the owner what the reviews found.
- Reviewers in `.claude/agents/` only report findings. Never give them a tool that can change files or run commands. The main session runs what they ask for.
- Step-by-step guides for this are in `.claude/skills/`: `clarify`, `challenge-design`, `build-loop` and `update-docs`.

## Commands

On Windows, these run from the repository folder and install what is missing:

- `start.cmd`: build, then serve the app at http://localhost:5080 with 10,000 made-up people
- `test.cmd`: every check, backend and frontend. GitHub runs the same checks on Windows and Linux for every pull request, see `.github/workflows/checks.yml`, and also checks that the two generated files below are committed
- `container.cmd`: the same app in a container at http://localhost:5081, see "Container" in `docs/overview.md`

Separately, on any system:

- Backend: `dotnet build`, `dotnet test`
- Style and common mistakes: `dotnet format` and, in `web/`, `npm run format` fix the style. `npm run lint` also finds mistakes. The .NET analyzers run in every build. Fix what a rule finds. If a rule is wrong for one place, switch it off there with a comment that says why.
- Frontend, in `web/`: `npm ci`, `npm run build`, `npm test`, and `npm run dev` for a page that reloads while you edit (the backend must be running)
- Container: `tests/container.sh` builds it and checks it, with its own data (needs Docker, curl and jq). GitHub runs it too.
- After changing the API: `dotnet build` writes `web/api/handshakes.json`, then `npm run api-types` in `web/` updates the frontend's types. Commit both files.
- After changing the database classes: `dotnet tool restore`, then `dotnet ef migrations add <Name> --project src/Handshakes.Api --output-dir Data/Migrations`. The setting `Handshakes__DataFolder` must be set to any folder. Never edit a migration that is on `main`.

After changing a shader (`web/src/graph/star.ts`), look at the page on Windows with a real graphics card before merging. The tests do not run shaders, and Windows can refuse one that works elsewhere.

Settings that belong to one computer, such as tool paths, go in `local-env.cmd`, which git ignores and these commands load.

## Rules

- This repository is public. Never commit secrets, tokens, personal data or machine-specific paths.
- Keep real credentials in `.env`, which git ignores. List the variable names, without values, in `.env.example`.
- Never put real contacts, photos, backups or the app database in the repository. Sample data must be made up.
- Validate the whole value, never part of it, and pass SQL values only as parameters. See "Checking input safely" in `docs/data-model-physical.md`.
- Ask before committing or pushing.
