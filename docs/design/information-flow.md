# Information flow

Which data goes where, and where it stays.

## Diagram

Each large box is a place with its own level of trust. The checks at its border are in the table below.

```mermaid
flowchart TB
    owner(["Owner"])
    subgraph browser["Browser"]
        page["Page"]
        local[("Browser storage")]
    end
    subgraph app["App"]
        backend["Backend"]
        memory[("Graph in memory")]
    end
    subgraph folder["Data folder"]
        db[("Database")]
        backups[("Backup files")]
        temp[("Temporary files")]
    end
    elsewhere[("Files the owner keeps:<br/>pictures, downloaded backups")]
    subgraph internet["Internet"]
        site["News website"]
    end

    owner -->|"1. names, links, evidence"| page
    elsewhere -->|"2. pictures"| page
    page -->|"3. changes, small JPEGs"| backend
    backend -->|"4. people, orbits, evidence"| page
    page <-->|"5. ID of the center"| local
    backend <-->|"6. all data"| db
    db -->|"7. names and links"| memory
    backend -->|"8. full copy"| temp
    temp -->|"9. finished backup"| backups
    backups -->|"10. unpacked to check"| temp
    temp -->|"11. checked rows"| db
    backups -->|"12. download"| elsewhere
    elsewhere -->|"13. added backup"| temp
    backend -->|"14. article address"| site
    site -->|"15. page and picture"| backend
```

The backend does the work for numbers 7 and 9 to 13, and 12 and 13 also pass through the browser. Those arrows are drawn directly to show where the data ends up. An added backup becomes a backup file (9) once it is checked.

## The flows

| Nr | What moves | Checked or changed on the way |
| :- | :- | :- |
| 1, 3 | Names, descriptions, links, evidence | The backend checks every value again, whatever the page did |
| 2, 3 | A picture | The page makes a smaller JPEG, which leaves out what a phone adds, such as the place. The backend accepts only a plain JPEG |
| 4 | What the page shows | Stored text is shown as text and never run as code. The browser is told not to keep pictures and backups. For names and texts it is not told |
| 5 | The ID of the last center, and whether paths light up gradually | No names |
| 6, 7 | Everything in the database. Memory holds only IDs, names, links and which photo belongs to whom | Values reach the database only as parameters |
| 8, 9 | A full copy of the database, with all pictures | Gets a fingerprint, so that damage is noticed |
| 10, 11 | A whole backup, when the owner restores it | Treated as if a stranger made it: every table and row is checked before it replaces the current data |
| 12 | A backup file the owner downloads | From here on it is out of the app's hands |
| 13 | A backup file from elsewhere | Checked like a restore before it appears in the list |
| 14 | The address of one article, when the owner asks for a preview | Only public websites. No cookies, and nothing about people in the graph unless it is in the address itself |
| 15 | The page and one picture | Limited in size and time. The page is read as text, and nothing in it is run |

The page address in the browser also holds the ID of the center, so it ends up in the browser's history.

## Where data stays

| Place | Holds | Until |
| :- | :- | :- |
| Database | People, links, evidence, pictures | The owner deletes it, but remains can stay in the file, see below |
| Backup files | All of that, also what was deleted after the backup | The owner deletes the backup |
| Temporary files | A full copy, while a backup is made, added or restored | The work ends, or the next start if the app was stopped halfway or a file was held |
| Console window and Windows event log | Warnings and errors, perhaps with folder paths. The app does not write names or evidence there on purpose | The window closes, or Windows clears its log |
| Memory | IDs, names, links | The app stops |
| Browser storage and history | The ID of the center, how paths light up, and articles the owner opened | The owner clears the browser |
| Browser cache (copies the browser keeps to be faster) | Perhaps names, descriptions and evidence texts, because the app does not tell the browser to leave them out | The browser or the owner clears it |
| Downloaded backups | Everything in the backup | The owner deletes the file |

**Deleting a person does not remove every trace of them:**

- Older backups still hold them, including downloaded copies.
- SQLite marks the space of deleted rows as free, but does not wipe it. In a test, the description of a deleted person could still be found in `handshakes.db`. It stays until something else is written over it. New backups do not have these remains.
- Notes, quotes, descriptions and photos that belong to other people can still mention or show them. The owner has to find and change those.

## What leaves the computer

- An article preview: the website sees the owner's internet address, and which article was asked for. So does every website it sends the app on to, and the one that holds the picture. The service that looks up website names (DNS) sees their names.
- A click on an article or another web address in the evidence: the browser opens it, without telling the website that the visitor came from Handshakes.
- `start.cmd` and `test.cmd` download packages. They also use Microsoft's `dotnet` tool, which sends Microsoft data about how the tool is used unless that is switched off, see [infrastructure](infrastructure.md#building).
- If the data folder is in a place that OneDrive or a similar program copies to the cloud, the whole database and all backups leave the computer that way. Choose a folder that is not copied.

The app itself sends no usage data, and the page loads all its scripts and pictures from the app.

## Planned

| Flow | Why it matters |
| :- | :- |
| [Import of a CSV file](../ideas.md#importing-files) (postponed, D14) | Brings in many people at once, from a file that may be wrong. A file from a friend holds other people's data, so what they agree to comes first |
| [Public sources](../ideas.md#famous-people-from-public-sources) (D3) | New data from the internet, with uncertain links |
