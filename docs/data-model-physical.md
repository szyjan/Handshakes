# Physical data model

How the data is stored: one SQLite database file, and a folder of pictures beside it. What the data means, and the rules behind it, are in [data-model-logical.md](data-model-logical.md).

People, Links, Sources and Contributors are built. Their exact definition is in the EF Core migrations in `src/Handshakes.Api/Data/Migrations`, and this page must match it. Evidence, Pictures, ImportIdentities and `People.PictureId` are still a design, and arrive with the [plan](plan.md) step that needs them.

## Diagram

```mermaid
erDiagram
    People ||--o{ Links : "PersonAId, PersonBId"
    Links ||--o{ Evidence : LinkId
    Pictures |o--o| Evidence : PictureId
    Pictures |o--o| People : PictureId
    People ||--o{ ImportIdentities : PersonId
    Sources ||--o{ ImportIdentities : SourceId
    Sources ||--o{ People : SourceId
    Sources ||--o{ Links : SourceId
    Sources ||--o{ Evidence : SourceId
    Contributors ||--o{ People : AddedById
    Contributors ||--o{ Links : AddedById
    Contributors ||--o{ Evidence : AddedById
    People |o--o| Contributors : PersonId
```

## Storage conventions

| Kind of value | Stored as | Why |
| :- | :- | :- |
| ID | `TEXT`, a UUID version 7 made by the backend | Unique without asking the database, so data can later come from several places |
| Date and time | `TEXT`, always UTC, using C# `DateTime` | EF Core cannot sort or compare `DateTimeOffset` values inside SQLite. The backend marks dates as UTC when reading them, so the browser shows the right local time |
| Event date | `TEXT`: `2015`, `2015-06` or `2015-06-14` | Shows how exact the date is, without inventing a month or day. No time zone, because it is a calendar date |
| Kind and type | `TEXT` with a fixed list of allowed words | Readable when the file is opened directly |

All IDs are written by the backend in one text format, including upper or lower case, because the order of a pair is compared as text.

## Tables

`NULL` means the value may be missing. Every other column is required.

### People

| Column | Type | Notes |
| :- | :- | :- |
| Id | TEXT | primary key |
| Name | TEXT | not blank |
| SearchName | TEXT | the name in lower case without accents, "Łódź" becomes "lodz" |
| Description | TEXT NULL | |
| PictureId | TEXT NULL | the person's photo, points to Pictures |
| SourceId, AddedById | TEXT | point to Sources and Contributors |
| CreatedAt, UpdatedAt | TEXT | |

### Links

| Column | Type | Notes |
| :- | :- | :- |
| Id | TEXT | primary key |
| PersonAId, PersonBId | TEXT | point to People, and PersonAId always sorts before PersonBId |
| Kind | TEXT | `handshake` or `met` |
| SourceId, AddedById | TEXT | as above |
| CreatedAt, UpdatedAt | TEXT | |

### Evidence

One table for all four types, with a check that each type has what it needs.

| Column | Type | Notes |
| :- | :- | :- |
| Id | TEXT | primary key |
| LinkId | TEXT | points to Links |
| Type | TEXT | `note`, `quote`, `photo` or `article` |
| Text | TEXT NULL | the note, the quote, the caption, or a quote from the article |
| QuotedPerson | TEXT NULL | who said the quote, as plain text |
| EventDate | TEXT NULL | when the documented event happened |
| Url | TEXT NULL | web address |
| Title, SiteName, Summary | TEXT NULL | article preview |
| PreviewFetchedAt | TEXT NULL | empty if no preview was fetched |
| PictureId | TEXT NULL | points to Pictures |
| SourceId, AddedById | TEXT | as above |
| CreatedAt, UpdatedAt | TEXT | |

### Pictures

| Column | Type | Notes |
| :- | :- | :- |
| Id | TEXT | primary key |
| FileName | TEXT | made by the app from the ID, never the original file name |
| ContentType | TEXT | `image/jpeg`, `image/png` or `image/webp` |
| ByteSize | INTEGER | |
| Sha256 | TEXT | a fingerprint of the file, used to check backups |
| CreatedAt | TEXT | |

