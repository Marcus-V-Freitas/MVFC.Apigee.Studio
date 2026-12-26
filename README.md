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
*   **Test resources**: API products, developers and apps, sent along with the bundle.
*   **Emulator**: start, stop and restart the container, waiting until it is ready to accept deployments.
*   **Policy Trace**: live capture, step-by-step inspection and export to JSON.
*   **HTTP Client**: send requests to your proxies without leaving the Studio.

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

### Configuration
Settings in `src/MVFC.Apigee.Studio.Blazor/appsettings.json`:

| Key | Purpose |
| :--- | :--- |
| `WorkspacesRoot` | Folder that holds the workspaces. **Change it to a folder on your machine.** When empty, uses `apigee-workspaces` in the user folder |
| `ApigeeEmulator:BaseUrl` | Emulator management address (default `http://localhost:8080`) |
| `ApigeeEmulator:Port` | Local port published for the management API (default `8080`); must match `BaseUrl` |
| `ApigeeEmulator:Image` | Docker image suggested on the Emulator page |
| `ApigeeEmulator:StartupTimeoutSeconds` | How long to wait for the emulator after a start (default `120`) |
| `ApigeeTemplates:DefaultTargetUrl` | Target URL of newly created proxies |

### Tests
From the repository root:
```bash
dotnet test --project tests/MVFC.Apigee.Studio.Tests
```

---

## 📄 License
Licensed under the [Apache License 2.0](LICENSE).
