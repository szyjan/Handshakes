# Process view

What happens, step by step, and what can run at the same time.

## What can run at the same time

The app is one program that handles many requests at once. These rules keep them from getting in each other's way:

| Kind of work | Runs alongside other work? |
| :- | :- |
| Looking at the graph | Always. It reads a graph in memory that never changes. An edit puts a new graph in its place |
| Searching for a name, opening a person or a link | Always. It reads the database, which can be read while something else is being saved |
| Adding, editing, deleting, merging | One at a time. The next one waits in `GraphStore`. Most take a moment, but a merge first makes a full backup |
| Restoring | Unpacking and checking runs alongside other work. The safety backup and the replacing wait for their turn like any other change |
| Making a backup by hand | Alongside other work. It copies one moment in time |
| Reading an article preview | One at a time, at most 10 seconds each, without holding up anything else |

A merge holds up other changes while it makes its backup, and a restore while it makes its backup and replaces the rows. How long that takes is under [Measured speed](#measured-speed). Looking and searching go on meanwhile.

## Measured speed

Measured with made-up data while the first version was built. How often each test ran, and often on which machine, was not written down, so measure again before relying on a number for a larger graph or another machine.

| What | Data | Time |
| :- | :- | :- |
| Drawing trial with sigma.js 4.1.4, on the owner's computer. Not today's page, which has the night sky look but draws about 1,700 people at most | 10,000 people, 50,000 links | about 100 frames per second |
| Calculating every orbit in a trial in Node.js on a cloud machine. Not the C# backend, see D9 | 10,000 people, 50,000 links | about 3 ms |
| Reading the whole graph again after a change | not written down, probably the 10,000 sample people | about 0.1 seconds |
| Making a backup, about 6 MB | 10,000 people | about 1 second |
| Restoring it | 10,000 people | about 3 seconds |
| Merging two people | 5,000 links each, 1,000 to the same people | about 1 second |
| Adding and restoring a backup in the container, on the owner's computer | a backup of 7.6 MB | about 4 seconds |
| Backup and restore, see D12 | 600 MB of pictures | 3 and 10 seconds |

Orbits and paths are calculated for every request. If that becomes too slow, the latest results can stay in memory, labelled with the center, the switch and a version number that every change raises.

## Starting

```mermaid
flowchart TB
    start(["Start"]) --> temp["Remove unfinished temporary files"]
    temp --> exists{"Is there a database?"}
    exists -->|"no"| upgrade["Create or upgrade the tables"]
    exists -->|"yes, but empty,<br/>and there are backups"| stop(["Stop, and say how to recover"])
    exists -->|"yes"| old{"Does it need<br/>an upgrade?"}
    old -->|"yes"| backup["Make a backup"]
    old -->|"no"| upgrade
    backup --> upgrade
    upgrade --> sample["Add sample people,<br/>if asked to, nobody is there,<br/>and there never were any"]
    sample --> load["Load everyone and all links into memory"]
    load --> ready(["Answer requests"])
```

If any step fails, the app stops with a message instead of starting with half of the data.

## Looking at the graph

```mermaid
sequenceDiagram
    actor Owner
    participant Page
    participant Backend
    participant Memory as Graph in memory

    Owner->>Page: opens the app, or selects someone
    Page->>Backend: center, selected person, switches
    Backend->>Memory: read the current graph once
    Backend->>Backend: work out orbits and the shortest path
    Backend-->>Page: people to draw, counts and the path
    Page-->>Owner: draws the orbits and lights up the path
```

The graph comes from memory alone. Only the photos of the center and the selected person are then read from the database. The backend remembers nothing about the owner's choice, so two tabs can show different centers.

## Changing something

This is the same for adding, editing and deleting people, photos and links.

```mermaid
sequenceDiagram
    actor Owner
    participant Page
    participant Backend
    participant DB as Database
    participant Memory as Graph in memory

    Owner->>Page: saves a change
    Page->>Backend: the change
    Backend->>Backend: from our own page? is every value allowed?
    Note over Backend: waits until no other change is running
    Backend->>DB: start a transaction and make the change
    Backend->>DB: read the new graph
    Backend->>DB: commit
    Backend->>Memory: put the new graph in place
    Backend-->>Page: done
    Page->>Backend: ask for the graph again
    Backend-->>Page: the new graph
```

A transaction is a group of changes that is saved completely or not at all. If anything fails before the commit, both the database and the memory stay as they were. Changes to evidence work the same way, except that the graph in memory does not hold evidence and stays in place.

## Adding people quickly

The quick-add panel adds people one after another, all linked to the same person:

- One name field finds people and adds new ones. If anybody matches, the owner chooses before anything is saved, so a name that is already in the graph is never added again without asking.
- Typing goes on while names are checked and saved, one at a time. One that fails or needs a choice steps aside, and the others go on. A name leaves the panel only when it is dealt with or the owner discards it.
- A "met" link can be upgraded to a handshake here, but a handshake is never lowered. That, and undoing, goes through "Edit".
- If two windows change the same link at the same moment, one change can overwrite the other. "Edit" corrects that.

## Adding an article

```mermaid
sequenceDiagram
    actor Owner
    participant Page
    participant Backend
    participant Site as News website

    Owner->>Page: pastes a web address, asks for a preview
    Page->>Backend: the address
    Backend->>Backend: is this a public website?
    Backend->>Site: get the page, then its picture
    Site-->>Backend: page and picture
    Backend-->>Page: title, website, summary, picture
    Note over Backend: nothing is saved yet
    Page->>Page: make a small new JPEG
    Owner->>Page: corrects the text and saves
    Page->>Backend: the evidence, saved like any other change
```

If the preview fails, the owner can still save the address and fill in the title.

## Merging two people

```mermaid
flowchart TB
    pick(["Owner picks two entries"]) --> preview["Show what will change,<br/>with a fingerprint of the data behind it"]
    preview --> agree{"Does the owner agree?"}
    agree -->|"no"| cancel(["Nothing changes"])
    agree -->|"yes"| wait["Wait for other changes to finish"]
    wait --> same{"Is the fingerprint<br/>still the same?"}
    same -->|"no"| again["Ask the owner to look again"]
    again --> preview
    same -->|"yes"| backup{"Does making a<br/>backup work?"}
    backup -->|"no"| cancel
    backup -->|"yes"| move["Move links and evidence,<br/>check the counts, delete the other entry"]
    move --> ok{"Did all of it work?"}
    ok -->|"no"| undo(["Undo everything"])
    ok -->|"yes"| done(["Merged"])
```

A merge also removes something: the link between the two people with its evidence, the name of the other entry, its description if the kept person has one, both unless the owner copies them over, and its photo if the kept person has one. The preview shows this first. The exact order inside the database is in the [physical data model](../data-model-physical.md#merging-in-the-database).

## Restoring a backup

```mermaid
flowchart TB
    pick(["Owner confirms a restore"]) --> unpack["Unpack into a temporary folder"]
    unpack --> check{"Fingerprint, tables and<br/>every row in order?"}
    check -->|"no"| refuse(["Refuse. Nothing changes"])
    check -->|"yes"| wait["Wait for other changes to finish"]
    wait --> safety{"Does backing up the<br/>current data work?"}
    safety -->|"no"| refuse
    safety -->|"yes"| copy["Replace all rows in one transaction"]
    copy --> ok{"Did all of it work?"}
    ok -->|"no"| undo(["Undo. The current data stays"])
    ok -->|"yes"| memory(["Restored. Memory gets the new graph"])
```

An older backup is upgraded in the temporary folder, as part of the check. The temporary files are removed at the end, also after a failure. If the app is stopped halfway, or another program still holds a file, the next start removes it. The rules are under [Backups](../data-model-physical.md#backups).
