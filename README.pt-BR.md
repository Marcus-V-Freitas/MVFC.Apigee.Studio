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
*   **Recursos de teste**: API products, developers e apps, enviados junto com o bundle. As chaves dos apps são sincronizadas com o emulador ao criar um app e após cada deploy.
*   **Emulador**: start, stop e restart do container, com espera até ele estar pronto para receber deploys. A página guarda os dados entre visitas; use **Refresh** para atualizar.
*   **Policy Trace**: captura em tempo real, inspeção passo a passo e exportação em JSON.
*   **HTTP Client**: envie requisições aos seus proxies sem sair do Studio e salve-as em coleções, com pastas dentro de pastas, guardadas onde você escolher.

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

## 📮 Coleções do HTTP Client

Em **Policy Trace → HTTP Client**, o painel à direita lista as requisições salvas por coleção e pasta (em telas menores, abra-o em **Coleções**):

*   **Salvar**: preencha a requisição e clique em **Salvar**. Escolha o nome, a coleção e, se quiser, uma pasta; uma nova coleção, ou uma nova pasta dentro de qualquer outra, pode ser criada ali mesmo. Em uma requisição já salva, **Salvar** a atualiza e **Salvar como...** cria uma cópia.
*   **Abrir**: clique em uma requisição para carregar método, URL, headers e body. Se a atual tiver alterações não salvas, o Studio pergunta antes de descartá-las.
*   **Buscar**: a busca considera nome, URL, método, pasta e coleção.
*   **Organizar**: o menu `⋯` de cada item (ou o botão direito do mouse) cria pastas e subpastas em qualquer nível, renomeia, move e exclui. Excluir uma pasta também exclui as subpastas e requisições dela.

### Onde as coleções ficam
Por padrão, tudo fica em `.http-collections.json`, na raiz da pasta dos workspaces. Cada coleção também pode ter um arquivo próprio em qualquer pasta da máquina onde o Studio roda:

*   **Ao criar**: clique em `+` e em **Escolher...** para selecionar ou digitar a pasta. Use caminhos completos, como `C:\Projetos\colecoes` ou `/home/voce/colecoes`; `~` é a pasta do usuário. Se a pasta não existir, ela é criada.
*   **Depois**: `⋯` → **Mudar local...** move a coleção, e **Voltar ao local padrão** a traz de volta.
*   **Arquivo existente**: o botão de pasta no topo do painel abre um arquivo `.http-collection.json`, como um recebido do time ou de um repositório. Arquivos do Postman não são aceitos.

**Remover da lista** nunca apaga um arquivo que você colocou em outro lugar. Excluir uma coleção guardada no local padrão apaga as requisições dela. Se um arquivo não for encontrado, por exemplo em um disco desconectado, só aquela coleção fica indisponível.

Os arquivos têm o mesmo formato no Windows, Linux e macOS. Coleções dentro da pasta dos workspaces são ligadas por caminho relativo, então a pasta inteira pode ir para outra máquina; as demais precisam ser abertas de novo lá.

### Variáveis e segredos
Escreva `{{NOME}}` na URL, nos headers ou no body, por exemplo `Bearer {{API_TOKEN}}`, e defina o valor no Studio, como no Postman:

1.  Clique em **Variáveis**, no topo do HTTP Client. Os nomes que a requisição usa e que estão sem valor já aparecem na lista; eles também ficam em vermelho abaixo da URL.
2.  Preencha os valores em **Globais**, que valem sempre, ou clique em **Novo ambiente** para ter um conjunto por ambiente, como Desenvolvimento e Homologação.
3.  Clique em **Salvar**. A lista ao lado de **Variáveis** troca o ambiente em uso.

*   **Ordem**: ambiente em uso, depois **Globais**, depois as variáveis de ambiente do sistema operacional (lidas quando o Studio inicia).
*   **Onde ficam**: os valores são criptografados na pasta de dados do seu usuário, nunca no arquivo da coleção, que pode ser versionado. Cada pessoa define os seus. O ícone de olho oculta um valor na tela. Para usar outro arquivo, configure `HttpClient:VariablesFile`. Um valor que não puder ser descriptografado, como em um arquivo copiado de outra máquina, é mantido no arquivo até você digitar outro.
*   **Nomes**: letras, números, `_`, `-` e `.`. Se uma variável estiver sem valor, nada é enviado.
*   **Valores**: escreva-os sem codificação. Eles são escapados dentro de textos JSON, no valor de um parâmetro da query e em bodies `application/x-www-form-urlencoded`. Um valor pode citar outras variáveis.
*   **Confirmação**: na primeira vez da sessão em que variáveis vão para um endereço fora desta máquina, o Studio mostra os nomes e o endereço. Uma coleção recebida de outra pessoa pode citar qualquer variável, então confira.

