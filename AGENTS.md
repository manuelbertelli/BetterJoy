# AGENTS.md — Acordo de trabalho deste repositório

Regras permanentes para qualquer agente que trabalhe neste repo (BetterJoy 8.6+,
linha comunitária sobre a LTS d3xMachina/s5bug). O usuário pediu que estas
regras sejam seguidas proativamente, sem precisar cobrar uma a uma.

## Antes de QUALQUER release, push ou tag
1. `git fetch --all` e comparar com o upstream (`d3xmachina/master`,
   `s5bug/master`, `upstream/master`). Se o upstream avançou, rebasear/integrar
   ANTES de publicar.
2. Rodar build + testes (`dotnet test tests/BetterJoy.Tests`).
3. Conferir que os artefatos (zips) foram gerados do código commitado.

## Antes de declarar uma otimização ou "não há mais nada a melhorar"
1. Cruzar com as referências canônicas: `hid-nintendo` (kernel Linux),
   dekuNukem (spi_flash_notes, bluetooth_hid_notes), o próprio upstream.
2. Medir antes/depois (logs de latência, gaps, CPU) e reportar número.
3. Nunca mudar parâmetro sem evidência (prioridade de thread, timeouts,
   ganhos): a regra do ADR-003 é **remover compensações**, não empilhar.
4. Entregar uma **lista ranqueada** das oportunidades restantes (impacto,
   esforço, risco), em vez de parar no primeiro "funciona".

## Princípios de código (ADR-003)
- Caminho nativo documentado > compensação (retry/keepalive/timer).
- Comandos em **eventos/transições**, não em timers.
- Parâmetros do controle (calibração, deadzone, range) são **lidos do chip**;
  ganhos de adaptação (ex.: RumbleStrength) são explícitos e configuráveis.
- `Shutdown()` é a única rotina de desligamento (fechar app, Home 1,5s,
  inatividade) e é encadeada nos ACKs.
- Toda correção de bug de protocolo ganha teste de regressão quando possível.

## Validação
- Só afirmar que algo funciona com evidência: log, teste, ou o usuário no
  hardware real (Pro Controller oficial, USB e BT).
- Ao final de cada fase, atualizar `docs/` (ADR, latência, auditoria) e o
  README; registrar pendências reais.

## Publicação
- Builds ficam fora do git (anexos da Release); o repo guarda fonte + docs.
- Versão e notas em `docs/release-notes-*.md`; tag anotada `vX.Y.Z`.
- SAC: binários não-assinados; plano de assinatura futura é o SignPath
  Foundation (ver README).
