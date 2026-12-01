# Az CLI Desktop Manager

Aplicação desktop nativa em **.NET 10 + Avalonia UI (C#)** para gerenciar autenticação, subscriptions, tenants, perfis isolados, defaults e nuvens do **Azure CLI (`az`)** com interface em **Português (Brasil)** e integração completa com a **bandeja do sistema (System Tray)**.

## Funcionalidades

- **Visão Geral (Dashboard)**: exibe conta autenticada, subscription ativa (com apelido, tag/cor e faixa de alerta para ambientes críticos como Produção), tenant ativo, nuvem, perfil ativo, validade do token e atalho rápido para subscriptions favoritas.
- **Gerenciamento de Subscriptions**: busca instantânea, filtros por favoritas/habilitadas/tenant/tag, troca com 1 clique (`az account set`), sincronização direta do Azure (`az account list --refresh`), apelidos e tags coloridas personalizáveis.
- **Gerenciamento de Tenants**: listagem via `az account tenant list` enriquecida com contagem de subscriptions, filtro cruzado de subscriptions por tenant, favoritos/tags e login direto no tenant (navegador ou Device Code).
- **Autenticação & Service Principals**:
  - Login interativo via navegador (`az login` / `--tenant` / `--allow-no-subscriptions`) com cancelamento.
  - Login via **Device Code** (`--use-device-code`) com modal em tempo real exibindo o código, URL e botão de copiar + abrir navegador.
  - Cadastro e login em 1 clique com **Service Principals** (Client Secret protegido localmente com **Windows DPAPI** ou Certificado `.pem`/`.pfx`).
  - **Inspeção de Token** (`az account get-access-token`) para ARM, Microsoft Graph, Key Vault, Storage ou recurso customizado, exibindo validade e contagem regressiva.
  - **Logout (`az logout`)** e limpeza de cache (`az account clear`) com confirmação.
- **Perfis Isolados com Swap em `~/.azure`**: mantenha múltiplas contas/tenants logados simultaneamente sem precisar relogar. A troca atualiza atomicamente apenas os arquivos de sessão/configuração dentro de `%USERPROFILE%\.azure` (preservando `cliextensions/`, `logs/` e caches auxiliares, com backup pré-troca e rollback automático), refletindo imediatamente inclusive em terminais já abertos.
- **Defaults do CLI**: gerencie `group` (com carregamento de Resource Groups da subscription ativa), `location` (com carregamento das regiões Azure) e outros defaults via `az configure --defaults`.
- **Nuvens Azure**: visualize endpoints e alterne entre `AzureCloud`, `AzureUSGovernment`, `AzureChinaCloud` e nuvens customizadas (`az cloud set`).
- **Sincronização Externa em Tempo Real**: monitora `%USERPROFILE%\.azure` via `FileSystemWatcher` (com debounce) para detectar mudanças executadas em terminais externos, atualizando UI, System Tray e snapshot do perfil ativo automaticamente.
- **Histórico de Comandos `az`**: registra todos os comandos executados pelo app com duração, status, stdout/stderr e **mascaramento automático de senhas (`-p`/`--password`) e tokens (`accessToken`)**.
- **System Tray & Preferências**: menu de troca rápida de perfis e subscriptions na bandeja do sistema, minimização para o tray ao fechar, tema seguindo o sistema (com alternância Claro/Escuro) e opção de iniciar com o Windows (`--minimized`).

## Pré-requisitos

- **Windows 10/11** (recomendado para Windows DPAPI e inicialização com o Windows)
- **.NET 10 SDK**
- **Azure CLI (`az`)** instalado

## Como Executar

```powershell
# Restaurar, compilar e executar testes unitários
dotnet build AzCliDesktopManager.sln
dotnet test AzCliDesktopManager.sln

# Iniciar a aplicação desktop
dotnet run --project src\AzCliManager.App\AzCliManager.App.csproj
```

Para iniciar já minimizado na bandeja do sistema:

```powershell
dotnet run --project src\AzCliManager.App\AzCliManager.App.csproj -- --minimized
```

## Publicar Executável Único (.exe) e Atalho na Área de Trabalho

Para gerar um único arquivo `AzCliDesktopManager.exe` (sem DLLs soltas) pronto para mover para qualquer pasta ou criar atalho na Área de Trabalho:

```powershell
# Gera publish\win-x64\AzCliDesktopManager.exe
.\scripts\publish-exe.ps1

# Gera o .exe e cria automaticamente o atalho "Az CLI Manager" na Área de Trabalho
.\scripts\publish-exe.ps1 -CreateDesktopShortcut

# Opcional: gerar versão totalmente autocontida (não exige .NET 10 instalado em outro PC)
.\scripts\publish-exe.ps1 -SelfContained -CreateDesktopShortcut
```

Ou manualmente via `dotnet publish`:

```powershell
dotnet publish src\AzCliManager.App\AzCliManager.App.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -o publish\win-x64
```

## CI/CD e Releases Automáticas (GitHub Actions)

O repositório conta com dois workflows prontos no GitHub Actions (usando o runner gratuito `windows-latest`):

- **CI (`.github/workflows/ci.yml`)**: executado em todo push/PR para `main`, restaura pacotes, compila em `Release`, roda todos os testes unitários e valida a geração do `.exe`.
- **Release (`.github/workflows/release.yml`)**: disparado automaticamente ao publicar uma tag `v*` (ou manualmente via **Actions → Release Windows Executable → Run workflow**). Executa todos os testes como gate e publica na página de **Releases** do GitHub:
  - `AzCliDesktopManager-vX.Y.Z-win-x64-standalone.exe` (executável único autocontido — não exige .NET 10 instalado)
  - `AzCliDesktopManager-vX.Y.Z-win-x64.exe` (executável único compacto — exige .NET 10 instalado)
  - `SHA256SUMS.txt` (hashes SHA-256 dos binários)

Para disparar uma nova release via tag:

```powershell
git tag v1.0.0
git push origin v1.0.0
```

## Arquitetura

- `src/AzCliManager.Core`: modelos de domínio, parsers resilientes (`AzJsonParsers`, `DeviceCodeParser`), `CommandSanitizer`, `AzCliRunner` (detecção do Python embutido do Azure CLI MSI para execução direta sem `cmd.exe`), `AzCliService`, `DpapiSecretProtector`, `JsonAppStateStore`, `ProfileSwapService`, `AzureDirWatcher` e `WindowsStartupService`.
- `src/AzCliManager.App`: aplicação Avalonia UI (FluentTheme, MVVM com `CommunityToolkit.Mvvm`, System Tray dinâmico e diálogos modais).
- `tests/AzCliManager.Core.Tests`: testes unitários xUnit totalmente isolados (não alteram `%USERPROFILE%\.azure`).
