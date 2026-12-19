# Triagem de issues do BetterJoy

Fontes: [Davidobot/BetterJoy](https://github.com/Davidobot/BetterJoy) (597
issues abertas, última release oficial v7.1/2019) e
[d3xMachina/BetterJoy](https://github.com/d3xMachina/BetterJoy) (fork LTS, 13
issues abertas). Mapeamento para os 3 alvos do projeto.

## Problema 1 — Analógico assimétrico / calibração

| Issue | Sintoma | Status no fork LTS |
|---|---|---|
| [#1063](https://github.com/Davidobot/BetterJoy/issues/1063) | Sticks não atingem o máximo no eixo positivo (X/Y) | Parcial: config de deadzone/range/anti-deadzone existe; validar faixa simétrica |
| [#588](https://github.com/Davidobot/BetterJoy/issues/588) | Centro dos 2 sticks apontando para cima/direita | Verificar leitura de calibração de usuário/fábrica |
| [#754](https://github.com/Davidobot/BetterJoy/issues/754) | Sem calibração fora do Cemu | Fork adicionou botão "Calibrate" — auditar cobertura |
| [#630](https://github.com/Davidobot/BetterJoy/issues/630)/[#954](https://github.com/Davidobot/BetterJoy/pull/954) | Fator de escala de stick configurável (StickScalingFactor) | Commit 461f5f8 do upstream **não** está na linha do fork — avaliar cherry-pick |
| [#1062](https://github.com/Davidobot/BetterJoy/issues/1062) | Drift de stick | Deadzone configurável no fork |

**Ação (Fase 4):** calibração de fábrica via SPI (subcomando 0x10) por stick,
normalização centro→deadzone→faixa→escala simétrica, fallback por software.

## Problema 2 — Loop desconecta/reconecta

| Issue | Sintoma | Status no fork LTS |
|---|---|---|
| [#667](https://github.com/Davidobot/BetterJoy/issues/667) | "Pro controller connected → Dropped → Removed dropped controller" em loop | Fork diz ter corrigido "connection/disconnection issues" e adicionou "instantly connect/disconnect" — validar com hardware |
| [#643](https://github.com/Davidobot/BetterJoy/issues/643) | Reconexão pós-desligamento não funciona (BT) | Validar handshake re-executável |
| [#678](https://github.com/Davidobot/BetterJoy/issues/678)/[#358](https://github.com/Davidobot/BetterJoy/issues/358) | Controle não detectado | Fork usa hidapi hotplug + HidHide — validar |
| [#900](https://github.com/Davidobot/BetterJoy/issues/900) | Desconexões quando o Steam também trata o controle | Conflito de "donos" — implementar detecção/aviso (Modelo C) |

**Ação (Fase 3):** notificações de device (hotplug hidapi já presente no fork —
auditar robustez), handshake idempotente, slot virtual estável, aviso de
conflito com Steam.

## Problema 3 — Input lag / engasgos

| Issue | Sintoma | Status no fork LTS |
|---|---|---|
| [#427](https://github.com/Davidobot/BetterJoy/issues/427) | ≈2 s de lag | Provável conflito/thread morta — validar pós-correções |
| [#900](https://github.com/Davidobot/BetterJoy/issues/900) | ≈300 ms + "gaps" (USB) | Idem |
| [#761](https://github.com/Davidobot/BetterJoy/issues/761) | Bateria baixa spamma recentralização de mouse/Game Bar | Verificar se o fork trata; corrigir se não |

**Ação (Fase 5):** instrumentar pipeline (HID read → process → submit),
submissão imediata por report, thread de prioridade alta, sem GC no hot path.

## Regressões que não podemos reintroduzir

| Issue | Sintoma | Nota |
|---|---|---|
| [#944](https://github.com/Davidobot/BetterJoy/issues/944) | Crash com "Enable Rumble" desligado (Win11) | Fix do upstream em b671563 ("fix null exception when enableRumble setting to false") — **não** está na linha do fork; cherry-pick obrigatório |
| [#943](https://github.com/Davidobot/BetterJoy/issues/943) | HIDGuardian quebra o Bluetooth do Windows | Fork já trocou HIDGuardian → HidHide; manter |
| [#513](https://github.com/Davidobot/BetterJoy/issues/513) | Crash ao ler controle USB | Validar com hardware |

## Fora do escopo do primeiro milestone

Suporte a controles de terceiros/knock-offs (#419, #646, #557), gyro→mouse
(#198), novos controles (N64 já no fork via #1138 do upstream — avaliar
cherry-pick junto com #1145), reescrever UI.
