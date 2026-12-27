# Plan for the first version

The build steps, in order. Scope is in [overview.md](overview.md), reasons are in [decisions.md](decisions.md), progress is in [status.md](status.md).

Every step ends with something the owner can try. A step is finished when its checks pass, the automated tests pass, the code has been reviewed and the docs are up to date. Real contacts stay out of the app until step 6 is finished. Sample data and real data live in separate data folders.

## Steps

### 1. Tools and drawing trial

- Install the .NET 10 SDK and Node.js on D, with package caches on D.
- Draw 10,000 made-up people and about 50,000 links with sigma.js 4: orbits 1 to 6, the distant orbit, changing the main person and a lit path. This is throwaway code.
- Try drawing all links, and only those of the main person and the lit path. Record which one the app uses, and fix the exact sigma.js version.
- **Check:** on the owner's PC, moving and zooming feels smooth, orbits are readable and the path stands out. If not, try PixiJS.

### 2. Thin working app

- One backend project, one test project, one frontend. Tables for people and links, made-up sample data, types generated from the API description, one command to start and one to test.
- Database changes go through EF Core migrations (numbered upgrade scripts) from the start.
- **Check:** the app starts, shows sample people from the database, and still has them after a restart.

### 3. Orbits and main person

- Orbit calculation, changing the main person and the "handshakes only" switch.
- A limit on how many people each orbit draws, with a "showing X of Y" count. The uncharted count, and a switch that shows a limited number of uncharted people as faint dots.
- **Check:** small hand-made graphs give the expected orbits, including 6, 7 and no path. A crowded sample stays readable.

### 4. Search and lit path

- Search by part of a name, with or without Polish letters. The shortest known path lights up, or the app says no path is known.
- Everyone on the lit path is drawn, even if their orbit is over its limit.
- **Check:** searching "lodz" finds "Łódź". Known paths light up without gaps, in the crowded sample too.

### 5. Adding and editing

- Add, edit and delete people and links. Upgrade a link from "met" to "handshake". Deleting shows what else will be removed.
- A person just added, edited or found by search is always drawn, even if they are uncharted or their orbit is over its limit.
- **Check:** changes show on the graph at once and survive a restart.

### 6. Backup and restore

- One backup file holding the database, photos and the database version. It uses SQLite's own backup function, because copying the live file can miss recent changes.
- Restore replaces everything after a confirmation, and upgrades older backups. It first backs up the current data, then checks the chosen backup in a separate folder, and only then swaps it in. If anything fails, the current data stays.
- The app also backs up by itself before a database upgrade.
- **Check:** back up, delete people, restore, and everything is back. Undo that restore. A damaged backup file is refused and changes nothing.

### 7. Evidence

- Notes, quotes, photos and articles on a link. Article previews are fetched once when asked for and then stored.
- **Check:** each kind can be added, opened and removed. A failed preview still saves the link to the article. Backup and restore bring photos back, and a backup made in step 6 still restores.

### 8. Merging two people

- Merge two entries by hand, after a preview of what will change. The app backs up first.
- **Check:** links and evidence end up on the person who is kept. Restoring the backup undoes a wrong merge, along with anything changed since.

### 9. Import

- CSV import with a preview and duplicate warnings. For each possible duplicate, the owner picks "same person" or "new person". It accepts commas or semicolons and the text encodings Excel uses. The app backs up first.
- **Check:** use a file saved from the owner's Excel. Importing it twice changes nothing the second time, even after a merge. Two people with the same name stay separate.

### 10. Container

- The same app in a container on Rancher, with its data in a named volume (storage that Rancher manages, now on D).
- The container has its own copy of the data. The direct app holds the main copy.
- **Check:** restore a backup into the container, recreate the container, and everything is still there.

### 11. Final check

- Go through "Done when" in the overview together, on the owner's PC.

## Data rules

- **Person:** permanent ID, name, short description, source, added by, dates.
- **Import identity:** a source name and the ID used in that file, pointing to a person. One person can have several.
- **Link:** permanent ID, two different people, kind, source, added by, dates. The database allows one link per pair.
- **Evidence:** permanent ID, link, type (note, quote, photo, article), text, address, preview, photo file name, source, added by, dates.
- **Merge:** links, evidence and import identities move to the person who is kept. If both were linked to the same person, one link remains, "handshake" wins, and it keeps all the evidence. A link between the two merged people is removed. The preview names any evidence that would go with it.
- **Import file:** one file for people and one for links. Every person row has an ID, and link rows use those IDs. The owner picks or names the source in the preview, so renaming a file does not create copies. Link rows whose two ends are now the same person are skipped and listed. Importing again adds what is new, and shows differences from what is in the app instead of overwriting them.

## Paths

- Only people and links are stored. Orbits and paths are calculated in memory.
- The frontend sends the main person and the switch with each request, so two browser tabs do not affect each other.
- The backend may keep the latest results in memory, labelled with the main person, the switch and a graph version number. Any change to people or links raises the version, so old results are never reused.
- When several paths are equally short, the app picks the one with the most handshakes, then compares IDs in order from the main person, and says that others exist.
- The database is written first. The copy in memory changes only after that succeeds.
