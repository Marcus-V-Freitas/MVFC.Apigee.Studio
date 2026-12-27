# MVFC.Apigee.Studio — Technical Reference

[![Language](https://img.shields.io/badge/Language-English-blue.svg)](#) 
[![Versão em Português](https://img.shields.io/badge/Vers%C3%A3o-Portugu%C3%AAs-green.svg)](README.pt-BR.md)
[![License](https://img.shields.io/badge/License-Apache%202.0-lightgrey.svg)](LICENSE)

**MVFC.Apigee.Studio** is a local Integrated Development Environment (IDE) for Apigee: edit proxies and shared flows, validate them, deploy to the Apigee Emulator and inspect the execution of each policy, all in the browser.

---

## ✨ Features

*   **Workspaces**: create, register and browse Apigee workspaces. The file tree hides `.git` and `node_modules`.
*   **Editor**: Monaco with tabs, unsaved-change indicator, `Ctrl+S`, XML formatting, policy snippets and flow variable autocomplete.
*   **Policies**: generate from templates and rename with automatic update of the endpoints that reference them.
*   **Validation**: structural checks plus [apigeelint](https://github.com/apigee/apigeelint) (optional) in the editor and before each deploy.
*   **Deploy**: preview of the issues and of the files changed since the last deploy. Errors block the deploy.
*   **Test resources**: API products, developers and apps, sent along with the bundle. The app keys are synced from the emulator when an app is created and after each deploy.
*   **Emulator**: start, stop and restart the container, waiting until it is ready to accept deployments. The page keeps its data between visits; use **Refresh** to update it.
*   **Policy Trace**: live capture, step-by-step inspection and export to JSON.
*   **HTTP Client**: send requests to your proxies without leaving the Studio and save them in collections, with folders inside folders, stored wherever you choose.

---

## 🏗 Architectural Pillars

The solution is split into `Domain`, `Application` (use cases), `Infrastructure` (file system, Docker, emulator API, linters) and `Blazor` (interactive server UI).

### 1. 📝 The Editor Pipeline (Monaco JS-Interop)
The editor connects Blazor to the Monaco engine:

*   **Tab State**: `EditorStateService` keeps the content and the unsaved state of each open file, so edits survive switching tabs and leaving the page.
*   **Symbol Provider**: a custom `DocumentSymbolProvider` uses Regex patterns to list the endpoints, flows and steps of the XML being edited.
*   **Theme**: the `apigee-dark` theme is reapplied whenever the editor is recreated or the file changes.

### 2. 🔍 Trace Engine
Translates the raw data of the emulator's trace API into a readable transaction:

*   **Timestamp Normalization**: the emulator returns timestamps as `dd-MM-yy HH:mm:ss:fff`; they are converted to epoch milliseconds to calculate the time of each point.
*   **Point Mapping**: raw points become `StateChange` (phase transitions), `FlowInfo` (flows), `Condition` (evaluated expressions) and `Execution` (policies).
*   **Variables**: each step lists the variables it read, set and removed.

### 3. 🏗 Gateway Orchestration (Docker & I/O)
The Studio controls the emulator through the Docker CLI and its HTTP API:

*   **Single Bundle**: each deploy sends the whole workspace in one temporary zip file, removed afterwards.
*   **Container**: the infrastructure layer runs the Docker CLI with exit-code validation. After a start, it checks the emulator until it answers, the container ends or the time limit is reached.
*   **Workspace Structure**: `WorkspaceFileSystemRepository` accepts both the `apiproxies/` and `sharedflows/` layout and a single `apiproxy` or `sharedflowbundle` at the root.

---

## 📮 HTTP Client Collections

In **Policy Trace → HTTP Client**, the panel on the right lists the saved requests by collection and folder (on smaller screens, open it with **Coleções**):

*   **Save**: fill in the request and click **Salvar**. Choose a name, a collection and, if you want, a folder; a new collection, or a new folder inside any other, can be created right there. On a saved request, **Salvar** updates it and **Salvar como...** creates a copy.
*   **Open**: click a request to load its method, URL, headers and body. If the current one has unsaved changes, the Studio asks before discarding them.
*   **Find**: the search looks at the name, URL, method, folder and collection.
*   **Organize**: the `⋯` menu of each item (or the right mouse button) creates folders and subfolders at any depth, renames, moves and deletes. Deleting a folder also deletes its subfolders and requests.

### Where collections are stored
By default, everything is in `.http-collections.json`, at the root of the workspaces folder. Each collection can instead have a file of its own in any folder of the machine where the Studio runs:

*   **When creating**: click `+` and then **Escolher...** to pick or type the folder. Use full paths, such as `C:\Projects\collections` or `/home/you/collections`; `~` is the user folder. A missing folder is created.
*   **Later**: `⋯` → **Mudar local...** moves the collection, and **Voltar ao local padrão** brings it back.
*   **Existing file**: the folder button at the top of the panel opens a `.http-collection.json` file, such as one received from the team or from a repository. Postman files are not supported.

**Remover da lista** never deletes a file you placed elsewhere. Deleting a collection kept in the default place deletes its requests. If a file is missing, for example on a disconnected drive, only that collection becomes unavailable.

The files have the same format on Windows, Linux and macOS. Collections kept inside the workspaces folder are linked by relative path, so the whole folder can be moved to another machine; the others must be opened again there.

### Variables and secrets
Write `{{NAME}}` in the URL, headers or body, for example `Bearer {{API_TOKEN}}`, and define the value in the Studio, as in Postman:

1.  Click **Variáveis**, at the top of the HTTP Client. The names the request uses and that have no value are already in the list; they also appear in red below the URL.
2.  Fill in the values in **Globais**, which apply everywhere, or click **Novo ambiente** to have one set for each environment, such as Development and Staging.
3.  Click **Salvar**. The list next to **Variáveis** switches the environment in use.

*   **Order**: environment in use, then **Globais**, then the environment variables of the operating system (read when the Studio starts).
*   **Storage**: the values are encrypted in the data folder of your user, never in the collection file, which can be versioned. Each person defines their own. The eye icon hides a value on the screen. To use another file, set `HttpClient:VariablesFile`. A value that cannot be decrypted, such as in a file copied from another machine, is kept in the file until you type another one.
*   **Names**: letters, digits, `_`, `-` and `.`. If a variable has no value, nothing is sent.
*   **Values**: write them without encoding. They are escaped inside JSON strings, in the value of a query parameter and in `application/x-www-form-urlencoded` bodies. A value can reference other variables.
*   **Confirmation**: the first time in a session that variables go to an address outside this machine, the Studio shows their names and the address. A collection received from someone else can reference any variable, so check them.

> ⚠️ Anything typed directly in the headers or body is stored as plain text. The app keys synchronized from the emulator are also stored as plain text, in `test/developerapps.json` of the workspace.

---

## 🛠 Technical Specifications

### Semantic IntelliSense Matrix
| Capability | Implementation Detail |
| :--- | :--- |
| **Policy Templates** | Parametric scaffolds (security, mediation, traffic) |
| **Flow Variables** | Autocomplete for `request.*`, `response.*`, `proxy.*`, `target.*`, `client.*`, `system.*`, `message.*`, `fault.*` |
| **Document Symbols** | Regex-based `DocumentSymbolProvider` |
| **Drag & Drop** | From the file tree to the editor, through the `application/vnd.apigee.item` MIME type |

---

## 📂 Core Data Flow

```mermaid
flowchart TD
    subgraph "Application Context"
        UI[Blazor UI]
        UC[Use Cases: Create/Deploy/Generate/Rename]
        SS[EditorStateService]
    end

    subgraph "Infrastructure Layer"
        HC[ApigeeEmulatorClient]
        FS[FileSystemRepo]
        DP[Docker CLI Proxy]
    end

    UI --> SS
    UI --> UC
    UC --> FS
    UC -->|Orchestrates| HC
    HC -->|HTTP| Emu((Apigee Emulator))
    HC -->|Parse| Trace[Trace Engine]
    DP -->|Lifecycle| Emu
```

---

## 🔄 Deployment Lifecycle

```mermaid
sequenceDiagram
    participant Dev as User
    participant App as UseCase Layer
    participant Zip as Workspace Repository
    participant Em as Emulator API

    Dev->>App: Deploy Workspace
    App-->>Dev: Lint results and changed files
    Dev->>App: Confirm
    App->>Zip: Build workspace zip
    Zip-->>App: Temporary zip file
    App->>Em: POST /v1/emulator/deploy
    Em-->>App: Deployment OK
    App->>Em: POST /v1/emulator/setup/tests
    Em-->>App: Test resources OK
    App-->>Dev: UI Update (SignalR Toast)
```

---

## ⚡ Setup

### Prerequisites
- .NET 11.0 SDK
- Docker Desktop (active)
- Optional: apigeelint, for the deep validation (`npm install -g apigeelint`)

### Running Locally
```bash
git clone https://github.com/Marcus-V-Freitas/MVFC.Apigee.Studio.git
cd MVFC.Apigee.Studio/src/MVFC.Apigee.Studio.Blazor
dotnet run
```

Then open http://localhost:5000.

### Portable Desktop App
From the repository root:
```bash
dotnet publish src/MVFC.Apigee.Studio.Blazor -p:PublishProfile=Desktop
```

The app goes to `publish/<system>`, such as `publish/win-x64`, with everything it needs, including .NET. In Visual Studio, choose the **Desktop** profile under **Publish**. To publish for another system, add `-r` with `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-x64` or `osx-arm64`. Without the profile, the property that turns the desktop app on is `-p:DesktopPublish=true`.

Your choices, such as the workspaces folder, are not in it, so it can be shared. Run `MVFC.Apigee.Studio.Blazor.exe` (on Linux and macOS, `./MVFC.Apigee.Studio.Blazor`; if the file came from Windows, run `chmod +x` first).

*   **Start**: the default browser opens when the server is ready, on a free port and only on this machine. To choose the address, set `ASPNETCORE_URLS`. On Windows there is no console window.
*   **Single instance**: running it again opens the Studio that is already running.
*   **End**: the Studio ends 10 seconds after its last tab is closed. Reloading the page or opening another tab in that time cancels it. The emulator container keeps running.
*   **Limits**: the server only notices that the connection ended, not the reason. If the browser suspends the tab or the computer sleeps, the Studio may end with the tab still open; just run it again. If the browser never connects, the Studio keeps running: run it again to open the browser, or end the process.
*   **Conventional server**: set `Desktop:Enabled` to `false` in `appsettings.json`, or run with `--Desktop:Enabled=false`. The browser does not open and the Studio does not end by itself. `dotnet run` and a publish without `DesktopPublish` already work this way; `Desktop:Enabled=true` turns the desktop mode on in them.
*   **It does not open?** See `startup-error.log` in `%LOCALAPPDATA%\MVFC.Apigee.Studio` (Linux: `~/.local/share/MVFC.Apigee.Studio`; macOS: `~/Library/Application Support/MVFC.Apigee.Studio`). On Windows, errors also go to the Event Viewer, under Application, source `.NET Runtime`.

### Workspaces Folder
The workspaces and the HTTP Client collections are in `apigee-workspaces`, in the user folder. To use another folder, click **Escolher pasta** on the Workspaces page. The choice is kept for the next executions in `settings.json`, in the data folder of your user (`%LOCALAPPDATA%\MVFC.Apigee.Studio` on Windows), so it also survives updates. Changing the folder does not move what is in the current one. The `WorkspacesRoot` environment variable, when defined, comes first.

### Configuration
Settings in `src/MVFC.Apigee.Studio.Blazor/appsettings.json`:

| Key | Purpose |
| :--- | :--- |
| `ApigeeEmulator:BaseUrl` | Emulator management address (default `http://localhost:8080`) |
| `ApigeeEmulator:Port` | Local port published for the management API (default `8080`); must match `BaseUrl` |
| `ApigeeEmulator:Image` | Docker image suggested on the Emulator page |
| `ApigeeEmulator:StartupTimeoutSeconds` | How long to wait for the emulator after a start (default `120`) |
| `EmulatorRuntime:BaseUrl` | Address of the deployed proxies, suggested by the HTTP Client (default `http://localhost:8998`) |
| `ApigeeTemplates:DefaultTargetUrl` | Target URL of newly created proxies |
| `Desktop:Enabled` | Opens the browser and ends with the last tab (default `true` only in the portable app) |

### Tests
From the repository root:
```bash
dotnet test --project tests/MVFC.Apigee.Studio.Tests
```

---

## 📄 License
Licensed under the [Apache License 2.0](LICENSE).
