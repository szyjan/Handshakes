# Security view

What we protect, from whom, how, and what is still open.

## In short

The app is made for one owner on their own computer. It has no login. It is built to withstand other websites, and damaged or hostile files and pages. It is **not** safe to let other devices reach it, and it does not protect the data from other programs on the computer, or from other people who are signed in to it.

## What we protect

| What | Why |
| :- | :- |
| Names, links, photos and evidence | Personal data about people who did not enter it themselves |
| Backup files | The same data, also of people who were deleted later |
| The data being right and complete | A wrong merge or a lost link gives wrong paths |
| The owner's computer and home network | The app visits websites, and must not become a way in |

## Borders of trust

```mermaid
flowchart TB
    other["Other websites<br/>in the owner's browser"]
    device["Other devices<br/>in the network"]
    file["Backup files and pictures<br/>from anywhere"]
    site["News websites"]
    program["Other programs and accounts<br/>on the computer"]
    packages["Packages from<br/>npm and NuGet"]
    subgraph trusted["Trusted"]
        page["The app's own page"]
        backend["Backend"]
        data[("Data folder")]
    end

    page --> backend --> data
    other -. "changes refused" .-x backend
    device -. "refused" .-x backend
    file -->|"checked"| backend
    backend <-->|"public addresses only,<br/>limited, never run"| site
    program -->|"not stopped"| backend
    program -->|"not stopped"| data
    packages -->|"built in"| backend
    packages -->|"built in"| page
```

A dotted line is something that is refused. Another website can still ask the app to show something, but the browser does not let it see the answer.

## Threats and answers

| Threat | Answer | Where |
| :- | :- | :- |
| A website the owner visits sends changes to the app | Changes are only accepted from the app's own page. See D10 | `WebsiteGuard` |
| A website reads data from the app | The browser keeps answers from other websites, because the app never allows sharing. Pictures cannot be shown elsewhere either | `WebsiteGuard` |
| A website pretends to be the app by pointing its own name at this computer | Only requests for the name `localhost` are answered | `AllowedHosts` in `appsettings.json` |
| Another device reaches the app in the container, which has to listen to more than `localhost` | The port is only opened for this computer. If that is not certain, the start command stops the app | `compose.yaml`, `container.cmd` |
| A website shows the app in a hidden frame to steal clicks | The app cannot be shown inside another page | `WebsiteGuard` |
| Text that is really code, in a name or an article | It is shown as text, and the page may only run its own scripts | React, `WebsiteGuard` |
| Text that is really a database command | Values are always parameters | EF Core, "Checking input safely" |
| An article address that leads into the home network | Only public addresses, checked at the moment of connecting and after every redirect | `PublicWeb` |
| A huge or endless page, picture, request or backup | Each request, picture, page and backup has a largest size, and a preview also has a time limit | `ArticlePreviews`, `PublicWeb`, `Features`, `BackupFile` |
| So much data that the app can no longer back up, merge or restore | New or larger text is refused once the database, apart from pictures, would grow past what a backup holds. Shrinking and deleting stay allowed | `ContentBudget` |
| A name made invisible, or made to look like another by hiding characters in it | Invisible formatting characters are refused in names and text, including every direction-forcing mark and "letters" that render as nothing | `PersonText` |
| A backup made to do harm | Tables must be exactly the app's own, and every row is checked. Only rows are copied | `BackupDatabase` |
| A picture that hides other data, such as a place | The page makes it again, and the backend accepts only a plain JPEG | `picture.ts`, `PlainJpeg` |
| A mistake by the owner | Backups before every restore, merge and upgrade. Other edits and deletions cannot be undone, except from an earlier backup | `BackupStore` |
| Personal data or secrets in the public repository | Git ignores databases, backups, exports and local settings, as long as they keep their usual names. Sample people are made up | `.gitignore`, `AGENTS.md` |

The details of the checks are under [Checking input safely](../data-model-physical.md#checking-input-safely) and [Backups](../data-model-physical.md#backups). The tests try them with bad input.

## Known gaps

| Gap | Why it is there | Close it before |
| :- | :- | :- |
| No login, and everyone who reaches the app can do everything | D6: only the owner uses it, on one computer | A second user, a shared network, or going online |
| Other programs, and other Windows accounts that are signed in, can call the app while it runs | An address on `localhost` is open to the whole computer, and there is no login | Sharing the computer |
| Other accounts may be able to open the data folder | The app does not set permissions on it. It gets those of the folder around it, and folders outside the user profile are often readable by everyone on the computer | Sharing the computer. Until then, choose a folder that only the owner can open, and that OneDrive or another program does not copy to the cloud |
| The database and backups are not encrypted | They rely on the drive and the folder permissions. Drive encryption, such as BitLocker, covers a stolen computer or drive | Keeping backups in cloud storage or with somebody else. A copy on an encrypted drive of the owner is fine |
| Remains of deleted data stay in the database file, see [where data stays](information-flow.md#where-data-stays) | This is how SQLite works unless it is told to wipe | Giving the drive or the database file to somebody |
| The browser may keep names and evidence texts in its cache | Only pictures and backups are sent with the instruction not to | Sharing the browser |
| Backups pile up, and their number has no limit. A nearly full drive blocks merges, restores and upgrades, and a full one blocks all saving | Only the owner deletes a backup | The drive gets full. Until then, delete old backups |
| In the container, article previews do not recognise the computer itself, or devices beside it, if they have public addresses | The container only sees its own networks. Private addresses are always refused, see D15 | Going online |
| Traffic is plain HTTP | It never leaves the computer | Going online |
| Some routers answer from inside the home on their public address, which the app does not know | Small, and noted in the physical data model | Going online |
| Two names can still be made to look the same by hiding a zero-width joiner or non-joiner between letters | Those two characters are kept because emoji sequences and scripts such as Persian need them. People are identified by ID, not by name | A second user, where look-alike names could mislead. Then reconsider allowing them |
| No record of who changed what | There is one user | A second user |
| A package from npm or NuGet that somebody has tampered with runs with the owner's rights | Every app that uses packages has this risk. We keep them few | Never fully closed |
| Known faults in packages are only noticed when packages are installed. NuGet then stops the build, npm only prints a message | Nothing checks on a schedule | Going online |

## Before the app goes online or gets a second user

The owner wants both, see [status.md](../status.md#next), but nothing is designed yet. The design needs its own review. It has to cover at least:

1. Login, and rules on who may see, change, delete, back up and restore.
2. HTTPS, and a new version of the `localhost` rules.
3. What people in the graph may expect: why their data is kept, and how it is shown to them or removed, backups included. In the EU, data protection law (GDPR) may apply once this is more than a private address book.
4. Encrypted backups that are kept away from the server.
5. Limits on how often somebody can call the app, and a record of changes.
6. A decision on every [known gap](#known-gaps) above: closed, or accepted by the owner with a reason. For article previews, that includes addresses that are special to the hosting provider.
