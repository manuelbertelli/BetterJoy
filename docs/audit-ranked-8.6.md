# Auditoria ranqueada — pós-rebase no upstream (2026-12-19)

Estado: `d3xMachina/master` @ 2a924fa (net11 + "read interrupt") + nossos
commits rebased (v8.6.0). Varredura do caminho quente (read → map → submit),
do logger e do servidor DSU, comparada com as referências canônicas
(hid-nintendo, dekuNukem, hidapi 0.16).

## Já resolvido (com evidência)

| Item | Evidência |
|---|---|
| Leitura HID | `BlockingRead` (timeout −1) + `InterruptRead` (upstream): thread dorme até o report; shutdown interrompe a leitura na hora — zero polling |
| Fila de rumble | sinal por evento (SemaphoreSlim) em vez de `Thread.Sleep(5)` — CPU ocioso ~0% |
| Spins mortos | `while(!TryWrite)` removidos (canais ilimitados nunca bloqueiam) |
| Pipeline input | 0,01–0,05 ms p95 medido em USB e BT |
| LEDs / shutdown | rotina única `Shutdown()`, 3 gatilhos, ACKs encadeados |
| Calibração | parser do chip validado ≤4% + 4 testes |
| Prioridade de thread | removida (sem evidência de ganho) |

## Oportunidades restantes — ranqueadas (impacto × esforço × risco)

| # | Oportunidade | Impacto | Esforço | Risco | Observação |
|---|---|---|---|---|---|
| 1 | **Pool de buffers pinned do UdpServer** (`GC.AllocateArray(ReportSize, true)` por pacote — só com cliente DSU/gyro conectado) | médio **quando há DSU** (Cemu/gyro): tira uma alocação pinada por report a ~66 Hz | baixo–médio | baixo | buffer contínuo por server loop em vez de por pacote; rota quente não é afetada quando não há clientes |
| 2 | **Watchdog de reconexão** — hoje checa `timeSinceError` a cada volta; poderia reagir direto ao `ReceiveError` | baixo (só em erro) | médio | médio | mexe em reconexão USB/BT — exige revalidar os ciclos; ganho real pequeno |
| 3 | **Loop de pausa** da thread de envio: `Thread.Sleep(10)` enquanto pausada (usar o mesmo sinal do semáforo) | baixo | baixo | baixo | pausas são raras (LED/power-off) |
| 4 | **`GetControllerIndex`** — `while(true)` sem teto; com 8+ controles pode dar `PadId` > 7 | muito baixo (não ocorre no uso) | baixo | baixo–médio | mexe na heurística de pareamento de JoyCons |
| 5 | **Logger** — `new LogEntry` por linha (canal + escritor assíncrono) | muito baixo (1 alloc por linha Info; debug suprimido em produção) | baixo | baixo | ObjectPool já é dependência |
| 6 | **`UdpControllerReport`** alocado por report quando há cliente DSU | baixo–médio | médio | médio | mesmo caminho do item 1 |

## Conclusão

O caminho de input não aloca, não dorme e não faz polling — os únicos
candidatos custam apenas com cliente DSU conectado (gyro) ou em caminho de
erro. **Nenhum justifica atrasar a publicação da 8.6.0.** Se quiser um ganho
mensurável além disso, o próximo passo é perfil de CPU sob carga
(`dotnet-trace`), que ainda não foi medido.

## Atualizações pendentes nos docs

- README: requisito virou **.NET 11 Desktop Runtime** (upstream subiu de
  net10 → net11 no rebase).
- Release notes 8.6.0: mencionar a base rebased (net11 + read interrupt).
