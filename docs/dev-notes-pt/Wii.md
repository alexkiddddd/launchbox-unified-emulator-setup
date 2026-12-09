# Wiimote e Nunchuk emulados no Dolphin

O Unified Emulator Setup prepara o Wiimote 1 com Nunchuk num perfil separado por ID de emulador. O ensaio usa a cópia isolada do LaunchBox e Big Box 14.1, Dolphin 2609b e um 8BitDo em modo XInput.

1. Na pasta `Plugins/UnifiedEmulatorSetup` da cópia isolada, coloque as duas DLLs, `unified-emulator-setup.dolphin-wii.json` e uma cópia do seu `es_input.cfg` com índices SDL Gamepad padronizados. O XML incluído é um exemplo sintético.
2. Crie uma entrada de emulador para Nintendo Wii, com um ID próprio e com o caminho para o Dolphin de teste. Configure os argumentos `--user="<pasta absoluta do plugin>\dolphin-wii-user" --exec %romfile%`.
3. No JSON Wii, preencha o ID da entrada, o GUID SDL e o nome do comando. Com `AutoDetectXInput: true`, o plugin encontra o índice em cada arranque. Para voltar à seleção manual, use `AutoDetectXInput: false` e defina `JoypadIndex` de 0 a 3. Ative o perfil com `Enabled: true`. O pré-lançamento gera `dolphin-wii-user/Config/WiimoteNew.ini`. Atualiza a seleção de Wiimote emulado, a extensão e os mapeamentos geridos em `[Wiimote1]`.
4. Lance um diagnóstico Wii nos dois frontends, um de cada vez. O [Visual Controller Test 1.2](https://oscwii.org/library/app/VC_Test) mostra o Wiimote e o Nunchuk no mesmo ecrã. Prima A para abrir o mostrador dos comandos. Para registar as entradas no Dolphin, use `Movie → Start Recording Input` e exporte a gravação quando terminar.

| Entrada XInput | Comando emulado |
| --- | --- |
| A / B / X / Y | Wiimote A / B / 1 / 2 |
| Start / Select / clique direito | Wiimote + / − / Home |
| D-pad | D-pad do Wiimote |
| Stick direito | Ponteiro do Wiimote |
| Stick esquerdo | Stick do Nunchuk |
| LB / LT | Nunchuk C / Z |
| RB / RT | Agitar o Wiimote / Nunchuk |

Os nomes de A/B/X/Y na tabela seguem as posições XInput. Em C/Z e nas ações de agitar, os gatilhos acionam uma função ao passar o limiar configurado pelo Dolphin.

## Deteção automática XInput

O plugin compara o fabricante e o produto do GUID SDL com os comandos ligados. O modo automático depende da extensão XInput 1.4 também usada pelo SDL para obter esses identificadores. Se o comando estiver ausente, se existirem dois comandos com os mesmos identificadores ou se a identificação estiver indisponível, o jogo arranca. Num perfil existente, o Wiimote 1 fica sem dispositivo atribuído para evitar reutilizar um índice agora ocupado por outro comando. Os mapeamentos são reaplicados no próximo arranque em que haja uma correspondência única. A deteção é feita no pré-lançamento.

Use o mesmo procedimento para ativar o modo automático no JSON de GameCube. Os JSON anteriores continuam a usar `JoypadIndex` quando `AutoDetectXInput` está ausente.

O ensaio de deteção usou o New Super Mario Bros. Wii na cópia isolada. Com dois comandos ligados, o LaunchBox selecionou o 8BitDo no índice 0 e o Big Box selecionou-o no índice 1 após inverter a ordem de ligação. Sem o 8BitDo, o Big Box abriu o jogo sem atribuir ao Wiimote o segundo comando, que ocupava o índice antigo. Com apenas o 8BitDo ligado no índice 1, os dois frontends voltaram a selecionar esse índice.

## Resultado no PC de teste

Os dois frontends geraram o perfil antes de abrir o Dolphin. As gravações confirmaram os 11 botões do Wiimote, C/Z, movimento horizontal e vertical do ponteiro e a simulação de agitar ambos os comandos. A escala do stick do Nunchuk vai de 0 a 255.

| Frontend | Stick X | Stick Y | Ponteiro X | Ponteiro Y |
| --- | --- | --- | --- | --- |
| LaunchBox | 0–255 | 0–255 | 208–814 | 212–696 |
| Big Box | 1–255 | 0–255 | 208–814 | 212–696 |

Os ensaios de botões usaram o [Wii Input Tester 1.0](https://oscwii.org/library/app/WIIT_WiiInputTester). O DOL publicado termina 20 bytes antes do limite de leitura alinhado exigido pelo Dolphin 2609b. Foi usada uma cópia local com esses 20 bytes preenchidos a zero no fim do ficheiro. A captura visual no Big Box confirmou os movimentos. A validação abrange os diagnósticos Wii e o 8BitDo em XInput. MotionPlus físico e jogos comerciais ficaram fora deste ensaio.

Execute os testes automatizados com `dotnet run --project ./tests -c Release` na pasta `Source`. O pacote inclui o código e as DLLs do plugin. Obtenha o Dolphin e o diagnóstico junto dos respetivos projetos.
