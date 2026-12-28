# Overview

What we are building and how it fits together today. Reasons are in [decisions.md](decisions.md), what comes next is in [status.md](status.md), and ideas for later are in [ideas.md](ideas.md).

## What Handshakes is

An app for exploring the theory that any two people on earth are at most about six handshakes apart. It shows people as a graph around one person, the center, finds the shortest path to anyone else, and keeps the evidence for each link.

## Who it is for

So far one user, the owner, on their own computer. The goal is for several users to share one graph (D7).

The design target is about 10,000 people. Tests assume about 50,000 links between them.

## What it does today

- One person as the center, other people on orbits 1 to 6, and people seven or more links away on a shared distant orbit. The graph can be centered on anyone.
- People with no known path to the center are "uncharted" and stay off the orbits.
- Search for a person by part of their name, with the shortest path to them lighting up like a constellation. A switch decides whether the light runs along the path or the whole path appears at once, and the browser remembers it.
- Adding, editing and deleting people and links by hand, many in a row if needed, with an optional photo for each person.
- Notes, quotes, photos and news articles with a preview on each link, each with an optional date of the event.
- Merging two entries that turn out to be the same person.
- A "handshakes only" switch that hides "met" links and recalculates orbits, paths and uncharted people.
- Backups of everything, made by hand or by the app itself before a restore, an upgrade or a merge, that can be put back.
- Made-up sample data.
- Running in the browser from the owner's computer, directly or as a container (the app packed with everything it needs to run).

It does not have:

- Login, accounts or sharing. Other devices must not be able to reach it, see the [security view](design/security.md).
- Importing people and links from a file (D14), or collecting famous people from public sources (D3).
- Support for photos in the HEIC format of iPhones. They have to be saved as JPEG first, because most browsers cannot open them.

## What the graph shows

- **Lines:** only the links of the center and the lit path are drawn. All links together look like a tangle.
- **Crowded orbits:** orbits 1 to 4 draw at most 100, 150, 200 and 250 people, and the ones further out 300, with a count of how many there are. The limit is for readability, not speed. Everyone has a fixed rank that decides who is drawn, so an edit does not swap the others.
- **Uncharted people:** hidden by default, with a count. A switch shows at most 100 of them as faint dots outside the orbits.
- **Always drawn:** everyone on the lit path, and the person who was just searched for, added or edited, even if they are uncharted or their orbit is full. On a full orbit they take the place of somebody else.
- **Search:** the text is split into words, and a name must have all of them, in any order. Capital letters and accents do not matter, so "lodz" finds "Łódź".
- **Equally short paths:** the app picks the one with the most handshakes, then compares IDs in order from the center, and says that others exist.

## Parts

| Part | Job | Built with |
| :- | :- | :- |
| Frontend | What people see and click | React, TypeScript, Vite, sigma.js |
| Backend | Rules, path search, data and the interface the frontend talks to | ASP.NET Core on .NET 10, EF Core |
| Storage | People, links and evidence | One SQLite file, which also holds the photos |

## How the parts work together

The frontend asks the backend for orbits, paths and details. The backend keeps all names and links in memory to calculate orbits and paths quickly, and SQLite holds the lasting copy. Searching for a name reads SQLite. The ID of the center is part of the page address, so every browser tab has its own. The backend also serves the finished frontend, so there is one address to open. The reasons are in D8 and D9 of [decisions.md](decisions.md), and the stored data is described in the [logical](data-model-logical.md) and [physical](data-model-physical.md) data models. The [design documents](design/README.md) show all of this in diagrams.

## Words we use

- **Center**: the person in the middle of the graph, whom the orbits are drawn around. The code, the API and the page address call this person "main", from its earlier name "main person".
- **Link**: a connection between two people. There is at most one per pair, and it has no direction. Its kind is "handshake" or "met", and "met" can be upgraded to "handshake".
- **Orbit**: a ring of people who are the same number of links from the center.
- **Distant orbit**: the shared outer ring for people seven or more links from the center.
- **Uncharted**: people with no known path to the center. This can change when the center changes.
- **Path**: the shortest known chain of links between two people. The app says "shortest known path", because a missing link can hide a shorter one.
- **Contributor**: someone who adds data to the app. So far, only the owner.
- **Evidence**: a note, quote, photo or article attached to a link.
- **Documented / unconfirmed**: whether a link has evidence. This is separate from its kind.

## Your own data

`start.cmd` normally opens the sample people. For your own contacts, add this line to `local-env.cmd` in the repository folder, with a folder outside the repository, and start the app again:

```bat
set "Handshakes__DataFolder=D:\path\to\your\folder"
```

The app then starts empty. Remove the line to see the sample people again. The two never mix, and each has its own backups. Never run the app and the container on the same data.

## Container

A container is the app packed with everything it needs to run. It needs Rancher Desktop, set to the engine "dockerd (moby)", and Node.js to find the time zone of the computer. In the repository folder:

- `container.cmd` starts it at http://localhost:5081. The first time, it also builds it, which takes a few minutes.
- `container.cmd update` builds it again from the current code, with the newest security updates. Do this after getting new code, and about once a month.
- `container.cmd stop` stops it.

It starts empty, and its data is separate from `start.cmd`. The app started with `start.cmd`, with [your own data folder](#your-own-data), is the everyday version and holds the main copy. To copy your data into it, download a backup from the app at http://localhost:5080, then add and restore it at http://localhost:5081.

The data is in the volume `handshakes-data`, together with the backups made there. So download the backups you want to keep. A factory reset of Rancher Desktop deletes the volume, and so does `docker volume prune --all` when the container has been removed.

If the database in the container is damaged, the app no longer starts. Copy the backups out first, then start with a new volume. In the repository folder, with a folder of your choice:

```bat
docker compose cp app:/data/backups D:\path\to\your\folder
```

Open that folder and check that the backups are there. **The next commands delete everything in the container, including its backups:**

```bat
docker compose down
docker volume rm handshakes-data
container.cmd
```

Then add and restore the newest good backup on the page.

Builds leave files behind that make later builds faster, about 3 GB after the first one. `docker builder prune` removes them if they take too much space.
