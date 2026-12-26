# MVFC.Apigee.Studio — Referência Técnica

[![Language](https://img.shields.io/badge/Language-English-blue.svg)](README.md) 
[![Versão em Português](https://img.shields.io/badge/Vers%C3%A3o-Portugu%C3%AAs-green.svg)](#)
[![Licença](https://img.shields.io/badge/Licen%C3%A7a-Apache%202.0-lightgrey.svg)](LICENSE)

**MVFC.Apigee.Studio** é um Ambiente de Desenvolvimento Integrado (IDE) local para Apigee: edite proxies e shared flows, valide, faça deploy no Apigee Emulator e inspecione a execução de cada policy, tudo no navegador.

---

## ✨ Funcionalidades

*   **Workspaces**: crie, registre e navegue por workspaces Apigee. A árvore de arquivos oculta `.git` e `node_modules`.
*   **Editor**: Monaco com abas, indicador de alterações não salvas, `Ctrl+S`, formatação de XML, snippets de policies e autocomplete de variáveis de fluxo.
*   **Policies**: geração a partir de templates e renomeação com atualização automática dos endpoints que as referenciam.
*   **Validação**: checagem estrutural e [apigeelint](https://github.com/apigee/apigeelint) (opcional) no editor e antes de cada deploy.
*   **Deploy**: prévia dos problemas e dos arquivos alterados desde o último deploy. Erros bloqueiam o deploy.
*   **Recursos de teste**: API products, developers e apps, enviados junto com o bundle.
*   **Emulador**: start, stop e restart do container, com espera até ele estar pronto para receber deploys.
*   **Policy Trace**: captura em tempo real, inspeção passo a passo e exportação em JSON.
*   **HTTP Client**: envie requisições aos seus proxies sem sair do Studio.

---

## 🏗 Pilares Arquiteturais

A solução é dividida em `Domain`, `Application` (casos de uso), `Infrastructure` (sistema de arquivos, Docker, API do emulador, linters) e `Blazor` (interface interativa no servidor).

### 1. 📝 O Pipeline do Editor (Monaco JS-Interop)
O editor conecta o Blazor ao motor Monaco:

*   **Estado das Abas**: o `EditorStateService` guarda o conteúdo e o estado "não salvo" de cada arquivo aberto, e as edições sobrevivem à troca de abas e à saída da página.
*   **Symbol Provider**: um `DocumentSymbolProvider` customizado usa padrões Regex para listar os endpoints, fluxos e etapas do XML em edição.
*   **Tema**: o tema `apigee-dark` é reaplicado sempre que o editor é recriado ou o arquivo muda.

### 2. 🔍 Motor de Trace
Traduz os dados brutos da API de trace do emulador em uma transação legível:

*   **Normalização de Timestamp**: o emulador retorna timestamps como `dd-MM-yy HH:mm:ss:fff`; eles são convertidos em milissegundos epoch para calcular o tempo de cada ponto.
*   **Mapeamento de Pontos**: os pontos brutos viram `StateChange` (transições de fase), `FlowInfo` (fluxos), `Condition` (expressões avaliadas) e `Execution` (policies).
*   **Variáveis**: cada etapa lista as variáveis que leu, definiu e removeu.

### 3. 🏗 Orquestração de Gateway (Docker & I/O)
O Studio controla o emulador pela CLI do Docker e pela API HTTP dele:

*   **Bundle Único**: cada deploy envia o workspace inteiro em um único zip temporário, removido em seguida.
*   **Container**: a camada de infraestrutura executa a CLI do Docker com validação do código de saída. Após um start, verifica o emulador até ele responder, o container encerrar ou o tempo limite acabar.
*   **Estrutura do Workspace**: o `WorkspaceFileSystemRepository` aceita tanto o layout com `apiproxies/` e `sharedflows/` quanto um único `apiproxy` ou `sharedflowbundle` na raiz.

---

## 🛠 Especificações Técnicas

### Matriz de IntelliSense Semântico
| Capacidade | Detalhe de Implementação |
| :--- | :--- |
| **Templates de Policies** | Scaffolds paramétricos (segurança, mediação, tráfego) |
| **Variáveis de Fluxo** | Autocomplete para `request.*`, `response.*`, `proxy.*`, `target.*`, `client.*`, `system.*`, `message.*`, `fault.*` |
| **Símbolos do Documento** | `DocumentSymbolProvider` baseado em Regex |
| **Arrastar e Soltar** | Da árvore de arquivos para o editor, pelo MIME type `application/vnd.apigee.item` |

---

## 📂 Fluxo de Dados Principal

```mermaid
flowchart TD
    subgraph "Contexto da Aplicação"
        UI[Interface Blazor]
        UC[Casos de Uso: Criar/Deploy/Gerar/Renomear]
        SS[EditorStateService]
    end

    subgraph "Camada de Infraestrutura"
        HC[ApigeeEmulatorClient]
        FS[FileSystemRepo]
        DP[Docker CLI Proxy]
    end

    UI --> SS
    UI --> UC
    UC --> FS
    UC -->|Orquestra| HC
    HC -->|HTTP| Emu((Apigee Emulator))
    HC -->|Parse| Trace[Motor de Trace]
    DP -->|Ciclo de Vida| Emu
```

---

## 🔄 Ciclo de Vida do Deploy

```mermaid
sequenceDiagram
    participant Dev as Usuário
    participant App as Camada de UseCase
    participant Zip as Repositório de Workspace
    participant Em as Emulator API

    Dev->>App: Deploy Workspace
    App-->>Dev: Resultado do lint e arquivos alterados
    Dev->>App: Confirmar
    App->>Zip: Gerar zip do workspace
    Zip-->>App: Arquivo zip temporário
    App->>Em: POST /v1/emulator/deploy
    Em-->>App: Deploy OK
    App->>Em: POST /v1/emulator/setup/tests
    Em-->>App: Recursos de teste OK
    App-->>Dev: Atualização de UI (SignalR Toast)
```

---

## ⚡ Instalação & Configuração

### Pré-requisitos
- .NET 11.0 SDK
- Docker Desktop (ativo)
- Opcional: apigeelint, para a validação aprofundada (`npm install -g apigeelint`)

### Execução Local
```bash
git clone https://github.com/Marcus-V-Freitas/MVFC.Apigee.Studio.git
cd MVFC.Apigee.Studio/src/MVFC.Apigee.Studio.Blazor
dotnet run
```

Depois, abra http://localhost:5000.

### Configuração
Opções em `src/MVFC.Apigee.Studio.Blazor/appsettings.json`:

| Chave | Finalidade |
| :--- | :--- |
| `WorkspacesRoot` | Pasta onde ficam os workspaces. **Troque por uma pasta da sua máquina.** Se vazia, usa `apigee-workspaces` na pasta do usuário |
| `ApigeeEmulator:BaseUrl` | Endereço de gerenciamento do emulador (padrão `http://localhost:8080`) |
| `ApigeeEmulator:Port` | Porta local publicada para a API de gerenciamento (padrão `8080`); deve coincidir com `BaseUrl` |
| `ApigeeEmulator:Image` | Imagem Docker sugerida na página Emulator |
| `ApigeeEmulator:StartupTimeoutSeconds` | Quanto tempo esperar pelo emulador após um start (padrão `120`) |
| `ApigeeTemplates:DefaultTargetUrl` | URL de target dos proxies recém-criados |

### Testes
Na raiz do repositório:
```bash
dotnet test --project tests/MVFC.Apigee.Studio.Tests
```

---

## 📄 Licença
Licenciado sob a [Apache License 2.0](LICENSE).
