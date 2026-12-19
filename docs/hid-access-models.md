# Modelos de acesso HID: exclusivo vs compartilhado vs híbrido

Decisão de design sobre como o mapper acessa o controle físico (HID) no
Windows. Contexto: o Pro Controller/Joy-Cons são dispositivos HID; no Windows,
o Raw Input abre coleções HID de entrada em modo exclusivo por padrão, e um
`CreateFile` sem flags de share impede outros processos de abrir o mesmo
device.

## Modelo A — Exclusivo estrito (handle sem share)

Um único processo "dona" do dispositivo; os demais recebem
`ERROR_ACCESS_DENIED`.

| Vantagens | Desvantagens |
|---|---|
| Sem double input (na teoria) | **Frágil:** quem abrir primeiro ganha; a ordem de abertura decide quem funciona |
| | Na reconexão, o Windows pode entregar o novo device node a outro processo antes do mapper → loop "Dropped" ([#667](https://github.com/Davidobot/BetterJoy/issues/667), [#643](https://github.com/Davidobot/BetterJoy/issues/643)) |
| | Com o Steam segurando o device, o mapper nem conecta ([#900](https://github.com/Davidobot/BetterJoy/issues/900)) |

## Modelo B — Compartilhado total (sem exclusividade)

Todo processo lê o HID raw; o mapper expõe também o XInput virtual.

| Vantagens | Desvantagens |
|---|---|
| Nunca falha na abertura | **Double input:** o jogo vê o controle raw (DirectInput) + o virtual (XInput) e pode somar/duplicar entradas |
| Zero driver extra (simplicidade máxima) | O jogo lê valores **sem a nossa calibração** → o stick assimétrico volta mesmo com o mapper perfeito |
| | Concorrência de reads entre processos → jitter; outro processo abrindo exclusivo pode derrubar nossas leituras no meio da sessão |

## Modelo C — Exclusividade por visibilidade (híbrido) ← ESCOLHIDO

O mapper abre o handle em **modo compartilhado** (cooperativo — nunca disputa
`EBUSY`), e um **driver de filtro** (HidHide hoje; HIDGuardian antes) esconde o
dispositivo físico de todos os processos **exceto** o mapper. O jogo enxerga
apenas o XInput virtual.

| Vantagens | Desvantagens |
|---|---|
| Robusto na reconexão (o filtro sobrevive à re-enumeração; o mapper só reabre o novo node) | Requer instalar driver de filtro em kernel (admin/UAC) |
| Sem double input: visibilidade exclusiva no nível do driver | Requer whitelist do nosso executável no HidHide |
| Uma única fonte de calibração (a nossa) | Se dois "donos" existirem (mapper + Steam), um fica invisível — exige detecção/aviso |

## O que o Steam faz (e a dor que passou)

O Steam usa o Modelo C: o client reivindica o dispositivo no nível do driver,
jogos veem só o virtual, e a calibração é aplicada pelo Steam. A dor
documentada do caminho até lá: freeze/crash do client em reconexão BT
([Steam Community](https://steamcommunity.com/app/353370/discussions/2/1815422173049294380/))
e calibração bagunçada em Switch BT
([bazzite#3442](https://github.com/ublue-os/bazzite/issues/3442)).
Ou seja: nem o Steam confia em open exclusivo cru — a exclusividade dele é de
**visibilidade**, com investimento pesado em sessão/reconexão.

## Decisão

**Modelo C.** "Não exclusivo" apenas no handle (para nunca morrer em `EBUSY`
ou ordem de abertura); exclusivo na visibilidade (HidHide), onde a
exclusividade realmente paga. Quando o Steam estiver configurado para tratar o
controle Switch, detectamos e orientamos (desligar a config de Switch no Steam
ou usar HidHide) — nunca disputamos o dispositivo.

## Notas operacionais

- HIDGuardian está morto e o driver antigo está presente (STOPPED) nesta
  máquina — remover/recomendar remoção.
- HidHide instalado (1.5.230); ViGEmBus instalado (1.22.0, EOL mas funcional).
- A migração futura de ViGEmBus → VirtualPad (Nefarius, pre-release) será
  isolada atrás de uma interface `IVirtualController`.
