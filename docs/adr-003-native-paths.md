# ADR-003 — Princípio: caminho nativo documentado, sem compensações

**Status:** aceito (2026-12-19, proposto pelo usuário e validado 4× no projeto)

## Contexto

O código herdado do BetterJoy (v7.1 e forks) carrega camadas de compensação
sobre acessos incorretos ao protocolo do controle: retries, keepalives,
timers, e decodificações erradas. Cada "bug" que resolvemos até aqui seguiu o
mesmo padrão: **a correção foi remover a compensação e usar o caminho nativo
documentado**, não empilhar mais código.

Exemplos no projeto:

| Sintoma | Causa raiz | Correção |
|---|---|---|
| MAC falhava na 1ª conexão (exigia reset HCI + re-enumeração) | Usava o comando USB 0x01, que o controle responde de forma inconsistente | Subcomando 0x02 (device info), como no hid-nintendo — 3/3 conexões na 1ª tentativa |
| Stick direito com faixas impossíveis (máx < mín) | Parser com rotação mod-9 + ordem de campos errada | Decodificação correta por slot (dekuNukem) — erro ≤4% vs físico |
| LED do Home apagado/pulsante | Formato pulsante que expira (intensidade 6%, 15 ciclos) + keepalive de 1,25s para compensar | Formato permanente 100% (um comando, não expira) |
| LED não acendia sem keepalive | Envio durante o attach (controle ainda inicializando) | Envio **no evento Ready** (1ª iteração da thread de envio), uma única vez |

## Decisão (regra de projeto)

1. **Usar o caminho nativo documentado** (hid-nintendo, dekuNukem, notas de
   protocolo) como fonte primária — não o código legado.
2. **Comandos em transições/eventos, não em timers/retries**: um comando por
   mudança de estado (conectar, desconectar, config mudou). Se um comando for
   engolido, o problema é o *momento*, não a *repetição*.
3. **Ao encontrar uma compensação** (retry, keepalive, delay mágico, fallback
   obscuro): investigar a causa raiz e removê-la; só manter a compensação se
   houver evidência (log/hardware) de que o controle exige.
4. **Nada de "parâmetros inventados"**: valores do controle são lidos dele
   (SPI); ganhos de adaptação (ex.: RumbleStrength) precisam ser explícitos,
   configuráveis e documentados como adaptação, nunca apresentados como
   nativos.
5. Antes de aceitar uma correção: perguntar "estou corrigindo o bug ou
   compensando uma implementação errada?" — se for o segundo, substituir a
   implementação.

## Consequências

- Revisar o código herdado sob essa ótica (ex.: caminhos de rumble, report
  mode, HCI reset em BT — onde o reset desliga o controle, sintoma da issue
  #18 do fork).
- Cada remoção de compensação deve ser validada com hardware real antes de
  commitar.
