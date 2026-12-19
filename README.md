# Better-BetterJoy

Fork modernizado do **BetterJoy** (MIT) — mapper para controles Nintendo Switch no
Windows. Baseado na linha LTS comunitária ([s5bug](https://github.com/s5bug/BetterJoy) /
[d3xMachina](https://github.com/d3xMachina/BetterJoy), v8.5), com correções próprias
validadas com um Pro Controller real.

O objetivo do projeto: **reproduzir o comportamento nativo do controle no XInput
virtual, lendo os parâmetros direto do chip** (calibração de fábrica, deadzone,
range) — a mesma abordagem do Steam Input — sem recalibrações artificiais.

## Correções aplicadas nesta linha

| Área | Problema | Correção |
|---|---|---|
| Attach USB | Falhava na 1ª conexão (ACKs perdidos entre reports antigos; ordem de init e leitura de MAC erradas) | Handshake primeiro (0x80 0x02) + retry com delay na 2ª handshake pós-baud + **MAC via subcomando 0x02 (device info, como no hid-nintendo)** + deadline real (1s) em vez de 10 tentativas fixas |
| Reconexão | Loop infinito connect→drop quando outro app segura o controle (ex.: RetroArch) | Proteção: 3 falhas em 30s pausam as tentativas até a próxima janela |
| Stick direito | Faixas de calibração impossíveis (máx < mín) por parser rotacionado/errado | Decodificação correta dos 9 bytes por slot conforme o layout documentado do chip (esquerda: máx/máx/centro/centro/mín/mín; direita: centro/centro/mín/mín/máx/máx) + deadzone do stick direito usando o próprio stick |
| LED do Home | Pulsava fraco (intensidade 6%, 15 ciclos); não apagava ao fechar; sem desligamento limpo | LED **fixo a 100%** enviado uma vez no evento Ready; **rotina única `Shutdown()`** (home light → LEDs de jogador → power-off nativo HCI 0x00, encadeada nos ACKs do controle) disparada por: fechar o app, **segurar Home 1,5s** ou **inatividade** (`PowerOffInactivity`, default 5 min) |
| Rumble | Muito forte vs nativo; fila varrida por polling (200×/s mesmo ocioso); rajada de sondagem na conexão | Ganho configurável `RumbleStrength` (default 0.5), fila **dirigida por evento**, e supressão da sondagem do Windows/ViGEm nos primeiros 2s — conexão e desligamento **silenciosos** |
| Latência | — | Instrumentação no pipeline: read→submit ≈ **0,02 ms** (p95); ver `docs/latency-baseline.md` |
| Drivers | HIDGuardian morto (quebrava o BT, #943) | HidHide (substituição já presente na base LTS; mantida) |

Validação de calibração com hardware real: mín/máx medidos vs previstos pelo chip
com erro ≤4% (ver `docs/latency-baseline.md`).

## Instalação (usuário)

1. Instale os drivers da pasta `Drivers\` (requer admin):
   - `ViGEmBus_1.22.0_x64_x86_arm64.exe`
   - `HidHide_1.5.230_x64.exe` (recomendado: esconde o controle físico dos jogos)
2. Reinicie o PC (o instalador do HidHide reinicia sozinho em modo silencioso).
3. Instale o **.NET 11 Desktop Runtime** (o build é framework-dependent, o que
   o deixa compatível com o Smart App Control do Windows):
   `winget install Microsoft.DotNet.DesktopRuntime.11`
4. Execute `BetterJoy.exe`.
5. Conecte o controle (USB ou Bluetooth).
6. **Steam:** se o Steam estiver com "Switch Pro Configuration Support" ativo,
   desligue essa opção ou deixe o HidHide resolver — dois donos para o mesmo
   controle causam desconexões.

## Configuração

`BetterJoy.dll.config` (valores padrão):

- `RumbleStrength` (0.5): ganho do rumble (0–1) — aumente se quiser mais força.
- `HomeLEDOn` (true): LED do Home fixo a 100% (nativo).
- `StickLeft/RightDeadzone` (0.15), `StickLeft/RightRange` (0.90),
  `StickLeft/RightAntiDeadzone` (0): controles por stick.
- `UseHidHide` (true): exclusividade por visibilidade (Modelo C — ver
  `docs/hid-access-models.md`).
- `MotionServer`/`IP`/`Port` (true / 127.0.0.1 / 26760): servidor DSU/Cemuhook
  para gyro — **mantenha em 127.0.0.1** salvo se souber o que faz.
- `DebugType` (none): `All` para diagnóstico.

## Build (desenvolvedor)

```powershell
# 1. dependências: git, SDK .NET 11 (scripts/bootstrap-build.ps1 usa
#    %LOCALAPPDATA%\Microsoft\dotnet se instalado via dotnet-install)
pwsh -File scripts\bootstrap-build.ps1        # build baseline
& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" test tests\BetterJoy.Tests\BetterJoy.Tests.csproj -c Release
& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" publish BetterJoy\BetterJoy.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o release
pwsh -File scripts\analyze-log.ps1 -Path release\LogDebug.txt   # resumo de uma sessão de debug
```

Sem Visual Studio/MSVC: os DLLs nativos (hidapi x86/x64) vêm do release oficial
v8.5.0a e o ViGEmClient vem do histórico do fork ViGEm.NET (hashes em
`docs/security-audit.md`).

## Documentação

- `docs/steam-input-analysis.md` — como o Steam resolve calibração/visibilidade/reconexão/latência
- `docs/hid-access-models.md` — exclusivo vs compartilhado vs híbrido (Modelo C)
- `docs/issue-triage.md` — mapa dos bugs → issues do upstream/forks
- `docs/latency-baseline.md` — medições e validação com hardware real
- `docs/security-audit.md` — auditoria de todos os componentes usados
- `docs/polling-audit.md` — varredura de polling/spins (corrigidos + candidatos)
- `docs/adr-001-base-fork.md`, `docs/adr-002-driver-layer.md`, `docs/adr-003-native-paths.md` — decisões

## Smart App Control (Windows 11)

Os binários deste projeto **não são assinados**. Em máquinas com o **Smart App
Control ativo**, o Windows pode bloquear o executável ou a `BetterJoy.dll`
("não é possível confirmar quem publicou"). Em máquinas sem SAC (a maioria),
tudo funciona normalmente.

Opções em máquina com SAC ativo:
- desligar o SAC (Configurações → Segurança do Windows → Controle de aplicativos
  e navegador → Smart App Control) — decisão do usuário; não é reversível sem
  reset do Windows;
- ou usar um build já aprovado pelo SAC (o build de desenvolvimento via host do
  dotnet é aceito), executando: `"C:\Program Files\dotnet\dotnet.exe" BetterJoy.dll`.
- a solução definitiva para distribuição é **assinatura de código** (certificado).

**Plano de assinatura futura:** quando o projeto crescer, o caminho gratuito
para open-source é o **SignPath Foundation** — assina o exe e a DLL no GitHub
Actions (build → SignPath → release assinada), o que elimina o bloqueio do
SAC. Ferramentas de referência: `SignPath` (signpath.org) e o plugin
`signpath/github-action-submit-signing-request`. Até lá, a orientação é a
mesma dos oficiais: binário não-assinado + desligar o SAC em máquinas que o
tenham ativo.

## Pendências conhecidas

- **Cemu/gyro:** o MAC do controle passou a ser o canônico (igual ao kernel
  Linux, `1E:32:BE:09:55:D0` no controle de teste) — se o Cemu estava pareado
  com o MAC antigo (invertido), basta selecionar o controle de novo.
- Validação em jogo real: **aprovada pelo usuário** (precisão, resposta,
  conexão e rumble — "parece o console").

## Licença

MIT (BetterJoy, © David Khachaturov) — fork com melhorias, mesma licença.
Créditos completos no `NOTICE` e nos cabeçalhos.