### Sources

| Column | Type | Notes |
| :- | :- | :- |
| Id | TEXT | primary key |
| Name | TEXT | unique, ignoring case for the letters A to Z |
| Kind | TEXT | `manual`, `sample` or `import` |
| CreatedAt | TEXT | |

### ImportIdentities

| Column | Type | Notes |
| :- | :- | :- |
| SourceId, ExternalId | TEXT | primary key together |
| PersonId | TEXT | points to People |
| ImportedName | TEXT | the name last imported for this ID, used to notice reused IDs |

### Contributors

| Column | Type | Notes |
| :- | :- | :- |
| Id | TEXT | primary key |
| DisplayName | TEXT | |
| PersonId | TEXT NULL | points to People, and each person is used at most once |
| CreatedAt | TEXT | |

EF Core also keeps its own table, `__EFMigrationsHistory`, which records the database version.

## Rules the database enforces

```sql
-- Links: two different people, one link per pair
CHECK (PersonAId < PersonBId)
UNIQUE (PersonAId, PersonBId)
CHECK (Kind IN ('handshake', 'met'))

-- Evidence: each type has what it needs
CHECK (
     (Type = 'note'    AND Text IS NOT NULL)
  OR (Type = 'quote'   AND Text IS NOT NULL)
  OR (Type = 'photo'   AND PictureId IS NOT NULL)
  OR (Type = 'article' AND Url IS NOT NULL)
)

-- Evidence: the event date is a year, a month or a day
-- GLOB must match the whole value. The length check catches a hidden zero character, where GLOB stops reading
CHECK (
  EventDate IS NULL OR (
    length(CAST(EventDate AS BLOB)) IN (4, 7, 10)
    AND (
         EventDate GLOB '[0-9][0-9][0-9][0-9]'
      OR EventDate GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]'
      OR EventDate GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]'
    )
  )
)

-- People and Evidence: a picture is used once in each table
UNIQUE (PictureId)
```

| When this is deleted | The database does this |
| :- | :- |
| Person | deletes their links and import identities, and clears `Contributors.PersonId` |
| Link | deletes its evidence |
| Source, contributor or picture still in use | refuses |

SQLite only enforces links between tables when foreign keys are switched on, so the connection string always sets `Foreign Keys=True`.

## Rules the backend enforces

