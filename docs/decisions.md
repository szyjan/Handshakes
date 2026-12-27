# Decisions

Why we chose things, newest first. When a decision changes, add a new entry and mark the old one as replaced.

## D6: Access protection comes later (2026-12-27)

- Status: accepted
- Problem: the app has no login, so other devices might be able to reach it, above all when it runs as a container.
- Decision: do not work on this in the first versions.
- Why: only the owner uses the app at first.
- Alternatives: restrict access to the owner's computer from the start.
- Consequences: contacts could be visible to other devices on the same network. Reconsider before a second user, or before using it on a shared network.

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

- Status: accepted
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
