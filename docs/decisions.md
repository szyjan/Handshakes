# Decisions

Why we chose things, newest first. When a decision changes, add a new entry and mark the old one as replaced.

## D15: The container has its own data, and only this computer can reach it (2026-12-28)

- Status: accepted
- Problem: the app has no login (D6). Inside a container it has to listen to every address, so its own "localhost only" setting no longer protects it.
- Decision: `compose.yaml` opens the port on `127.0.0.1` only, and `container.cmd` checks on Windows that this is really so, and otherwise stops the app. The container runs without administrator rights and can only write to its data. Its data is in a volume that Docker Compose cannot delete.
- Why: a named volume is faster and safer for SQLite than a Windows folder. The image has no shell or package manager, which leaves less to attack.
- Alternatives: sharing the data folder with the direct app, which risks two apps in one database. Packing files that were built on the PC, which depends on what is installed there.
- Consequences: changes made in the container are not in the direct app, and the other way around. Backups move data between them. Backups made in the container are in the same volume as the data, so download the ones that matter. The base images follow a major version instead of an exact one, so updates need no change in the code, but two builds can differ. Article previews refuse private addresses and the networks of the computer. The container only sees its own networks, so it does not recognise the computer itself, or a device on an office network, if they have public addresses. Before the app can be reached from anywhere else, for example on Azure, it needs a login.

## D14: The first version has no file import (2026-12-28)