> ⚠️ O que for digitado diretamente nos headers ou no body é gravado em texto puro. As chaves dos apps sincronizadas do emulador também ficam em texto puro, em `test/developerapps.json` do workspace.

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

### Aplicativo Desktop Portátil
Na raiz do repositório:
```bash
dotnet publish src/MVFC.Apigee.Studio.Blazor -p:PublishProfile=Desktop
```

O aplicativo vai para `publish/<sistema>`, como `publish/win-x64`, com tudo de que precisa, inclusive o .NET. No Visual Studio, escolha o perfil **Desktop** em **Publicar**. Para publicar para outro sistema, acrescente `-r` com `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-x64` ou `osx-arm64`. Sem o perfil, a propriedade que liga o aplicativo desktop é `-p:DesktopPublish=true`.

As suas escolhas, como a pasta dos workspaces, não ficam nela, então pode ser compartilhada. Execute `MVFC.Apigee.Studio.Blazor.exe` (no Linux e no macOS, `./MVFC.Apigee.Studio.Blazor`; se o arquivo veio do Windows, rode `chmod +x` antes).

*   **Início**: o navegador padrão abre quando o servidor está pronto, em uma porta livre e só nesta máquina. Para escolher o endereço, defina `ASPNETCORE_URLS`. No Windows, não há janela de console.
*   **Instância única**: executar de novo abre o Studio que já está rodando.
*   **Encerramento**: o Studio encerra 10 segundos após o fechamento da última guia. Recarregar a página ou abrir outra guia nesse tempo cancela. O container do emulador continua rodando.
*   **Limitações**: o servidor só percebe que a conexão terminou, não o motivo. Se o navegador suspender a guia ou o computador dormir, o Studio pode encerrar com a guia ainda aberta; basta executar de novo. Se o navegador nunca conectar, o Studio continua ativo: execute de novo para abrir o navegador ou encerre o processo.
*   **Servidor convencional**: defina `Desktop:Enabled` como `false` no `appsettings.json` ou execute com `--Desktop:Enabled=false`. O navegador não abre e o Studio não encerra sozinho. `dotnet run` e a publicação sem `DesktopPublish` já funcionam assim; `Desktop:Enabled=true` liga o modo desktop neles.
*   **Não abriu?** Veja `startup-error.log` em `%LOCALAPPDATA%\MVFC.Apigee.Studio` (Linux: `~/.local/share/MVFC.Apigee.Studio`; macOS: `~/Library/Application Support/MVFC.Apigee.Studio`). No Windows, os erros também vão para o Visualizador de Eventos, em Aplicativo, origem `.NET Runtime`.

### Pasta dos Workspaces
Os workspaces e as coleções do HTTP Client ficam em `apigee-workspaces`, na pasta do usuário. Para usar outra, clique em **Escolher pasta** na página Workspaces. A escolha vale para as próximas aberturas e fica em `settings.json`, na pasta de dados do seu usuário (`%LOCALAPPDATA%\MVFC.Apigee.Studio` no Windows), então também sobrevive a atualizações. Mudar a pasta não move o que está na atual. A variável de ambiente `WorkspacesRoot`, quando definida, tem prioridade.

### Configuração
Opções em `src/MVFC.Apigee.Studio.Blazor/appsettings.json`:

| Chave | Finalidade |
| :--- | :--- |
| `ApigeeEmulator:BaseUrl` | Endereço de gerenciamento do emulador (padrão `http://localhost:8080`) |
| `ApigeeEmulator:Port` | Porta local publicada para a API de gerenciamento (padrão `8080`); deve coincidir com `BaseUrl` |
| `ApigeeEmulator:Image` | Imagem Docker sugerida na página Emulator |
| `ApigeeEmulator:StartupTimeoutSeconds` | Quanto tempo esperar pelo emulador após um start (padrão `120`) |
| `EmulatorRuntime:BaseUrl` | Endereço dos proxies implantados, sugerido pelo HTTP Client (padrão `http://localhost:8998`) |
| `ApigeeTemplates:DefaultTargetUrl` | URL de target dos proxies recém-criados |
| `Desktop:Enabled` | Abre o navegador e encerra com a última guia (padrão `true` só no aplicativo portátil) |

### Testes
Na raiz do repositório:
```bash
dotnet test --project tests/MVFC.Apigee.Studio.Tests
```

---

## 📄 Licença
Licenciado sob a [Apache License 2.0](LICENSE).
