# Comandos XInput no Unified Emulator Setup

O modo genérico escolhe o comando de jogo com o índice XInput mais baixo entre 0 e 3 no pré-lançamento. Usa a posição física dos botões e o mapeamento de cada sistema. Um único comando pode estar em qualquer desses índices. O modo genérico funciona sem ficheiro `es_input.cfg`.

## Ativar em ambiente de teste

Use as duas DLLs da pasta `Plugin` e o exemplo da pasta `Examples` na cópia isolada do LaunchBox 14.1. Preencha `EmulatorId` com o ID da entrada que lança o emulador e altere `Enabled` para `true`. Guarde uma cópia do exemplo com o nome correspondente à entrada. Os perfis personalizados existentes continuam disponíveis.

| Emulador | Ficheiro de configuração do plugin | Preparação no emulador |
| --- | --- | --- |
| RetroArch | `unified-emulator-setup.json` | Selecione o controlador **XInput** e acrescente o ficheiro gerado com `--appendconfig`. Consulte o [guia RetroArch](Source/README.md). |
| PCSX2 | `unified-emulator-setup.pcsx2.json` | Ative a fonte **XInput**. Selecione o perfil `UnifiedEmulatorSetup` nas propriedades do jogo. Consulte as [instruções PCSX2](Source/PCSX2.md) para configurar o caminho dos dados. |
| Dolphin GameCube | `unified-emulator-setup.dolphin.json` | Use o diretório de dados separado conforme o [guia GameCube](Source/Dolphin.md). |
| Dolphin Wii | `unified-emulator-setup.dolphin-wii.json` | Use o diretório de dados separado conforme o [guia Wii](Source/Wii.md). |
| Sega Model 3 | `unified-emulator-setup.supermodel.json` | Use uma cópia do Supermodel na pasta `supermodel-data`. Consulte o ensaio arcade abaixo. |
| Sega Model 2 | `unified-emulator-setup.model2.json` | Use uma cópia do Model 2 Emulator na pasta `model2-data` e um perfil `.input` por jogo. |

O perfil RetroBat descrito abaixo acrescenta atalhos de comando ao RetroArch, ao PCSX2 e ao Dolphin. Os atalhos do LaunchBox e do Big Box continuam nas definições dos próprios frontends.

Nos três emuladores, o jogo pode arrancar com o comando desligado. O RetroArch volta à configuração base, o PCSX2 limpa as ligações de jogo que o plugin gere no perfil e o Dolphin deixa o dispositivo gerido sem atribuição. A escolha do comando repete-se no próximo lançamento.

### Deteção SDL2 no RetroArch

Para comandos como o Switch Pro, acrescente `"RetroArchSdlFallback": true` ao `unified-emulator-setup.json` com `"GenericXInput": true`. Use uma entrada com o caminho absoluto para `retroarch.exe`, uma compilação do RetroArch com o driver `sdl2` e a respetiva `SDL2.dll` junto ao executável. O plugin prefere XInput e, na sua ausência, escolhe o primeiro dispositivo que o SDL2 reconhece como comando de jogo.

O ficheiro gerado seleciona o driver e aplica os controlos por posição física, incluindo as hotkeys do RetroArch quando `RetroBatHotkeys` está ligado. Por exemplo, o botão físico de baixo continua a abrir o menu em conjunto com Select, mesmo quando tem a letra B. O LaunchBox e o Big Box não leem comandos SDL. Por isso, durante o jogo, o plugin lê Select + botão da direita pelo SDL2 e envia ao frontend a tecla de pausa definida em **Game Pause** (`KeyboardGamePause` em `Data\Settings.xml` e `Data\BigBoxSettings.xml`). Sem essa tecla definida, o plugin não abre o Pause Screen e deixa um aviso no registo. Uma tecla sem uso, como F14, evita conflitos com o emulador. Pela mesma razão, com o Big Box em primeiro plano (menus e Pause Screen), o plugin traduz o comando SDL para as teclas configuradas no Big Box: D-pad e analógico esquerdo para as setas; os botões de Selecionar, Voltar, Página acima e Página abaixo seguem os mapeamentos de comando do Big Box pela posição física. As combinações com Select ficam reservadas às hotkeys. No LaunchBox, a tradução só fica ativa durante o jogo, quando uma janela do LaunchBox (a Pause Screen) está à frente, e segue as ações `LaunchBoxSelect` e `LaunchBoxBack`. Os comandos XInput são ignorados, porque o Big Box já os lê diretamente. Se o emulador estiver registado com um caminho relativo, o plugin resolve-o a partir da pasta do LaunchBox. Para desligar esta tradução, acrescente `"BigBoxSdlNavigation": false` ao `unified-emulator-setup.json`. A opção de crédito arcade ao largar Select (`RetroArchCoinOnSelectRelease`) continua a exigir XInput.

