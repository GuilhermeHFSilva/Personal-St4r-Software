# PSS — Personal St4r Software

Configurador nativo e leve para Windows + monitor de bateria em tempo real na barra de tarefas para o mouse **Redragon M917-PRO V2 (St4r Pro)** com controlador **CompX CX52850** (`VID_3554`) e sensor **PixArt PAW3395**.

---

## O problema com o software oficial da Redragon

Muitas unidades mais recentes do **Redragon M917-PRO / M917GB-PRO (St4r Pro)** exibem permanentemente a mensagem **"mouse não conectado"** (*Device disconnected*) no software oficial disponibilizado para o modelo (`OemDrv.exe` v1.0), **mesmo com o mouse conectado diretamente via cabo USB ou dongle 2.4 GHz**.

A análise do software oficial e dos descritores HID do mouse revelou **duas incompatibilidades simultâneas** entre a revisão de hardware **V1** e a revisão **V2**:

| Característica | Revisão V1 (esperada pelo `OemDrv.exe` oficial) | Revisão V2 (hardware CompX CX52850) |
|---|---|---|
| **Vendor ID (VID)** | `0x25A7` | `0x3554` (Cabo e 2.4 GHz) / `0x25A7` (Bluetooth) |
| **Product ID — Cabo USB** | `0xFA7B` | `0xF55E` |
| **Product ID — Dongle 2.4 GHz** | `0xFA7C` | `0xF5D5` |
| **Product ID — Bluetooth** | — | `0xFA6C` (sem canal HID vendor) |
| **Transporte HID de controle** | Feature Report (`HidD_SetFeature`) / handles separados (`hCmd` + `hNotify`) | Output/Input Report de **17 bytes** (`ReportID 0x08`) via `WriteFile`/`ReadFile` na coleção única `UP=0xFF02, U=0x0002` (`Feat=0`) |

Por causa disso:
1. O `Cfg.ini` do software oficial só procura `VID=0x25A7` (`PID=0xFA7B` / `PID2=0xFA7C`), ignorando completamente dispositivos `VID=0x3554`.
2. Mesmo editando o `Cfg.ini` para `VID=0x3554`, `PID=0xF55E` e `PID2=0xF5D5`, o `OemDrv.exe` antigo falha no handshake (`GetData TimeOut` / `nDevNum=0`), pois a revisão V2 não expõe Feature Report de 17 bytes — toda a comunicação usa **Output/Input Reports de 17 bytes** (`ReportID 0x08`) em `UsagePage 0xFF02 / Usage 0x0002`.
3. Além disso, o Windows só exibe a porcentagem da bateria nativamente no modo **Bluetooth**, deixando o usuário sem indicador de carga ao usar o mouse em **2.4 GHz**.

---

## O que o PSS soluciona

O **PSS (Personal St4r Software)** conversa diretamente com o firmware **CompX CX52850** via API HID nativa do Windows (`hid.dll` + `setupapi.dll` + `WriteFile`/`ReadFile`), sem dependências externas, sem bloatware e com consumo mínimo de memória (~15–35 MB):

- **Reconhecimento nativo em 2.4 GHz (`3554:F5D5`) e Cabo USB (`3554:F55E`)**, com detecção automática de modo repouso (*sleep*) e reconexão automática ao mexer no mouse.
- **Ícone dinâmico de bateria na barra de tarefas (bandeja do sistema):**
  - Exibe o nível de bateria ao vivo em 2.4 GHz e cabo, com barrinha colorida (verde, âmbar, vermelho, azul carregando, cinza em repouso) e tooltip com voltagem em volts (`mV`).
  - Atualização automática a cada **60 segundos** (configurável de 15 s a 600 s).
- **Alertas de bateria baixa em balão nativo do Windows:**
  - Notificação simples quando a carga atinge o limite escolhido (padrão **20%**) e aviso crítico em **10%**, disparando apenas uma vez por ciclo de descarga.
  - Botão para testar o balão de notificação imediatamente.
