# Release notes — BetterJoy 8.6.0 (linha comunitária melhorada)

Fork da linha LTS ([s5bug](https://github.com/s5bug/BetterJoy) /
[d3xMachina](https://github.com/d3xMachina/BetterJoy), v8.5) com correções
validadas em hardware real (Pro Controller oficial, USB e Bluetooth).

## Correções

**Reconexão (USB e BT)**
- Attach USB na 1ª tentativa: handshake primeiro (0x80 0x02), retry na 2ª
  handshake pós-baud e **MAC via subcomando 0x02 (device info)**, o mesmo
  caminho do driver hid-nintendo (o comando 0x01 herdado respondia de forma
  inconsistente e forçava reset + re-enumeração).
- Proteção contra loop de reconexão: 3 falhas em 30s pausam as tentativas
  (reproduzido com outro app segurando o controle).
- Sem reset HCI no attach por Bluetooth (desligava o controle — sintoma da
  issue #18 da LTS).
- Deadline real (1s) em vez de 10 tentativas fixas nas respostas de comando.

**Calibração dos analógicos**
- Parser da calibração de fábrica do chip corrigido: layout por slot conforme
  a documentação do protocolo (esquerda: máx/máx/centro/centro/mín/mín;
  direita: centro/centro/mín/mín/máx/máx), sem a rotação errada herdada.
- Deadzone do stick direito passa a usar o próprio stick.
- Validação com hardware: mín/máx medidos vs chip com erro ≤4%.
- 4 testes unitários de regressão do parser.

**LED do Home**
- LED **fixo a 100%** (como nativo/Steam), enviado uma única vez no evento
  Ready — o formato antigo pulsava a 6% com keepalive contínuo.
- Rotina única `Shutdown()` (home light → LEDs de jogador → power-off nativo
  HCI 0x00, encadeada nos ACKs do controle) compartilhada por três gatilhos:
  fechar o app, **segurar Home 1,5s** e **inatividade** (`PowerOffInactivity`,
  default 5 min).

**Rumble**
- Ganho configurável `RumbleStrength` (default 0.5) — o ganho total do fork
  era muito mais forte que o nativo.
- Fila dirigida por evento (acorda no enqueue; CPU ocioso ~0%).
- Supressão da rajada de sondagem do Windows/ViGEm nos primeiros 2s — conexão
  e desligamento silenciosos.

**Latência**
- Leitura de reports dirigida por evento (bloqueante no kernel em vez de
  non-blocking + sleep 5ms) e thread de recepção em `AboveNormal`.
- Pipeline medido: **0,01–0,05 ms p95** (o piso é a taxa do controle:
  ~15 ms/report no BT, ~8–16 ms no USB — igual ao Steam).

**Segurança e manutenibilidade**
- Auditoria de segurança de todos os componentes (forks, binários, drivers):
  veredito LIMPO, hashes documentados em `docs/security-audit.md`.
- Regra de projeto ADR-003: caminho nativo documentado, sem compensações —
  cada correção removeu código em vez de empilhar.
- Varredura de polling/spins em `docs/polling-audit.md`.

## Distribuição

Dois formatos (escolha conforme o caso):

| Arquivo | Requisito | Quando usar |
|---|---|---|
| `BetterJoy-8.6.0-win-x64.zip` (~10,6 MB) | .NET 11 Desktop Runtime (`winget install Microsoft.DotNet.DesktopRuntime.11`) | Recomendado: compatível com Smart App Control |
| `BetterJoy-8.6.0-win-x64-selfcontained.zip` (~85,8 MB) | nenhum | "Baixar e rodar" em máquinas sem SAC |

Ambos incluem os drivers (`Drivers\ViGEmBus...` e `Drivers\HidHide...`) e o
`NOTICE`. Instalação completa no `README.md`.

## Créditos

Base: BetterJoy © David Khachaturov (MIT) e a linha LTS comunitária
(d3xMachina, s5bug e contribuidores). Correções desta versão validadas com o
Pro Controller do usuário, seguindo a regra "parâmetros do controle lidos
diretamente do chip, sem recalibrações artificiais".

## Base

Rebased sobre o upstream de 19/12/2026 (d3xMachina 2a924fa): .NET 11 +
leitura HID bloqueante com interrupt (hidapi 0.16). Requer .NET 11 Desktop
Runtime no zip framework-dependent; o self-contained nao precisa de runtime.

