# Baseline de latência e validação de calibração (hardware real)

Medições com o Pro Controller do usuário (USB, firmware oficial), build local
do fork com as correções de Fase 3/4. Ambiente limpo (Steam/RetroArch
fechados). Log de debug: `BetterJoy.dll.config` com `DebugType=All`.

## 1. Latência do pipeline (Fase 2/5)

Instrumentação: timestamp no início de `ProcessInputReport` (pós-leitura HID)
até o fim de `UpdateInput` (pós-submissão ao ViGEmBus), agregado a cada 5s.

| Métrica | Valor medido |
|---|---|
| Média | **0,01–0,02 ms** |
| p95 | **0,02 ms** |
| Máx | 0,2 ms |
| Amostras por janela | ~350 (≈70 Hz) |
| Report gaps (>2,5× média) | raros, 39–40 ms vs média 14 ms |

**Conclusão:** a latência adicionada pelo app é sub-milissegundo (meta: ≤15 ms
p95 — folga de ~750×). O custo dominante é a taxa de report do controle
(≈66 Hz BT / 60–120 Hz USB), igual para o Steam. A base LTS do fork
(submissão imediata por report + diff de estado + `AutoSubmitReport=false`)
já implementava o pipeline enxuto; nossa contribuição foi medir e provar.

## 2. Validação da calibração dos sticks (Fase 4)

Bytes crus lidos da SPI do controle (calibração de fábrica, user cal vazia
= `FF...`):

```
Factory stick cal raw: F4 85 64 95 D7 78 57 56 64 CE 17 7E F0 95 63 E6 C5 5C
```

Decodificação manual (referência dekuNukem `spi_flash_notes.md`) **bate 100%**
com o parser corrigido:

| Slot | Campos (offsets do centro) |
|---|---|
| Esquerdo | XMax=1524, YMax=1608, XCenter=1941, YCenter=1933, XMin=1623, YMin=1605 |
| Direito | XCenter=1998, YCenter=2017, XMin=1520, YMin=1593, XMax=1510, YMax=1484 |

Faixas absolutas previstas vs medidas (deflexão manual completa, 2606 amostras):

| Eixo | Mín. medido | Mín. previsto | Máx. medido | Máx. previsto | Erro |
|---|---|---|---|---|---|
| L-X | 289 | 318 | 3499 | 3465 | ~1% |
| L-Y | 208 | 328 | 3693 | 3541 | ~4% |
| R-X | 548 | 478 | 3526 | 3508 | ~2% |
| R-Y | 367 | 424 | 3564 | 3501 | ~2% |

Centro em repouso: L=(1850,1929), R=(1994,1989) vs centro de fábrica
L=(1941,1933), R=(1998,2017) — desvio ≤91 raw (≈2% da faixa), dentro do
deadzone de 15%.

**Conclusão:** o parser anterior do stick direito (rotação mod-9 + ordem de
campos errada) produzia faixas fisicamente impossíveis (máx < mín) — causa
direta do "stick travado de um lado". O parser corrigido reproduz a física
real do controle com erro ≤4% (diferença esperada: o limite mecânico vai
além do ponto calibrado de fábrica).

## 3. Reconexão (Fase 3)

- Attach completo **na 1ª tentativa** após correção (handshake primeiro +
  retry na 2ª handshake pós-baud): ~2s do connect ao Ready.
- Proteção contra loop: após 3 falhas em 30s, o app para de tentar e espera a
  próxima janela (evita ciclo infinito quando outro programa segura o
  controle — reproduzido com o RetroArch aberto).
- Soft-reconnect do fork funciona (1 ocorrência observada, recuperação limpa).

## 4. Validação Bluetooth (release beta5)

Sessão BT completa (pareamento + connect + close), resumo via
`scripts/analyze-log.ps1`:

| Métrica | Valor |
|---|---|
| Attach na 1ª tentativa | ✔ (~2s até Ready) |
| Falhas de attach / drops / soft-reconnects / loop pauses | **0 / 0 / 0 / 0** |
| Erros | 0 |
| Latência pipeline (BT, ~66 Hz) | avg 0,05 ms · p95 0,09 ms · máx 0,6 ms |
| Report gaps (>2,5× média) | 1 (44 ms — jitter normal de BT) |
| Calibração | mesmos valores do chip via BT ✔ |
| LED off no close | ACK do controle confirmado (`Echo 38`) ✔ |

**Pendente:** ciclos de desligar/religar o controle (power off pelo Home →
reconectar por botão) para fechar a validação do problema (B) em BT.

## 5. Pendências observadas

- Ciclos de power off/on por Bluetooth (pendente de teste com o usuário).
- Comparativo A/B com o Steam em jogo real (pendente).
