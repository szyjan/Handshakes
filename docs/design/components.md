# Component view

Which parts the app is made of, and which part uses which. An arrow means "uses".

## The whole app

```mermaid
flowchart LR
    owner(["Owner"])
    subgraph pc["The owner's computer"]
        page["Page in the browser<br/>React, sigma.js"]
        backend["Backend<br/>ASP.NET Core"]
        db[("SQLite database<br/>with pictures")]
        backups[("Backup files")]
    end
    web["News websites"]

    owner --> page
    page -->|"JSON over HTTP"| backend
    backend --> db
    backend --> backups
    backend -->|"article previews only"| web
```

The backend also serves the page itself, so there is one program and one address.

## Backend

Everything is in one project, `src/Handshakes.Api`. Each folder has one job.

```mermaid
flowchart TB
    guard["WebsiteGuard<br/>refuses changes from other websites"]
    subgraph features["Features: the addresses the page calls"]
        read["PeopleEndpoints<br/>GraphEndpoints"]
        edit["EditEndpoints<br/>EvidenceEndpoints"]
        merge["MergeEndpoints<br/>Merge"]
        back["BackupEndpoints"]
    end
    rules["Input rules<br/>PersonText, PersonId,<br/>EvidenceRules, PlainJpeg"]
    subgraph graphs["Graph: orbits and paths"]
        store["GraphStore<br/>one change at a time"]
        memory["PeopleGraph<br/>everyone and all links, in memory"]
        calc["Orbits, ShortestPath"]
    end
    preview["Preview<br/>ArticlePreviews, PublicWeb"]
    backup["Backup<br/>BackupStore, BackupDatabase, BackupFile"]
    data["Data<br/>HandshakesDb, Storage"]
    db[("SQLite")]
    files[("Backup files")]

    guard --> features
    features --> rules
    read --> store
    read --> calc
    read --> data
    edit --> data
    edit --> store
    edit --> preview
    merge --> data
    merge --> store
    merge --> backup
    back --> backup
    back --> store
    preview --> rules
    calc --> memory
    store --> memory
    store --> data
    backup --> store
    backup --> rules
    backup --> data
    backup --> files
    data --> db
```

| Part | Job | Must stay true |
| :- | :- | :- |
| `WebsiteGuard` | Refuses changes that come from other websites, and adds the security headers | Runs before any page, picture or data is served |
| `Features` | Reads a request, checks it, and answers | Reading may use `Data` directly. Every change to people, links, evidence or pictures goes through `GraphStore` |
| `Graph` | Keeps the graph in memory, and works out orbits and paths | The database is saved first, and memory follows |
| `Data` | The tables, the connection and the upgrades at the start | Search names always follow names |
| `Backup` | Makes, checks, lists and restores backups | Knows every table that holds data |
| `Preview` | Reads the title, summary and picture of an article | The only part that goes to the internet |
| `Sample` | Fills an empty database with made-up people, if asked to | Never runs on the owner's own data |

Some arrows are left out above to keep the picture readable. `Backup` also uses `EvidenceEndpoints` for the rules on pictures, and `PeopleGraph` reads itself from `Data`. `Storage` asks `BackupStore` for a backup before it upgrades the database, and `HandshakesDb` takes the allowed text lengths from `EvidenceRules`.

## Frontend

Everything is in `web/src`. `App` holds what is chosen, and shows one panel at a time beside the graph.

```mermaid
flowchart TB
    app["App<br/>what is chosen, and which panel is open"]
    main["mainPerson<br/>page address and browser storage"]
    panels["Side panel<br/>PersonSearch, PathDetails,<br/>AddPerson, EditPerson, MergePeople,<br/>LinkEvidence, EvidenceForm, Backups"]
    subgraph drawing["graph: the picture"]
        canvas["GraphCanvas"]
        draw["drawing, layout, names,<br/>background, star"]
        sigma["sigma.js, graphology"]
    end
    picture["picture<br/>makes small JPEGs"]
    client["api/client"]
    schema["api/schema<br/>types made from the backend"]
    backend["Backend"]

    app --> main
    app --> panels
    app --> canvas
    app --> client
    canvas --> draw --> sigma
    panels --> client
    panels --> picture
    client --> schema
    client -->|"/api"| backend
```

- Only `api/client` calls the backend with data. Pictures and backup downloads are the exceptions: the browser loads those directly from their address.
- `api/schema` is generated from the backend's description of itself, `web/api/handshakes.json`. If the two sides stop matching, the frontend no longer builds.

## Planned

| Part | Step in the [plan](../plan.md) | Touches |
| :- | :- | :- |
| Import from CSV, and perhaps from LinkedIn and Facebook exports | 9 | A new part in Features, a new panel, the `ImportIdentities` table, Merge and Backup |
| Container | 10 | Nothing inside the app, see [infrastructure](infrastructure.md) |
