# Overview

What we are building and how it fits together today. Reasons are in [decisions.md](decisions.md), progress is in [status.md](status.md).

## What Handshakes is

An app for exploring the theory that any two people on earth are at most about six handshakes apart. It shows people as a graph around one person, the center, finds the shortest path to anyone else, and keeps the evidence for each link.

## Who it is for

One user, the owner, in the first version. The goal is for several users to share one graph eventually.

## First version

Included:

- One person as the center, other people on orbits 1 to 6, and people seven or more links away on a shared distant orbit. Orbits 1 to 6 fit the six handshakes theory. The graph can be centered on anyone.
- People with no known path to the center are "uncharted" and stay off the orbits.
- Search for a person by part of their name, with or without accents, with the shortest path to them lighting up like a constellation. A switch decides whether the light runs along the path or the whole path appears at once, and the browser remembers it.
- Adding and editing people and links by hand, many in a row if needed, with an optional photo for each person.
- Merging two entries that turn out to be the same person.
- A "handshakes only" switch that hides "met" links and recalculates orbits, paths and uncharted people.
- Backups of everything, made by hand or by the app itself before a restore, an upgrade or a merge, that can be put back.
- Made-up sample data.
- Notes, quotes, photos and news articles with a preview on each link, each with an optional date of the event.
- Running in the browser from the owner's computer, and also as a container (the app packed with everything it needs to run) through Rancher.

Not included:

- Importing people and links from a file. This is postponed, see D14.
- Collecting famous people from public sources. This is planned for version two.
- Several users, accounts, sharing and putting the app online.
- Protection against access from other devices. This must be solved before anyone else uses the app.

Done when the owner can:

- change the center and see the orbits rearrange
- search for a name and see the path light up, or be told that no path is known
- open a link and see its evidence
- restart the app, including its container, and find everything still there

## Your own data

`start.cmd` normally opens the sample people. For your own contacts, add this line to `local-env.cmd` in the repository folder, with a folder outside the repository, and start the app again:

```bat
set "Handshakes__DataFolder=D:\path\to\your\folder"
```

The app then starts empty. Remove the line to see the sample people again. The two never mix, and each has its own backups.

## Container

A container is the app packed with everything it needs to run. It needs Rancher Desktop, set to the engine "dockerd (moby)", and Node.js to find the time zone of the computer. In the repository folder:

- `container.cmd` starts it at http://localhost:5081. The first time, it also builds it, which takes a few minutes.
- `container.cmd update` builds it again from the current code, with the newest security updates. Do this after getting new code, and about once a month.
- `container.cmd stop` stops it.

It starts empty, and its data is separate from `start.cmd`. To copy your data into it, download a backup from the app at http://localhost:5080, then add and restore it at http://localhost:5081.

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

Builds leave files behind that make later builds faster. `docker builder prune` removes them if they take too much space.

## Ideas for later

Not planned yet, but the design should not block them.

- **Importing files.** People and links from a spreadsheet, with a preview that flags possible duplicates. The details are in [plan.md](plan.md#postponed-import).

- **The graph through time.** Check whether two people were connected at a given time, based on evidence. Each evidence item already has room for two dates: when the event happened, and when the evidence was added to the app. That separates what was true from what we knew, and when. The effect on the data is described in the [logical data model](data-model-logical.md#idea-the-graph-through-time).

- **More night sky.** The graph already looks like a night sky, with people as stars and paths as constellations. It could go further:
  - Stars that twinkle, rays on bright stars, and specks that shift a little when you move the graph.
  - Each star on a path flares up as the light reaches it.
  - The side panel in the same style.
  - A choice of looks, such as a calmer one for long work.

- **A more organized page.** The side panel grew one feature at a time. Choose guidelines for a clear and usable page, organize the panel by them, and check every feature against them.

## Assumptions

Proposed to the owner and not objected to. Cheap to change until they are built.

- Uncharted people are hidden by default. The app shows how many there are, and a switch shows a limited number of them as faint dots outside the orbits. Search still finds all of them. An uncharted person joins an orbit as soon as a path is added.
- The app running directly on the computer is the everyday version. It never runs at the same time as the container on the same data.
- The app needs a backup and restore feature that covers both the database and photos.
- Build order: the direct app first, the container last.
- The design target is about 10,000 people. Crowded orbits show only some people at once.
- Each person and link records where it came from and who added it, so more users and sources can be added later.
- "Rancher" means Rancher Desktop on the owner's Windows computer.

## Parts

| Part | Job | Built with |
| :- | :- | :- |
| Frontend | What people see and click | React, TypeScript, Vite, sigma.js |
| Backend | Rules, path search, data and the interface the frontend talks to | ASP.NET Core on .NET 10, EF Core |
| Storage | People, links and evidence | One SQLite file, which also holds the photos |

## How the parts work together

The frontend asks the backend for orbits, paths and details. The backend keeps all names and links in memory to calculate orbits and paths quickly, and SQLite holds the lasting copy. Searching for a name reads SQLite. The ID of the center is part of the page address, so every browser tab has its own. The backend also serves the finished frontend, so there is one address to open. The reasons are in D8 and D9 of [decisions.md](decisions.md), the build steps are in [plan.md](plan.md), and the stored data is described in the [logical](data-model-logical.md) and [physical](data-model-physical.md) data models. The [design documents](design/README.md) show all of this in diagrams.

## Words we use

- **Center**: the person in the middle of the graph, whom the orbits are drawn around. The code, the API and the page address call this person "main", from its earlier name "main person".
- **Link**: a connection between two people. There is at most one per pair, and it has no direction. Its kind is "handshake" or "met", and "met" can be upgraded to "handshake".
- **Orbit**: a ring of people who are the same number of links from the center.
- **Distant orbit**: the shared outer ring for people seven or more links from the center.
- **Uncharted**: people with no known path to the center. This can change when the center changes.
- **Path**: the shortest known chain of links between two people. The app says "shortest known path", because a missing link can hide a shorter one.
- **Contributor**: someone who adds data to the app. In the first version, only the owner.
- **Evidence**: a note, quote, photo or article attached to a link.
- **Documented / unconfirmed**: whether a link has evidence. This is separate from its kind.
