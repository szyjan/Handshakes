# Infrastructure view

What runs on which machine, and what it needs.

## Today

Everything runs on the owner's Windows computer. There is no server, no cloud service and no account.

```mermaid
flowchart LR
    subgraph pc["The owner's Windows computer"]
        browser["Browser"]
        app["Handshakes, one .NET 10 program<br/>localhost, port 5080"]
        repo["Repository folder<br/>code and the built page"]
        subgraph sample["Data folder: sample"]
            db1[("Database and backups")]
        end
        subgraph own["Data folder: own contacts"]
            db2[("Database and backups")]
        end
    end
    web["News websites"]

    browser -->|"HTTP"| app
    repo -->|"started by start.cmd"| app
    app -->|"one of the two"| sample
    app -->|"one of the two"| own
    app -->|"ports 80 and 443,<br/>previews only"| web
```

| Thing | Value |
| :- | :- |
| Address | `http://localhost:5080`, set in `appsettings.json`. Other devices cannot reach it |
| Programs needed | .NET 10 SDK to build and run the app, and Node.js 22.12 or newer to build the page. `start.cmd` builds every time, so it needs both. The browser needs WebGL 2, the technique that draws the graph |
| Data folder | Set with `Handshakes__DataFolder`, and never inside the repository. Its contents are listed under [Files](../data-model-physical.md#files) |
| Settings of one computer | `local-env.cmd` in the repository folder, which Git ignores |
| Space | All pictures together can be 1 GB, after which new ones are refused. Backups work with up to 500 MB of everything else, far more than 10,000 people need. A restore needs about three times the database for a while |
| Backups | Each one is a full copy, and every merge, restore and upgrade adds one. Only the owner deletes them, so with many pictures they need the most space |
| Internet | Only for article previews and for building. Everything else works offline |
| Running | By hand with `start.cmd`, until the window is closed. One app per data folder |

The backups sit on the same drive as the database. They help against mistakes, but **not against a broken or stolen drive**. For that, the owner has to download a backup now and then and keep it on another drive. Backups are not encrypted, so that drive should be.

## Building

```mermaid
flowchart LR
    github["GitHub<br/>public repository"]
    npm["npm<br/>frontend packages"]
    nuget["NuGet<br/>backend packages"]
    subgraph pc["The owner's computer"]
        code["Repository folder"]
        build["start.cmd or test.cmd"]
        page["Built page<br/>in wwwroot"]
        app["Handshakes"]
    end

    github -->|"code"| code
    code --> build
    npm --> build
    nuget --> build
    build --> page --> app
    build --> app
```

- All frontend packages have a fixed version in `package-lock.json`. The project files fix the backend packages we name, but not the ones those bring along. `global.json` sets the oldest .NET 10 SDK that may be used, and newer ones are accepted.
- Installing packages also runs or builds in code from others, see [Known gaps](security.md#known-gaps).
- The `dotnet` tool sends usage data to Microsoft unless `DOTNET_CLI_TELEMETRY_OPTOUT` is set to `1`, for example in `local-env.cmd`.
- While changing the page, `npm run dev` in `web/` serves it at a second address on this computer and passes everything under `/api` on to the app. Use it with the sample people, and never with `--host`, which would open it to other devices.
- GitHub runs all checks on its own Windows and Linux machines, for every pull request and every change to `main`, see `.github/workflows/checks.yml`. `test.cmd` runs almost the same checks on the owner's computer. Neither uses real contacts, and GitHub does not run the app for anybody.

## Planned: container

Step 10 of the [plan](../plan.md) puts the same app in a container (the app packed with everything it needs to run) in Rancher Desktop.

```mermaid
flowchart LR
    subgraph pc["The owner's Windows computer"]
        browser["Browser"]
        subgraph rancher["Rancher Desktop"]
            app["Handshakes<br/>in a container"]
            volume[("Named volume<br/>its own copy of the data")]
        end
    end
    browser -->|"127.0.0.1 only"| app
    app --> volume
    classDef planned stroke-dasharray: 5 5
    class app,volume planned
```

- The port is only opened for this computer, because there is no login.
- The container has its own data. A backup carries data from one to the other.
- The app inside has to listen on more than `localhost`, or the port cannot reach it. So this one setting on the port keeps other devices out. Step 10 has to test it from another device.
- Other containers on the same container network can reach the app without that port. It needs a network of its own, and step 10 has to test that from another container.

## Not decided: online

Whether and where the app goes online is open. This page gets a new part once the owner has chosen. Any choice has to provide:

- one running copy of the app with a drive that keeps its files, because the graph is in memory and the database is a file
- everything under [Before the app goes online](security.md#before-the-app-goes-online-or-gets-a-second-user) in the security view
