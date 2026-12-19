# ADR-001 — Base do código: fork da linha LTS (s5bug → d3xMachina)

**Status:** aceito (2026-12-19)
**Contexto:** precisamos de um mapper de Switch modernizável, sob licença
permissiva, com menos bugs que o BetterJoy v7.1 oficial (estagnado desde 2019,
597 issues abertas).

## Decisão

Fork do BetterJoy com base em **s5bug/master** (`be4af07`), que é um
superconjunto de **d3xMachina/master** (`1b13a1a7`, linha LTS v8.5 com releases
e tracker) + 2 commits próprios (merge da linha LTS + opção "Minus → Share").
A base escolhida é `net10.0-windows`, usa hidapi (fork com hotplug),
ViGEmBus via Nefarius.ViGEm.Client 2.0.1 (fork local) e HidHide.

## Critérios considerados

| Critério | upstream Davidobot | d3xMachina | s5bug |
|---|---|---|---|
| Última atividade | jul/2024 (3 commits isolados) | jun/2026 | ago/2026 |
| .NET | Framework 4.6.1 | 10 | 10 |
| Reconexão por hotplug | não | sim | sim |
| HidHide (substitui HIDGuardian) | não | sim | sim |
| Calibração de fábrica (SPI) | parcial | sim | sim |
| Deadzone/range/anti-deadzone | não | sim | sim |
| Releases + issue tracker | v7.1/2019 | v8.5.0a + 13 issues | sem releases próprios |
| Histórico auditável | — | 439 commits acima do upstream | +2 |

## Consequências

- Mantemos os 3 remotes (`upstream`, `d3xmachina`, `s5bug`) para portar fixes:
  **obrigatórios**: `b671563` (#1145, crash com rumble off) e, se aplicável,
  `461f5f8` (#954, StickScalingFactor — verificar sobreposição com os novos
  controles de deadzone/range) e `8890b05` (#1138, N64 — o fork diz já ter
  suporte a N64; validar).
- Build sem Visual Studio: DLLs nativos via release oficial (hidapi) e via
  histórico do fork ViGEm.NET (ViGEmClient); ver `scripts/bootstrap-build.ps1`.
- Todos os créditos MIT preservados (`NOTICE`, cabeçalhos de licença).
- A auditoria de segurança dos diffs está em `docs/security-audit.md`.

## Alternativas rejeitadas

- **Projeto do zero:** reimplementaria 8 anos de protocolo (JoyCons, pairing,
  gyro/DSU, rumble, SNES/N64) sem ganho funcional; só faria sentido para
  mudar de stack (ex.: Rust) — custo não justificado pelo objetivo.
- **d3xMachina como base direta:** idêntico ao s5bug menos 2 commits úteis;
  manter s5bug dá o mesmo conteúdo com menos portes.