- **Pair order:** the backend sorts the two IDs before saving a link.
- **Merging:** done in one transaction, which means all of it is saved or none of it. The order is in [Merging in the database](#merging-in-the-database).
- **Pictures:** the backend deletes the picture row and file when the person or evidence using them goes. It also makes sure that a person and an evidence item never share a picture, which the database cannot check across two tables. It writes a new file before saving the row, and deletes a file only after the database change is saved. Startup never deletes pictures. It moves files that no row uses to `pictures-unused`, and moves nothing if the database is new or any picture file is missing. The owner can empty that folder.
- **Event date:** must be a real calendar date and not in the future. The database only checks its shape.
- **One change at a time:** each change is one transaction. The new graph for the memory is read inside it, and replaces the old one right after saving. If anything fails, both stay as they were.
- **Names and descriptions:** one line of text, at most 200 and 300 characters, without spaces around it. A name needs at least one letter or digit. Line breaks, other control characters, damaged characters and characters that force a direction on the text after them are refused.
- **Search name:** updated whenever the name changes. The letter "ł" needs its own rule, because removing accents does not turn it into "l".

## Checking input safely

- **Prefer a real parser to a pattern.** Dates go through `DateOnly.TryParseExact`, IDs through `Guid.TryParseExact` with a length check, because it ignores spaces and line breaks around the ID, and web addresses through `Uri.TryCreate`. Only `http` and `https` addresses are accepted.
- **Requests are read strictly.** A missing, misspelled or unknown field is refused, so that it cannot quietly erase something. Requests to add or change people and links have at most 16 KB.
- **If a regular expression is needed, it must match the whole value.** Use `\A` and `\z` in C#. Do not use `$` or `\Z`, because both accept a line break at the end. In TypeScript, use `^` and `$` without the `m` flag. Use `[0-9]` instead of `\d`, which in C# also accepts digits from other scripts. In C#, set a time limit or use `RegexOptions.NonBacktracking`.
- **Patterns are not the protection against injection.** SQL always gets its values as parameters, never by joining text. The frontend shows stored text as text, never as HTML.
- **Tests** try each check with a line break at the start and end, extra text on both sides, a zero character and an SQL fragment.

## Merging in the database

1. Delete the link between the two people, if there is one.
2. For each third person linked to both, choose the link that stays (the handshake if only one is, otherwise the older), move the evidence to it, and delete the other link.
3. Point the remaining links to the kept person, and put each pair in the right order again.
4. Move import identities and the contributor connection. If the kept person has no photo, clear it on the other person first and then move it over.
5. Delete the other person.

## Indexes

An index is a sorted lookup list that makes searching fast.

| Index | Used for |
| :- | :- |
| Links (PersonAId, PersonBId), unique | one link per pair, and links of a person |
| Links (PersonBId) | links of a person, from the other side |
| Evidence (LinkId) | opening a link, and counting its evidence |
| Evidence (PictureId), unique | one evidence item per picture |
| People (PictureId), unique | one person per picture |
| ImportIdentities (PersonId) | merging and deleting |
| Contributors (PersonId), unique | one contributor per person |

EF Core also adds an index for each column that points to Sources or Contributors.

There is no index on `SearchName`, because searching for part of a name has to read every name anyway. That is fast enough for about 10,000 people.

## Files

```text
<data folder>/
  handshakes.db
  pictures/<picture ID>.jpg
  pictures-unused/
  backups/handshakes-<date>-<time>-<reason>.zip
  handshakes-temp/
```

While the app runs, SQLite also keeps `handshakes.db-wal` and `handshakes.db-shm` here. They are part of the database, so never copy the `.db` file alone. Use the app's backup instead.

The data folder is set in the configuration, and never sits inside the repository.

## Backups

A backup is a zip file with two entries:

| Entry | Holds |
| :- | :- |
| `backup.json` | the format number (now 1), when and why it was made, the newest migration, the number of people and links, and the SHA-256 fingerprint of the database |
| `handshakes.db` | a copy made by `VACUUM INTO`. It has the newest changes, and no remains of deleted rows |

- **Not encrypted:** a backup holds all contacts, also people who were deleted later. The app never deletes one.
- **Trusting nothing:** a backup can come from anywhere. The app first checks the fingerprint, and that the tables are exactly the ones it makes itself for that migration, with no extra tables, rules, triggers or views. Then come SQLite's own integrity checks, and the IDs, texts, dates and kinds of every row, including anything hidden behind a zero character. File names inside the zip are never used as paths.
- **Restoring:** the unpacked copy is upgraded with the normal migrations. Then its rows replace the live ones in one transaction. The live tables keep their own rules, and check every row again.
- **Search names** are made again if an older version made them in another way. If a rule for names or other text ever becomes stricter, a migration must bring old rows in line, or old backups would be refused.
- **New tables:** add them to `BackupDatabase.Tables`, and add checks for their rows. A test fails if a table is forgotten.
- **Old backups:** `backup-format-1.zip` in the tests must always restore. Keep it as it is, and add a file for each new format. It also shows whether a newer EF Core words the same migration in another way, which would make the comparison of the tables too strict.
- **Size:** at most 300 MB for the database. The app refuses to make a backup that it would not restore.
- **Temporary files** go to `handshakes-temp/` in the data folder, never to the system's own folder, and are removed right away, or at the next start if Windows still holds one.

If the database itself is damaged, the app does not start and says what to do: stop it, move `handshakes.db`, `handshakes.db-wal` and `handshakes.db-shm` out of the data folder together, start it again, and restore the newest backup that has the number of people you expect. The very newest one can be the empty database that was backed up just before a restore.

## If we move to PostgreSQL

The tables stay the same. IDs would become `uuid` and dates `timestamptz`. The event date stays text, but its check must be rewritten, because `GLOB` only exists in SQLite. The pair order must be checked again, because PostgreSQL may sort IDs differently from the backend.
