# Como o Steam Input resolve os 3 problemas do BetterJoy

Análise comparativa entre a arquitetura do Steam Input e a do BetterJoy v7.1
(upstream Davidobot), com foco nos 3 problemas relatados: analógico assimétrico,
loop desconecta/reconecta e input lag. Fontes citadas ao final.

## 1. Calibração dos analógicos (stick "travado" de um lado)

**BetterJoy v7.1:** aplica coeficientes fixos por tipo de controle (um conjunto
de fatores de escala/offset embutidos no código, mais o coeficiente de
"calibração de usuário" lido uma única vez na conexão). O resultado: em muitos
controles os valores XInput não alcançam ±100% simétricos — sintoma exato das
issues [#1063](https://github.com/Davidobot/BetterJoy/issues/1063) (não atinge
o máximo no eixo positivo), [#588](https://github.com/Davidobot/BetterJoy/issues/588)
(centro errado), [#754](https://github.com/Davidobot/BetterJoy/issues/754)
(calibração inexistente fora do Cemu) e [#630/#954](https://github.com/Davidobot/BetterJoy/issues/630)
(falta de fator de escala configurável).

**Steam:** lê a **calibração de fábrica gravada na SPI flash do próprio
controle** (o Pro Controller armazena centro/faixa por stick; o Steam lê via
os mesmos subcomandos HID usados por homebrew — no BT, subcomando 0x10 de
leitura de SPI) e monta um mapeamento **por controle** (centro → deadzone →
faixa mín/máx → escala → curva de resposta). A calibração é feita pelo Steam,
não confiada ao jogo. Evidência de que o Steam mexe ativamente na calibração de
controles Switch: [bazzite#3442](https://github.com/ublue-os/bazzite/issues/3442)
("Steam messes up the calibration of Nintendo Switch bluetooth controllers").

**Lições para nós:**
- Nada de coeficiente único por modelo: centro/mín/máx **por stick, por
  controle**, lidos da SPI de fábrica (com fallback de calibração por software).
- Pipeline fixo e testável: raw 12-bit → normalização → deadzone → escala
  simétrica → anti-deadzone/curva opcional → int16 XInput.
- Configuração exposta ao usuário (deadzone/range/anti-deadzone), como o fork
  LTS já começou a fazer.

## 2. Reconexão e visibilidade do dispositivo

**BetterJoy v7.1:** abre o HID com HIDSharp, escaneia por timer e não lida bem
com a re-enumeração do Windows após cada reconexão BT (o handle antigo morre e
o app não refaz o handshake completo). Com o Steam também ativo, os dois
disputam o dispositivo. Sintomas: loop "Pro controller connected → Starting
poll thread → Dropped → Removed dropped controller" das issues
[#667](https://github.com/Davidobot/BetterJoy/issues/667),
[#643](https://github.com/Davidobot/BetterJoy/issues/643),
[#678](https://github.com/Davidobot/BetterJoy/issues/678),
[#358](https://github.com/Davidobot/BetterJoy/issues/358) e
[#900](https://github.com/Davidobot/BetterJoy/issues/900).

**Steam:** o client **reivindica o dispositivo no nível do driver** (filtro
hid próprio), o que garante que só ele enxerga o controle físico; jogos veem
apenas o dispositivo virtual. A reconexão é tratada com notificações de
dispositivo e **re-handshake completo** (modo de report, IMU, bateria, estado
de rumble). O Steam também sofreu nesse caminho: relatos de freeze/crash do
client durante reconexão BT do Pro Controller (ex.:
[thread no Steam Community](https://steamcommunity.com/app/353370/discussions/2/1815422173049294380/)).

**Lições para nós:**
- Não brigar por handle exclusivo (frágil); usar **exclusividade por
  visibilidade**: abrir em modo compartilhado + **HidHide** escondendo o
  dispositivo físico de tudo exceto do mapper (substitui o HIDGuardian morto).
- Notificações de chegada/remoção de dispositivo (`RegisterDeviceNotification`
  / hotplug do hidapi) em vez de scan por timer.
- Handshake idempotente e re-executável; manter o slot XInput virtual estável
  durante a ausência do controle.
- Detectar conflito com o Steam e orientar o usuário (desligar a configuração
  de Switch no Steam ou deixar o HidHide resolver), nunca disputar.

## 3. Latência

**BetterJoy v7.1:** pipeline user-mode com loop de polling próprio +
submissão ao ViGEmBus; conflitos com o Steam (dupla captura) e spam de eventos
em bateria baixa geram engasgos. Issues:
[#427](https://github.com/Davidobot/BetterJoy/issues/427) (≈2 s de lag),
[#900](https://github.com/Davidobot/BetterJoy/issues/900) (≈300 ms, com "gaps"),
[#761](https://github.com/Davidobot/BetterJoy/issues/761) (spam em bateria baixa).

**Steam:** pipeline enxuto no rate nativo do dispositivo; device virtual em
kernel; sem dupla captura porque o controle físico só o Steam vê. O piso
físico é o mesmo para os dois: **o Pro Controller reporta ≈ 66 Hz por BT** —
não há como superar isso por software; o que dá para zerar é a latência
**adicionada pelo app** (≤ 1 intervalo de report ≈ 15 ms) e os engasgos
(conflito, threads morrendo, spam).

**Lições para nós:**
- Medir antes de otimizar (timestamps no pipeline: leitura → processamento →
  submissão), com A/B documentado (Steam vs BetterJoy v7.1 vs nosso build).
- Thread de polling em prioridade alta, submissão imediata a cada report novo,
  sem timers fixos, sem GC no hot path.
- Eliminar as causas dos "gaps" (reconexão, conflito, spam de bateria baixa).

## Referências

- Steamworks: [Steam Input gamepad emulation best practices](https://partner.steamgames.com/doc/features/steam_controller/steam_input_gamepad_emulation_bestpractices)
- Steam Input intercepta o HID e injeta XInput virtual: [Microsoft Q&A](https://learn.microsoft.com/en-gb/answers/questions/4119027/pro-switch-controller-connects-to-bluetooth-but-wi)
- Steam bagunçando calibração de Switch BT: [bazzite#3442](https://github.com/ublue-os/bazzite/issues/3442)
- Reconexão BT travando o client Steam: [Steam Community thread](https://steamcommunity.com/app/353370/discussions/2/1815422173049294380/)
- Issues BetterJoy: #1063, #588, #754, #630, #954, #667, #643, #678, #358,
  #900, #427, #761, #944, #943 (links inline acima).
- ViGEmBus EOL (nov/2023, conflito de marca; sucessor VirtualPad):
  [Nefarius EOL statement](https://docs.nefarius.at/projects/ViGEm/End-of-Life/)
- HidHide: [nefarius/HidHide](https://github.com/nefarius/HidHide)