- **Configuração completa da memória EEPROM do mouse (com backup de fábrica e gravação apenas do diff):**
  - **DPI & Cores:** 1 a 8 estágios (`50` a `26.000 DPI`, passos de 50), seleção do estágio ativo e cor RGB individual por estágio.
  - **Desempenho (PAW3395):** Polling Rate (`125 / 250 / 500 / 1000 Hz`), LOD (`1 mm / 2 mm`), Debounce (`0–20 ms`), Auto-Sleep (`10 s` a `30 min`), Motion Sync, Angle Snapping e Ripple Control.
  - **LED & Botões:** controle do LED indicador de DPI (modo, brilho, velocidade) e remapeamento dos 6 botões principais.
  - **3 Perfis de configuração:** salve, renomeie e alterne entre 3 perfis completos pela janela principal ou em 1 clique pelo menu de contexto da bandeja (**Trocar Perfil**).
  - **Segurança:** salva automaticamente um backup binário da EEPROM original em `%LOCALAPPDATA%\RedragonM917Pro\eeprom_factory_backup.bin`, grava somente os blocos alterados e relê a memória para verificação.
- **Integração com o Windows:** instância única, opção de minimizar para a bandeja ao fechar e opção de iniciar automaticamente com o Windows (via `HKCU\...\Run`, sem precisar de privilégios de Administrador).

---

## Protocolo e Mapa de EEPROM (CompX CX52850)

Comunicação via interface HID `UsagePage = 0xFF02`, `Usage = 0x0002`, pacotes de **17 bytes** (`ReportID = 0x08`), checksum no byte 16 igual a `(0x55 - soma(bytes[0..15])) & 0xFF`:

- `cmd 0x03`: Status online / link 2.4 GHz
- `cmd 0x04`: Bateria (porcentagem, estado de carga, voltagem em mV)
- `cmd 0x08`: Leitura de blocos da EEPROM (`0x0000`–`0x00BF`)
- `cmd 0x07`: Escrita de blocos da EEPROM

Principais offsets mapeados e validados com checksum `(0x55 - soma)`:

| Offset | Campo |
|---|---|
| `0x0000` | Polling Rate (`0x01`=1000Hz, `0x02`=500Hz, `0x04`=250Hz, `0x08`=125Hz) |
| `0x0002` / `0x0004` | Quantidade de estágios DPI (`1–8`) / Estágio ativo (`0–7`) |
| `0x000A` | LOD (`0x01`=1mm, `0x02`=2mm) |
| `0x000C`–`0x002B` | 8 estágios de DPI (X, Y, bits altos + CRC) |
| `0x002C`–`0x004B` | Cores RGB dos 8 estágios de DPI |
| `0x004C`–`0x0053` | LED indicador de DPI (modo, brilho, velocidade, habilitado) |
| `0x0060`–`0x009F` | Matriz de mapeamento de botões |
| `0x00A9` | Debounce (`0–20 ms`) |
| `0x00AB` | Motion Sync (`0` / `1`) |
| `0x00AD` | Auto-Sleep (`valor × 10` segundos) |
| `0x00AF` | Angle Snapping (`0` / `1`) |
| `0x00B1` | Ripple Control (`0` / `1`) |

---

## Como compilar no Windows

Não é necessário instalar SDKs externos — o projeto compila diretamente com o compilador `.NET Framework 4.x` (`csc.exe`) já presente no Windows 10/11:

```powershell
.\build.ps1
```

Isso gera o executável único `RedragonM917Pro.exe` (~135 KB).

### Execução

- Execute `RedragonM917Pro.exe` normalmente (ou com `--minimized` para abrir direto na bandeja do sistema).
- Para manter o indicador de bateria sempre visível ao lado do relógio, arraste o ícone da área oculta (`^`) para a barra de tarefas do Windows.

---

## Estrutura do projeto

- `Program.cs` — ponto de entrada, controle de instância única e suporte a `--minimized`.
- `HidMouse.cs` — descoberta HID (`3554:F55E` / `3554:F5D5`), protocolo CompX CX52850, parser/builder de EEPROM e escrita *diff-only*.
- `MainForm.cs` — interface dark mode, barra de 3 perfis, menu da bandeja, polling periódico e alertas de bateria.
- `TrayIconRenderer.cs` — renderização dinâmica em GDI+ do ícone de porcentagem na bandeja.
- `AppSettings.cs` — persistência de preferências, perfis e inicialização com o Windows.
- `build.ps1` — script de compilação nativo via `csc.exe`.

---

## Aviso

Projeto independente criado para fins de compatibilidade e usabilidade pessoal. Não possui afiliação oficial com a Redragon ou CompX. Use por sua conta e risco — um backup automático da EEPROM original é sempre criado antes de qualquer alteração.

## Licença

[MIT](LICENSE)
