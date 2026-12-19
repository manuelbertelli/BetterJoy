# ADR-002 — Camada de driver virtual e acesso HID (Modelo C)

**Status:** aceito (2026-12-19)
**Contexto:** o ViGEmBus foi arquivado em nov/2023 (conflito de marca, ver
[EOL statement](https://docs.nefarius.at/projects/ViGEm/End-of-Life/)); seu
sucessor, o VirtualPad (Nefarius.VirtualPad.Runtime), ainda está em
pre-release. O HIDGuardian (usado pelo BetterJoy v7.1) está morto e causava a
quebra do Bluetooth relatada na issue #943; o substituto mantido é o HidHide.

## Decisão

1. **ViGEmBus 1.22.0 agora** (instalado e funcionando nesta máquina), atrás de
   uma interface própria **`IVirtualController`** na camada de mapeamento
   (`Controller/Mapping/`), para permitir migrar ao **VirtualPad** quando
   estável — mesma estratégia do DS4Windows. Os consumidores atuais
   (`OutputControllerXbox360`, `OutputControllerDualShock4`) já isolam o
   Nefarius.ViGEm.Client; a interface formaliza o contrato.
2. **Acesso HID: Modelo C** (exclusividade por visibilidade — análise completa
   em `docs/hid-access-models.md`): handle aberto em modo compartilhado
   (cooperativo, sem disputa de `EBUSY`) + **HidHide** escondendo o
   dispositivo físico de todos os processos exceto o nosso exe. O fork já
   implementa o whitelist automático (`Program.AddDeviceToBlocklist`) e o
   hotplug via hidapi.
3. **Conflito com o Steam:** detectar e orientar, nunca disputar. Quando o
   Steam estiver com "Switch Pro Configuration Support" ativo, o dispositivo
   fica invisível para nós (ou vice-versa); a UX correta é avisar com
   instruções (desligar a config no Steam ou deixar o HidHide resolver).

## Consequências

- HidHide 1.5.230 instalado (kernel driver rodando); ViGEmBus 1.22.0 rodando.
- HIDGuardian presente (STOPPED) nesta máquina: remover na Fase 6 (instrução
  no README) para evitar resíduos do instalador antigo.
- Risco aceito: ViGEmBus sem updates — mitigado pela abstração e pelo fato de
  o driver ser maduro e usado por DS4Windows até hoje.
- Drivers instalados exigem admin/UAC; documentado no README.

## Alternativas rejeitadas

- **VirtualPad já:** pre-release (2.60.0-pre), risco de quebra para o usuário;
  a abstração permite trocar sem reescrever o mapper.
- **Open exclusivo cru (Modelo A):** frágil em reconexão (causa dos loops de
  drop do v7.1); rejeitado em favor do Modelo C.
- **Compartilhamento total (Modelo B):** double input e calibração divergente;
  rejeitado.
