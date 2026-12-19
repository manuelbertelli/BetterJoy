# Relatório de auditoria de segurança (2026-12-19)

Auditoria preventiva de todos os componentes usados pelo projeto:
código-fonte dos forks (diffs vs upstream), binários embutidos, drivers e
pacotes NuGet. Método: diffs integrais commit a commit por subagentes
independentes (leitura-apenas) + varreduras de padrões + verificação de
assinaturas/hashes. **Veredito geral: LIMPO** — nenhum indício de código
malicioso em nenhum componente.

## 1. Fork principal (s5bug + d3xMachina vs Davidobot upstream)

- 441 commits auditados (433 não-merge + 8 merges), 166 arquivos (+13.735/−6.908).
- **Zero binários adicionados** (todas as entradas binárias do diff são
  remoções de HIDGuardian/devcon/MSIs antigos, ou imagens PNG/ICO/PSD).
- Rede: apenas o servidor DSU/Cemuhook UDP, com default `IPAddress.Loopback`
  (127.0.0.1:26760) em `ProgramConfig.cs:13` — configuração local por padrão.
- Execução: 2 `Process.Start` benignos (abrir link do GitHub; reiniciar o app).
- Persistência: apenas HKCU `...\Run` para "iniciar com o Windows" (opt-in),
  apontando para o próprio executável.
- Escritas de arquivo: só no diretório do app (LogDebug.txt, settings, lista
  de controles de terceiros). Sem leitura de dados do usuário, sem upload.
- Sem ofuscação (zero base64/XOR/char-array). Sem `.github/workflows` (sem CI
  malicioso). Dependências: pacotes Microsoft/nefarius do nuget.org +
  WindowsInput/ViGEm compilados localmente dos submódulos auditados.
- WindowsInput: hooks globais de teclado/mouse ligados **apenas** quando há
  remapeamento ativo (desligado por padrão) — função legítima do app.

## 2. Submódulo hidapi (fork d3xMachina/hidapi @ a87a87d)

- 49 commits próprios sobre libusb/hidapi (merge-base 657b9fa, mar/2026).
- Conteúdo = **hotplug/connection-callback** (PRs libusb #299/#645/#646/#647/
  #653/#668/#676/#689/#783), mensagens de erro thread-local, `hid_error_code`,
  getters WinAPI, toolset VS2026. Sem rede, sem execução de comandos, sem
  binários commitados, sem hooks de build maliciosos. `hid_open/read/write`
  sem alteração de lógica. **LIMPO.**

## 3. Submódulos ViGEm.NET + ViGEmClient (forks d3xMachina @ 9348d4c / 0e6cd7e)

- C#: refatoração de error handling (`CheckError`, `SetLastError=true`), checks
  de null em allocs — **endurecimento**. Costura/Fody padrão. Sem rede/execução.
- C++: fix de `DeleteCriticalSection` condicional, preservação de
  `GetLastError`, toolset v145. Imports: apenas `KERNEL32.dll` + `SETUPAPI.dll`.
- DLLs nativos usados (extraídos do histórico do fork, commit b72b608):
  - x86 102912 B — SHA256 `F87B76F82146402744368D1E4A42E152A1748C083277F77F9C75546F0D1A030B`
  - x64 141824 B — SHA256 `7759EF9328B04C450FC8877C1EB26CC46E86D350DD26E7C54853DA01D034B4FE`
  - Strings: zero URLs/IPs/comandos; exports = exatamente os 30 símbolos
    `vigem_*` oficiais. Hashes **byte-idênticos** nas 5 camadas (histórico →
    índice → working tree → `bin\release` → nupkg). **LIMPO.**
- Nota de supply-chain: o nupkg local usa o ID oficial `Nefarius.ViGEm.Client`
  com versão 2.0.1 do fork (nuget.org só tem até 1.21.256) — **não publicar**
  sem trocar o ID.

## 4. Submódulo WindowsInput (fork d3xMachina @ af80345)

- 7 commits próprios sobre MediatedCommunications/WindowsInput (merge-base =
  HEAD do upstream; histórico intacto). Sem binários, sem rede na lib (único
  HttpClient é teste `[Explicit]`), P/Invoke apenas user32/kernel32
  (SendInput/SetWindowsHookEx — função legítima da lib). **LIMPO.**
- Ressalva funcional: `CaptureMovements` default `false` em instanciação
  direta (sem factory) — atenção ao consumir, não é malícia.

## 5. Binários e drivers baixados

| Arquivo | Assinatura | SHA256 |
|---|---|---|
| ViGEmBus_1.22.0_x64_x86_arm64.exe | **Válida** (Nefarius Software Solutions e.U.) | `89220A7865076B342892F98865F3499FB7C4CFD673159E89D352C360FD014C6A` |
| HidHide_1.5.230_x64.exe | **Válida** (Nefarius Software Solutions e.U.) | `F4BBBCB82E6258641B887C74BC81C4C5F66E4AA811808DFC304347687B7605F6` |
| hidapi.dll x86 (release oficial v8.5.0a) | sem assinatura (normal) | `9E6E4D4A22CC465C7DB99AB1C5198E746B5EB20B0ACFBB9801063CA9F9019EF5` |
| hidapi.dll x64 (release oficial v8.5.0a) | sem assinatura (normal) | `F25D86A52B0026A05C12145045F516284DC63F0B843A4E4EB7AF85C40F5B838B` |

## 6. Riscos residuais e recomendações

- Manter `IP=127.0.0.1` no App.config (default local do servidor de motion).
- Pinar hash do zip de bootstrap em `scripts/bootstrap-build.ps1`.
- Não publicar o pacote local com o ID oficial `Nefarius.ViGEm.Client`.
- HIDGuardian (driver morto, STOPPED) permanece instalado nesta máquina:
  desinstalar na Fase 6.
- Pacotes nuget.org (Nefarius.Drivers.HidHide 3.3.0, Microsoft.*) auditados
  por identidade/versão; sem verificação criptográfica adicional (sem lock).
- Os DLLs nativos do ViGEm não foram recompilados a partir do fonte
  (verificação por exports/imports/strings); um build reproduzível local
  ficaria como opcional quando houver toolchain MSVC.
