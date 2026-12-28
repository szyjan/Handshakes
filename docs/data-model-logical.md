# Logical data model

What the app remembers and the rules the data must follow, without saying how it is stored. The tables are in [data-model-physical.md](data-model-physical.md). Words such as "link" and "uncharted" are explained in [overview.md](overview.md#words-we-use).

## Diagram

```mermaid
erDiagram
    PERSON ||--o{ LINK : "is one of the two people in"
    LINK ||--o{ EVIDENCE : "is documented by"
    EVIDENCE |o--o| PICTURE : "shows"
    PERSON |o--o| PICTURE : "is shown in"
    PERSON ||--o{ IMPORT_IDENTITY : "is known in files as"
    SOURCE ||--o{ IMPORT_IDENTITY : "uses"
    SOURCE ||--o{ PERSON : "supplied"
    SOURCE ||--o{ LINK : "supplied"
    SOURCE ||--o{ EVIDENCE : "supplied"
    CONTRIBUTOR ||--o{ PERSON : "added"
    CONTRIBUTOR ||--o{ LINK : "added"
    CONTRIBUTOR ||--o{ EVIDENCE : "added"
    CONTRIBUTOR |o--o| PERSON : "is"
```

Each link joins exactly two different people.

## What we store

| Entity | What it is | Facts |
| :- | :- | :- |
| Person | Someone in the graph | name, short description, photo (optional) |
| Link | A connection between two people | the two people, kind: handshake or met |
| Evidence | One item that documents a link | type: note, quote, photo or article, plus the facts listed below |
| Picture | A person's photo, a photo used as evidence, or the preview image of an article | a smaller copy of the image |
| Source | Where data came from | name, kind: typed in, sample or import |
| Import identity | The ID a person has in one source | the source, the ID, the person, the name last imported |
| Contributor | Someone who adds data to the app | display name, and optionally which person in the graph they are |

People, links and evidence also record their source, who added them, when they were added and when they last changed.

### Evidence by type

Every type may also have an event date: when the documented event happened. It can be a full date, a month or just a year.

| Type | Must have | May have |
| :- | :- | :- |
| Note | text | |
| Quote | text | who said it, web address |
| Photo | picture | caption, web address |
| Article | web address | title, site name, summary, preview picture, a quote from the article |

An article can hold its own quote and preview picture. To add more quotes or photos, add more evidence items to the same link.

## Rules

### People

1. A person is identified by a permanent ID, never by name. Two people may have the same name.
2. A person needs a name. Everything else is optional.
3. Deleting a person also deletes their links, the evidence on those links, their photo and their import identities. The app lists this first.

### Links

4. A link joins two different people and has no direction.
5. There is at most one link per pair.
6. A link is a "handshake" or "met". "Met" can be upgraded to "handshake", and a mistake can be corrected back.
7. Deleting a link also deletes its evidence.

### Evidence

8. Each evidence item belongs to one link.
9. The event date is the date of the event itself, not the date an article was published or the evidence was added.
10. A picture belongs to one person or one evidence item, and is deleted with it. A person has at most one photo, and it does not count as evidence.

### Sources and imports

11. Within one source, an ID points to one person. A person can have IDs from many sources, and several from the same source after a merge. If a known ID arrives with a different name than last time, the owner must confirm it is still the same person. Until then, that row and its links are not imported.
12. Importing again adds what is new. It shows differences instead of overwriting them. Deleted people and links show up as new again, and the owner can untick them.
13. Link rows whose two ends are now the same person are skipped and listed.

### Merging two people

14. The owner chooses which person is kept. Their name and description stay unless the owner changes them. If they have no description, the page fills in the one of the other person. It says when a description will not be kept. Their photo stays too. If they have none, they get the other person's photo. If both have one, the preview shows which photo will be removed.
15. Links, import identities and the contributor connection move to the kept person. If both entries belong to different contributors, the merge is refused.
16. If both people were linked to the same third person, one link remains with the evidence of both. If only one was a handshake, that link stays. Otherwise the older one stays, and if both are equally old, the one with the lower ID. It keeps its own source, contributor and dates.
17. A link between the two merged people is removed with its evidence. The preview lists that evidence.
18. A merge happens completely or not at all.

### Contributors

19. In the first version there is one contributor, the owner. This is not a login: it only records who added what.
20. The person connected to the contributor is the main person when the app opens for the first time. Until someone is connected, it is the person with the most links.

## Calculated, not stored

- **Documented or unconfirmed:** a link is documented when it has at least one evidence item.
- **Orbits, distances, paths and uncharted people:** worked out from the links. See D9 in [decisions.md](decisions.md).
- **Main person:** a choice made in the browser, not a fact about the graph.

## Left out for now

These can be added later without changing what is stored today:

- viewing the graph at a point in time, see [the graph through time](#idea-the-graph-through-time)
- the place of a handshake
- several names for one person and "famous" labels
- accounts, passwords and rules on who can see or change what
- a history of every change

## Idea: the graph through time

This is for a later version. It would answer two different questions:

- **What was true?** Were these two people connected in 2015?
- **What did we know?** On 1 March, did we already have evidence for that?

| Needed | Today |
| :- | :- |
| When the evidence was added to the app | Already stored for every evidence item |
| When the event happened | Stored when the owner fills it in |
| Earlier versions of changed or deleted links and evidence | Not stored, and they cannot be recovered later |

Points to settle when we build it:

- An article's publication date is not the date of the event it describes.
- Evidence shows that two people met on a date. We need a rule for whether they count as connected from then on.
- Evidence without an event date can support a link, but cannot place it in time.