- Status: accepted, changes D3
- Problem: without the exports of D13, importing only helps someone who already keeps their contacts in a spreadsheet.
- Decision: postpone importing files. People are added by hand.
- Why: the container is more useful now.
- Alternatives: building the import first, or right after the container.
- Consequences: filling a large graph takes longer. What was agreed about importing is in [ideas.md](ideas.md#importing-files), and the data model still has room for it.

## D13: Social media contacts come from the owner's own exports (2026-12-27)

- Status: rejected by the owner on 2026-12-28. The app does not read these exports. Collecting from the pages of these sites stays ruled out
- Problem: the owner wants to fill the graph with people from Facebook and LinkedIn.
- Decision: import the files that both sites let their users download. Never collect data from their pages automatically.
- Why: Facebook forbids automatic collection without its written permission, and LinkedIn bans it too, so the owner could lose their account. LinkedIn's interface for programs is only for approved developers and gives no connections of connections. Facebook's shows only friends who use the same app.
- Alternatives: a script or browser extension that reads the pages, which breaks the rules of both sites.
- Consequences: an export has only the owner's own contacts, so it fills the first orbit. Since 20 December 2026, LinkedIn's has names, profile links and dates, but no emails, companies or job titles. Further orbits need exports from friends, links added by hand, or public sources (D3). Before importing the export of a friend, decide what they agree to and which details to leave out. A contact on a website has not always been met, so the owner decides which links count.

## D12: Pictures are in the database (2026-12-27)

- Status: accepted
- Problem: D8 planned a folder of photos beside the database. Files and rows can then stop matching, for example after a crash halfway through a change or a restore.
- Decision: keep small JPEG copies of pictures in a table of the SQLite database.
- Why: adding, deleting, merging, backing up and restoring stay one transaction. Backups needed no new format.
- Alternatives: the folder, which keeps the database small but needs an order of steps that survives a crash, and repairs at every start.
- Consequences: every backup copies every picture. With 600 MB of pictures, a backup took 3 seconds and a restore 10 in a test. All pictures together are limited to 1 GB. Reconsider if that is not enough.

## D11: Restoring copies rows, not files (2026-12-27)

- Status: accepted
- Problem: a restore must never leave half of the data, and a backup file can be damaged or made by somebody else.
- Decision: a backup is a zip file with a full copy of the database. Restoring checks and upgrades that copy in a separate folder, and then copies its rows into the live tables in one transaction.
- Why: one transaction either happens completely or not at all. The live tables stay the app's own, so nothing but rows can come from a backup.
- Alternatives: swapping the database file, which Windows refuses while the file is open. SQLite's online backup, which also copies the table definitions, so those would have to be compared with ours.
- Consequences: every new table must be added to the list of tables to copy, and a test checks this. The zip format is hard to change, because old backups must keep working.

## D10: Only the app's own page can change data (2026-12-27)

- Status: accepted
- Problem: there is no login, so any website the owner visits could try to send changes to the app through the owner's browser.
- Decision: the backend refuses every request that could change something, unless the browser says that it comes from the app's own page (`Sec-Fetch-Site`, or else `Origin`). Other websites cannot show the app inside their pages.
- Why: it needs no login and no extra steps for the owner. A page cannot fake these headers.
- Alternatives: a secret token in every request, which adds code to both sides without protecting more here.
- Consequences: this stops websites, not other programs or devices. Those are covered by D6.

## D9: Paths are calculated, not stored (2026-12-27)

- Status: accepted
- Problem: should shortest paths be saved in the database or cached?
- Decision: store only people and links. Calculate orbits and paths in the backend's memory when they are needed. The result for the current center may stay in memory until the center, the links or the "handshakes only" switch change.
- Why: one new link can change thousands of paths, so stored paths would go out of date. In a test with 10,000 made-up people and about 50,000 links, calculating every orbit took about 3 ms. That test ran in Node.js on a cloud machine.
- Alternatives: a table of all paths, or a longer-lived cache.
- Consequences: the backend loads all links at startup. Reconsider if the graph grows to millions of people.

## D8: C# backend, React frontend, SQLite (2026-12-27)

- Status: accepted, except that pictures are in the database, see D12. The drawing trial confirmed sigma.js 4.1.4, so PixiJS was not needed
- Problem: what to build the first version with.
- Decision: ASP.NET Core on .NET 10 with EF Core (Microsoft's library for working with databases), a SQLite database file, and photos in a folder beside it. React, TypeScript and Vite for the frontend, with sigma.js drawing the graph. The frontend's types are generated from the backend's API description.
- Why: the owner knows C# well and can review the rules and data code. SQLite needs no separate service.
- Alternatives: TypeScript for everything, which means one language but code the owner knows less well. PostgreSQL from the start, which handles many simultaneous changes but needs a running service. Neo4j, a graph database, which is unnecessary at this size.
- Consequences: two languages and two sets of tools. sigma.js version 4 is new, so a drawing trial comes first, with PixiJS as the fallback. Heavy use by many people could mean moving to PostgreSQL.

## D7: Several users will share one graph (2026-12-27)

- Status: accepted
- Problem: more people should be able to use the app later, and this affects how data is stored now.
- Decision: when there are several users, they all work on one shared graph.
- Why: connecting different people's contacts reveals the longer paths.
- Alternatives: a separate graph for each user.
- Consequences: each record must say who added it. Accounts, privacy and rules on who can see or change what are needed before a second user joins.

## D6: Access protection comes later (2026-12-27)

- Status: accepted, see D15 for the container
- Problem: the app has no login, so other devices might be able to reach it, above all when it runs as a container.
- Decision: do not work on this in the first versions.
- Why: only the owner uses the app at first.
- Alternatives: restrict access to the owner's computer from the start.
- Consequences: the app only answers on the owner's own computer. If other devices could reach it, for example through a container, they could see, change and delete everything. Reconsider before a second user, or before using it on a shared network.

## D5: One link per pair, and a switch that recalculates (2026-12-27)

- Status: accepted
- Problem: if "met" links count, a distance of 6 may not be six handshakes.
- Decision: keep one link per pair, which can be upgraded from "met" to "handshake" and can hold many pieces of evidence. Both kinds count by default. A "handshakes only" switch recalculates everything. Results say "shortest known path".
- Why: the user can always see the strict handshake distance.
- Alternatives: several links per pair, or only hiding "met" links without recalculating.
- Consequences: distances depend on the switch, so they cannot be stored as one fixed number.

## D4: People have a permanent ID (2026-12-27)

- Status: accepted
- Problem: names are not unique. A wrong merge creates a false short path, and a duplicate hides a real one.
- Decision: identify people by a permanent internal ID. Imports show a preview, flag possible duplicates and never merge on name alone. Two entries can be merged by hand.
- Why: this is expensive to fix once real data exists.
- Alternatives: use the name as the identity.
- Consequences: imports need a review step.

## D3: Public sources wait for version two (2026-12-27)

- Status: accepted, but file import is postponed, see D14
- Problem: the owner wants manual entry, file import and automatic collection of famous people. Doing all three at once delays a usable app.
- Decision: the first version has manual entry, file import and sample data. Public sources come in version two.
- Why: the graph should work well before it fills with uncertain links.
- Alternatives: collecting public data from the start, which fills the graph faster but adds many guessed links.
- Consequences: famous people have to be typed in or imported at first.

## D2: Links can be a handshake or a meeting (2026-12-27)

- Status: accepted
- Problem: some settings do not allow a handshake, but people still get to know each other.
- Decision: accept both real handshakes and acquaintances. Evidence is optional.
- Why: requiring a handshake or proof would leave out real connections.
- Alternatives: handshakes only, or proof required for every link.
- Consequences: the two kinds must stay distinguishable. We store the kind separately from the evidence, so a photographed meeting is still documented.

## D1: One local user first, with room to grow (2026-12-27)

- Status: accepted
- Problem: who the first version serves decides whether it needs accounts and hosting.
- Decision: build for the owner on their own computer, in the browser, and also offer a container version through Rancher.
- Why: it is the fastest way to a working graph, and personal contacts stay private.
- Alternatives: accounts for many users, or a public site that only the owner edits.
- Consequences: adding accounts and privacy rules later is real extra work.

## Template

Copy this for each decision:

```markdown
## D1: Short title (YYYY-MM-DD)

- Status: accepted, or replaced by D2
- Problem: what we had to decide
- Decision: what we chose
- Why: the main reasons
- Alternatives: what we did not choose, and why
- Consequences: what gets harder, and what would make us reconsider
```
