# Ideas for later

Not planned yet, but the design should not block them. Read the part you need when work on it starts.

## Importing files

People and links from a spreadsheet. The owner postponed it, see D14 in [decisions.md](decisions.md). This is what was agreed:

- CSV import with a preview and duplicate warnings. For each possible duplicate, the owner picks "same person" or "new person". It accepts commas or semicolons and the text encodings Excel uses. The app backs up first.
- An import has one file for people and one for links. Every person row has an ID, and link rows use those IDs.
- The owner picks or names the source in the preview, so renaming a file does not create copies.
- The rules are under "Sources and imports" in [data-model-logical.md](data-model-logical.md#sources-and-imports), and the `ImportIdentities` table is in [data-model-physical.md](data-model-physical.md#importidentities).
- Merging moves the import identities too. Write a test that fails until it does.
- Reading, checking and previewing the file happen before the change is saved, so that other edits do not have to wait for them. Time the saving with 10,000 people and 50,000 links.
- Pasting a list of names into the quick-add panel needs the same preview and duplicate check, so it belongs here.
- **Check:** use a file saved from the owner's Excel. Importing it twice changes nothing the second time, even after a merge. Two people with the same name stay separate.

## Famous people from public sources

Collecting them automatically was meant for version two, see D3. The links would be less certain than those typed in by hand. Which sources to use is open.

## The graph through time

This would answer two different questions:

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

## More night sky

The graph already looks like a night sky, with people as stars and paths as constellations. It could go further:

- Stars that twinkle, rays on bright stars, and specks that shift a little when you move the graph.
- Each star on a path flares up as the light reaches it.
- Photos on the stars when zoomed in. The drawing trial showed that sigma.js can do this.
- The side panel in the same style.
- A choice of looks, such as a calmer one for long work.

## A more organized page

The side panel grew one feature at a time. Choose guidelines for a clear and usable page, organize the panel by them, and check every feature against them.