A leitura SDL fora dos jogos corre no `UnifiedEmulatorSetup.PadHelper.exe`, que fica ao lado do plugin e precisa do runtime .NET 10. Com o SDL a correr dentro do processo do Big Box, o Big Box deixava de responder pouco depois de sair dos jogos. Logo depois de um jogo fechar, o analógico esquerdo só volta a contar quando estiver no centro durante um segundo. O direcional e os botões funcionam de imediato.

### Pistolas com giroscópio no RetroArch

O plugin trata um jogo como jogo de pistola quando o remapeamento do RetroArch para esse jogo dá a uma porta um dispositivo de pistola. Para isso, use **Menu Rápido → Controlos → Porta N → Tipo de dispositivo** (por exemplo, SuperScope no Snes9x ou Lightgun no FBNeo) e escolha **Guardar remapeamento do jogo**. Nesses jogos, e só com comandos lidos pelo SDL:

- o `PadHelper` lê o giroscópio pelo SDL3 (`SDL3.dll` ao lado do plugin) e move o cursor do Windows enquanto o RetroArch mostra o jogo a correr;
- na porta da pistola, ZR dispara, R e L são os botões auxiliares, Start é o Start e Select mete créditos;
- **R3** põe a mira no centro;
- **R3 + direcional cima/baixo** muda a velocidade. A velocidade fica guardada por jogo em `gyro-speeds.json`.

