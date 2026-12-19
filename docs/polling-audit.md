# Varredura de padrões de polling e spins (ADR-003)

Auditoria do código herdado em busca de polling desnecessário, spins e
compensações — regra do `docs/adr-003-native-paths.md`. Estado em 2026-12-19.

## Corrigidos

| Local | Antes | Depois |
|---|---|---|
| `Joycon.SendCommands` (fila de rumble) | `Thread.Sleep(5)` — acordava **200×/s** por controle mesmo ocioso | `SemaphoreSlim` sinalizado em `SetRumble` (enqueue): acorda imediato com rumble novo (menos latência) e cai para 20 acordadas/s ocioso |
| `JoyconManager` (4×), `Logger`, `UdpServer` | `while (!channel.Writer.TryWrite(x)) { }` — canais **ilimitados** nunca bloqueiam: loops mortos | `TryWrite` direto |

## Candidatos mapeados (não aplicados ainda)

1. **Watchdog de reconexão** (`ReceiveReports`): detecta "erro prolongado" por
   polling do timer `timeSinceError` a cada iteração. O ideal seria reagir
   diretamente aos eventos de erro de leitura/escrita (código de retorno < 0).
   Mudança de maior risco — exige testes de reconexão em BT/USB.
2. **Loop de pausa** da thread de envio: `Thread.Sleep(10)` enquanto pausada
   (100/s durante pausas curtas). Poderia usar o mesmo sinal da fila; ganho
   pequeno porque pausas são raras (pedidos de LED/power off).
3. **`GetControllerIndex`**: `while(true)` sem teto — com 8+ controles
   simultâneos pode atribuir PadId > 7 (o fork documenta limite de 8).
   Hardening barato: limitar a busca a `NbControllersMax`.
4. **UdpServer**: `GC.AllocateArray(byte, 100, pinned: true)` por pacote de
   motion (apenas com clientes DSU conectados). Pool de buffers eliminaria as
   alocações pinadas.
5. **Logger**: aloca um objeto `LogEntry` por linha. Pool (ObjectPool já é
   dependência do projeto) reduziria GC — baixa prioridade.

## Decisões de não-mudança (justificadas)

- `ReceiveReports` é um loop de leitura HID com `ReadTimeout(100ms)` — leitura
  bloqueante por natureza, não é polling: volta assim que há dados.
- `Thread.Sleep(250)` nos retries de handshake/GetMAC: backoff deliberado com
  evidência de necessidade (o controle demora a assentar após a troca de baud).
- Refresh de UI (bateria, status) é dirigido por eventos (`BatteryChanged`,
  `ChargingChanged`) — sem timer.
