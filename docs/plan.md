# Plan for the first version

The build steps, in order. Scope is in [overview.md](overview.md), reasons are in [decisions.md](decisions.md), progress is in [status.md](status.md).

Every step ends with something the owner can try. A step is finished when its checks pass, the automated tests pass, the code has been reviewed and the docs are up to date. Real contacts stay out of the app until step 6 is finished. Sample data and real data live in separate data folders.

## Steps

### 1. Tools and drawing trial

- Install the .NET 10 SDK and Node.js on D, with package caches on D.
- Draw 10,000 made-up people and about 50,000 links with sigma.js 4: orbits 1 to 6, the distant orbit, changing the center and a lit path. This is throwaway code.
- Try drawing all links, and only those of the center and of the lit path. Also try showing photos on the dots when zoomed in. Record what the app will use, and fix the exact sigma.js version.
- **Result:** sigma.js 4.1.4 stays. Draw only the center's links and the lit path, because all links together look like a tangle. Photos on the dots work. The limit on crowded orbits is for readability, not speed.
- **Check:** on the owner's PC, moving and zooming feels smooth, orbits are readable and the path stands out. If not, try PixiJS.

### 2. Thin working app

- One backend project, one test project, one frontend. Tables for people and links, made-up sample data, types generated from the API description, one command to start and one to test.
- Database changes go through EF Core migrations (numbered upgrade scripts) from the start.
- **Check:** the app starts, shows sample people from the database, and still has them after a restart.

### 3. Orbits and the center

- Orbit calculation, changing the center and the "handshakes only" switch.
- A limit on how many people each orbit draws, with a "showing X of Y" count. The uncharted count, and a switch that shows a limited number of uncharted people as faint dots.
- **Result:** an orbit draws at most 100, 150, 200 or 250 people for orbits 1 to 4, and 300 further out, because inner orbits are shorter. At most 100 uncharted people are drawn. Dots shrink when the window is small or an orbit is full, so that they stay apart.
- **Check:** small hand-made graphs give the expected orbits, including 6, 7 and no path. A crowded sample stays readable.

### 4. Search and lit path

- Search by part of a name, with or without Polish letters. The shortest known path lights up, or the app says no path is known.
- Everyone on the lit path is drawn, even if their orbit is over its limit.
- **Result:** the text is split into words, and a name must have all of them, in any order. Someone on the path takes the place of one other person, so the drawing stays calm. A person found by search is drawn even if they are uncharted.
- **Check:** searching "lodz" finds "Łódź". Known paths light up without gaps, in the crowded sample too.

### 5. Adding and editing

- Add, edit and delete people and links. Upgrade a link from "met" to "handshake". Deleting shows what else will be removed.
- A person just added, edited or found by search is always drawn, even if they are uncharted or their orbit is over its limit.
- **Result:** a change is saved first, and then the whole graph is read again, which takes about 0.1 seconds. On a crowded orbit everyone has a fixed rank, so an edit does not swap the other people who are drawn.
- **Check:** changes show on the graph at once and survive a restart.

### 6. Backup and restore