No fim do jogo, o cursor volta à posição onde estava. Nos jogos de pistola, o menu do RetroArch não usa o rato. Como o RetroArch grava as definições ao sair, cada lançamento repõe os valores normais nas portas 1 a 4 que não são de pistola, para que as definições de pistola não passem para outros jogos. O SDL2 incluído no RetroArch 1.22 não expõe o giroscópio do comando Switch, e por isso o plugin usa o SDL3. [Sensores de comando no SDL3](https://wiki.libsdl.org/SDL3/SDL_SetGamepadSensorEnabled)

O plugin atualiza o índice XInput das ligações de comando que gera para cada lançamento. As ligações personalizadas que configurar no ficheiro base continuam a usar o dispositivo indicado nessa ligação.

## Esquema atual do RetroBat no RetroArch

Na cópia de teste, acrescente `"RetroBatHotkeys": true` ao `unified-emulator-setup.json` do modo genérico. Com um comando XInput ligado, o plugin escreve os atalhos no ficheiro carregado por `--appendconfig`. O esquema usa a posição física dos botões, independentemente das letras impressas. [Hotkeys do RetroBat](https://wiki.retrobat.org/navigation/hotkeys#default-hotkeys)

| Com Select/View premido | Ação |
| --- | --- |
| Start | Sair do jogo |
| Botão de baixo | Abrir ou fechar o menu do RetroArch |
| Botão da direita | Abrir o ecrã de pausa do LaunchBox ou do Big Box |
| Botão da esquerda | Guardar estado |
| Botão de cima | Carregar estado |
| Direcional cima / baixo | Slot seguinte / anterior |
| Direcional esquerda / direita | Recuar / avançar rapidamente enquanto premido |
| R3 / L3 | Captura de ecrã / pausa |
| L1 | Ejetar ou inserir disco |
| L2 / R2 | Disco anterior / seguinte |
| R1 | Serviço de tradução, quando configurado |

O ecrã de pausa substitui o Game Control Center do RetroBat neste esquema. A combinação do botão da direita é configurada no próprio frontend. Ative **Game Pause** e atribua **Select/View + botão da direita** a **Show Pause Screen** em **Tools → Options → Game Controllers → Mappings** no LaunchBox e em **Options → Controller Mappings** no Big Box. Ative também o ecrã de pausa na entrada do emulador. O menu que abre com o botão de baixo continua a pertencer ao RetroArch. [Ecrãs de pausa](https://feedback.launchbox-app.com/en/help/articles/4544687-pause-themes) · [Configuração de comandos](https://feedback.launchbox-app.com/en/help/articles/0438338-understanding-controller-setup-launchbox-big-box-and-emulators)

A disponibilidade de recuo e das ações de disco depende do core e das opções do RetroArch. Os atalhos de teclado continuam a vir da configuração base. O perfil substitui também as combinações de comando alternativas do RetroArch para menu e saída.

Acrescente `"RetroArchDirectExit": true` para sair à primeira com Select + Start. Sem essa opção, o RetroArch usa a preferência existente para confirmação de saída. O atraso de bloqueio de input segue também a configuração base. No teste arcade, verifique se um toque em Select insere crédito e se as combinações evitam créditos indesejados. O RetroArch pode enviar Select ao jogo nos primeiros fotogramas de uma combinação, consoante esse atraso. [Processamento de input no RetroArch](https://github.com/libretro/RetroArch/blob/v1.22.2/input/input_driver.c#L5302-L5346)

## Atalhos do RetroBat no PCSX2 e no Dolphin

O perfil traduz as posições físicas para as ações nativas do PCSX2 2.8.2 e do Dolphin 2609b. Acrescente `"RetroBatHotkeys": true` ao JSON de cada emulador no modo XInput genérico e prepare os ficheiros base indicados abaixo. [Código do PCSX2](https://github.com/PCSX2/pcsx2/blob/v2.8.2/pcsx2/Hotkeys.cpp) · [Código do Dolphin](https://github.com/dolphin-emu/dolphin/blob/2609b/Source/Core/Core/HotkeyManager.cpp)

| Com Select/View premido | PCSX2 | Dolphin |
| --- | --- | --- |
| Botão de baixo | Menu de pausa do emulador | Pausar ou retomar |
| Botão da direita | Ecrã de pausa do frontend | Ecrã de pausa do frontend |
| Start | Encerrar a máquina virtual | Sair do emulador |
| Botão da esquerda / de cima | Guardar / carregar o slot selecionado | Guardar / carregar o slot selecionado |
| Direcional cima / baixo | Slot seguinte / anterior | Slot seguinte / anterior |
| R3 | Captura de ecrã | Captura de ecrã |
| L3 | Pausar ou retomar | Alternar ecrã inteiro |
| Direcional esquerda / direita | Câmara lenta / turbo enquanto premido | Reduzir / aumentar a velocidade de emulação |
| L1 / L2 | — | Ejetar / trocar disco |

**PCSX2.** Em `pcsx2-data/PCSX2/inputprofiles`, copie o perfil `UnifiedEmulatorSetup.ini` para `UnifiedEmulatorSetup.base.ini`. Se o jogo usa atalhos globais, inclua no ficheiro base a secção `[Hotkeys]` de `inis/PCSX2.ini`. Quando há comando, o plugin acrescenta as combinações ao perfil gerado e ativa `UseProfileHotkeyBindings` nesse perfil. Sem comando, a escolha entre o teclado global e o do perfil volta a seguir o ficheiro base. [Seleção do perfil de atalhos no PCSX2](https://github.com/PCSX2/pcsx2/blob/v2.8.2/pcsx2/VMManager.cpp#L621-L642)

**Dolphin.** Guarde os atalhos atuais através de **Options → Hotkey Settings** e copie `Config/Hotkeys.ini` para `Config/Hotkeys.base.ini` na pasta GameCube ou Wii. O plugin escreve as combinações no ficheiro ativo, preservando o dispositivo predefinido e acrescentando referências explícitas ao comando XInput. As duas pastas podem ter bases diferentes. [Carregamento dos perfis no Dolphin](https://github.com/dolphin-emu/dolphin/blob/2609b/Source/Core/InputCommon/InputConfig.cpp#L63-L106)

Quando um ficheiro base existe, faça nele as alterações que pretende conservar entre lançamentos. O ficheiro ativo é regenerado a partir dele. Sem comando ou com `RetroBatHotkeys` a `false`, o plugin aplica apenas os atalhos da base. A ausência da base mantém o modo anterior de configuração.

Na cópia de teste, deixe **Select + direita** para o ecrã de pausa do frontend. Atribua a saída, o menu do emulador e os atalhos de disco e de tradução a uma única ação para cada combinação. O LaunchBox também pode ter atalhos próprios de saída, foco e volume com Select.

No ensaio com hardware, confirme a aplicação dos atalhos a dois índices XInput diferentes, a limpeza das ligações geradas num arranque sem comando e os caminhos de pausa, retoma e saída.

## Ensaio arcade para Model 2 e Model 3

Ambas as integrações experimentais trabalham com o índice XInput 0 e exigem uma cópia física do emulador numa subpasta do plugin. Configure o caminho absoluto do executável na entrada do emulador no LaunchBox isolado. No JSON correspondente, use `Enabled` e `GenericXInput` com o valor `true` e preencha `EmulatorId` com o ID dessa entrada.

### Model 3 com Supermodel

1. Extraia a distribuição oficial do Windows em `Plugins/UnifiedEmulatorSetup/supermodel-data`. Execute `supermodel.exe -print-inputs -input-system=xinput` a partir dessa pasta para gerar `Config/Supermodel.ini`. Copie esse ficheiro para `Config/Supermodel.base.ini`. Edite a base para manter preferências de vídeo, áudio e teclas entre lançamentos.
2. Na entrada do LaunchBox use `-input-system=xinput`. Com um comando no índice 0, o plugin prepara os controlos de jogador 1 para crédito, Start, direção, luta e corrida. Sem esse índice, volta a usar a base. Os atalhos de teclado das ações geridas são conservados e as secções de jogo continuam a ter precedência.
3. Opcionalmente, acrescente `"RetroBatHotkeys": true` para **Select + baixo** pausar, **Select + Start** sair, **Select + esquerda/cima** guardar/carregar, **Select + direcional cima** avançar o slot, **Select + R3** capturar e **Select + L3** alternar ecrã inteiro. O Supermodel tem teclas internas fixas para estas ações. O plugin aciona-as apenas enquanto o processo lançado está em primeiro plano. O ecrã de pausa do LaunchBox ou Big Box usa **Select + direita** nas definições do frontend. [Controlos internos do Supermodel](https://github.com/trzy/Supermodel/blob/master/Src/Inputs/Input.h#L211-L220)
4. Com a opção ligada, o crédito do jogador 1 é enviado ao largar um toque isolado de Select. Reserve `F13` para esse crédito. No teste em jogo, confirme crédito, Start, stick, gatilhos, pausa, retoma e saída. Verifique se o contador fica igual quando usa uma combinação.

Use um jogo de luta e um de corrida para verificar as ações de cada categoria. Os controlos de volantes, pistolas, outros comandos especiais e jogador 2 seguem a configuração de base. [Manual do Supermodel](https://github.com/trzy/Supermodel/blob/master/Docs/README.txt) · [Ações nativas](https://github.com/trzy/Supermodel/blob/master/Src/Inputs/Inputs.cpp)

### Model 2 com Model 2 Emulator

1. Coloque a cópia de ensaio em `Plugins/UnifiedEmulatorSetup/model2-data` e use `emulator_multicpu.exe` ou `emulator.exe` nessa entrada do LaunchBox. Na cópia do emulador, defina `XInput=1` na secção `[Input]` de `EMULATOR.INI`.
2. Prepare um perfil de um jogo no próprio emulador com um comando no índice 0 e guarde-o em `model2-data/templates/xinput/<romset>.input`. Use o nome exato da entrada, incluindo a variante do jogo se a ROM for um clone.
3. Com o comando no índice 0, o plugin pode copiar esse perfil para `model2-data/CFG/<romset>.input`. Os perfis já presentes em `CFG` são preservados. Teste primeiro com a pasta de destino sem perfil para esse jogo.
4. Configure o ecrã de pausa e a saída pelo frontend ao validar o emulador. O ficheiro `.input` cuida dos controlos do jogo.

O ensaio de ficheiros verifica a cópia binária, a seleção do jogo e a preservação de um perfil existente. [Perfis de comando do Model 2 no RetroBat](https://wiki.retrobat.org/controllers/specific_mapping/model2-controller-mapping)

Para a entrada de ensaio de **Virtua Fighter 2**, o LaunchBox passa `vf2` ao emulador e o ZIP fica em `model2-data/ROMS`. O perfil `vf2.input` do jogador 1 associa o direcional ao movimento, os botões físicos da esquerda, de baixo e de cima a soco, pontapé e defesa, e reserva Select e Start para crédito e início do jogo. **Select + botão da direita** abre o ecrã de pausa quando o frontend tem esse atalho configurado. A saída pode ser escolhida nesse ecrã.

Para usar **Sair do Jogo** no ecrã de pausa, a cópia do LaunchBox precisa do AutoHotkey incluído na distribuição em `ThirdParty/AutoHotkey`. Configure a saída na entrada do Model 2 para fechar a janela do seu executável por caminho completo. Assim, a ação tem como destino a cópia do emulador dessa entrada. [Opção de saída do emulador no LaunchBox](https://contributors.launchbox-app.com/plugins/reference/Unbroken.LaunchBox.Plugins.Data.IEmulator)

### Referências da implementação

- [Microsoft XInputGetCapabilities](https://learn.microsoft.com/windows/win32/api/xinput/nf-xinput-xinputgetcapabilities)
- [Controlador XInput no RetroArch 1.22.2](https://github.com/libretro/RetroArch/blob/v1.22.2/input/drivers_joypad/xinput_joypad.c)
- [Fonte XInput no PCSX2 2.8.2](https://github.com/PCSX2/pcsx2/blob/v2.8.2/pcsx2/Input/XInputSource.cpp)
- [Seleção de atalhos no PCSX2 2.8.2](https://github.com/PCSX2/pcsx2/blob/v2.8.2/pcsx2/VMManager.cpp#L621-L642)
