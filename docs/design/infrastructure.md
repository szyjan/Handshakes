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
| Address | `http://localhost:5080`, set in `appsettings.json`. The container uses port 5081. Other devices cannot reach it |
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

## Container

The same app also runs in a container (the app packed with everything it needs to run) in Rancher Desktop. How to use it is in the [overview](../overview.md#container), the reasons are in D15.

```mermaid
flowchart LR
    subgraph pc["The owner's Windows computer"]
        browser["Browser"]
        subgraph rancher["Rancher Desktop"]
            app["Handshakes in a container<br/>port 8080 inside"]
            volume[("Volume handshakes-data<br/>its own database and backups")]
        end
    end
    web["News websites"]
    browser -->|"127.0.0.1 only,<br/>port 5081"| app
    app --> volume
    app -->|"ports 80 and 443,<br/>previews only"| web
```

- The port is only opened for this computer, because there is no login. The app inside has to listen on more than `localhost`, or the port could not reach it. So the setting on the port in `compose.yaml` keeps other devices out, and `container.cmd` checks at every start that it works.
- The container is on a network of its own, so that other containers cannot reach the app.
- The container has its own data. A backup carries data from one to the other. The backups are in the same volume as the database, so the owner has to download the ones to keep.
- It runs without administrator rights, and can only write to its volume. The image has no shell.
- `container.cmd` builds the image on the owner's computer, from `Dockerfile`. It starts from the official images of Node.js and .NET, which `container.cmd update` downloads again for security updates. The image is not published anywhere.
- GitHub builds the container and checks it with `tests/container.sh`, for every pull request.
- Building needs Rancher Desktop with the engine "dockerd (moby)". Its images and volumes are in the disk files of Rancher.

## Planned: online

The owner wants to put the app on Azure, see [status.md](../status.md#next). How is not designed yet, and this page gets a new part once it is. As the app is built today, any choice has to provide:

- one running copy of the app with a drive that keeps its files, because the graph is in memory and the database is a file
- everything under [Before the app goes online](security.md#before-the-app-goes-online-or-gets-a-second-user) in the security view