- One backup file holding the database and its version. From step 7 on, the photos are in the database too. It is made with SQLite's own `VACUUM INTO`, because copying the live file can miss recent changes.
- Restore replaces everything after a confirmation, and upgrades older backups. It first unpacks and checks the backup in a separate folder, then backs up the current data, and only then copies the rows, in one transaction. If anything fails, the current data stays.
- The app also backs up by itself before a database upgrade.
- **Result:** backups are files in the `backups` folder beside the database, and can be downloaded, or added from another computer. With 10,000 people a backup is about 6 MB and takes about a second, and restoring takes about 3 seconds. The rules are under "Backups" in [data-model-physical.md](data-model-physical.md#backups).
- **Check:** back up, delete people, restore, and everything is back. Undo that restore. A damaged backup file is refused and changes nothing.

### 7. Photos and evidence

- An optional photo for each person, shown with their details.
- Pictures are kept in the database, so backups and restores cover them, see D12. The owner can delete backups that are no longer needed.
- Notes, quotes, photos and articles on a link, each with an optional event date (a day, a month or a year). Article previews are fetched once when asked for and then stored.
- **Result:** a link on the lit path or in the list of links opens its evidence. The app keeps a smaller copy of each picture, so the owner keeps the originals. Photos in the HEIC format of iPhones have to be saved as JPEG first, because most browsers cannot open them.
- **Check:** a person's photo and each kind of evidence can be added, opened and removed. A failed preview still saves the link to the article. Backup and restore bring photos back, and a backup made in step 6 still restores.

### 8. Merging two people

- Merge two entries by hand, after a preview of what will change. The app backs up first.
- **Result:** every merge makes its own backup, so that any one can be undone. This is easy to change later. The backups panel can delete all of these backups at once. If anything about the two people changed after the preview, the app asks the owner to look again. With 5,000 links on each side, 1,000 of them to the same people, a merge took about 1 second.
- **Check:** links and evidence end up on the person who is kept, with the right photo. Restoring the backup undoes a wrong merge, along with anything changed since.

### Before step 9: adding people quickly

- A panel that adds people one after another, all linked to the same person. It replaces the form of step 5, which closed after every person and linked the next one to whoever was added last.
- One name field finds people and adds new ones. If anybody matches, the owner chooses before anything is saved. A "met" link can be upgraded here, but a handshake is never lowered.
- Typing goes on while names are checked and saved, one at a time. One that fails or needs a choice steps aside, and the others go on. A name leaves the panel only when it is dealt with or the owner discards it.
- Pasting a list is postponed together with importing files (D14), because it needs the same preview and duplicate check. Undoing goes through "Edit".
- **Result:** the backend and the database did not change. If two windows change the same link at the same moment, one change can overwrite the other. "Edit" corrects that.
- **Check:** ten made-up people can be added without the mouse, all linked to the right person. A name that is already in the graph is never added again without asking.

### 9. Import (postponed)

- The owner postponed importing files, see D14. What was planned is under [Postponed: import](#postponed-import).

### 10. Container

- The same app in a container on Rancher, with its data in a named volume (storage that Rancher manages, now on D).
- The port is published on `127.0.0.1` only. Without a login, any other device that reaches the app could change the graph, see D6.
- The container has its own copy of the data. The direct app holds the main copy.
- **Result:** `container.cmd` builds, starts, updates and stops it at http://localhost:5081. How to use it is in [overview.md](overview.md#container), the reasons are in D15. On the owner's PC, a sample backup of 7.6 MB went in and was restored in about 4 seconds, and other addresses of the PC refused the connection. The build cache was 2.7 GB after the first build.
- **Check:** restore a backup into the container, recreate the container, and everything is still there. On the owner's PC, another device cannot connect to port 5081 at all. Any answer, also an error page, means that the app is exposed.

### 11. Final check

- Go through "Done when" in the overview together, on the owner's PC.
- **Result:** every item worked on the owner's PC, in the app and in the container, with 10,000 made-up people. The small things found on the way are fixed. The owner accepted the first version on 2026-12-28.

## Data

- What is stored, and the rules for links, evidence and merging, are in [data-model-logical.md](data-model-logical.md). The tables are in [data-model-physical.md](data-model-physical.md).

## Paths

- Only people and links are stored. Orbits and paths are calculated in memory.
- The frontend sends the center and the switch with each request, so two browser tabs do not affect each other.
- Orbits are calculated again for every request, because this takes only a few milliseconds. If that becomes too slow, the backend may keep the latest results in memory, labelled with the center, the switch and a graph version number that every change raises.
- When several paths are equally short, the app picks the one with the most handshakes, then compares IDs in order from the center, and says that others exist.
- The database is written first. The copy in memory changes only after that succeeds.

## Postponed: import

Not part of the first version, see D14. This is what was agreed, for when it is built.

- CSV import with a preview and duplicate warnings. For each possible duplicate, the owner picks "same person" or "new person". It accepts commas or semicolons and the text encodings Excel uses. The app backs up first.
- An import has one file for people and one for links. Every person row has an ID, and link rows use those IDs.
- The owner picks or names the source in the preview, so renaming a file does not create copies.
- Merging moves the import identities too. A test fails until it does.
- Reading, checking and previewing the file happen before the change is saved, so that other edits do not have to wait for them. Time the saving with 10,000 people and 50,000 links.
- **Check:** use a file saved from the owner's Excel. Importing it twice changes nothing the second time, even after a merge. Two people with the same name stay separate.
