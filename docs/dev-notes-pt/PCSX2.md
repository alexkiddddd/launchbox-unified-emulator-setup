# LaunchBox Unified Emulator Setup para PCSX2

Esta versão acrescenta um perfil DualShock 2 para a porta 1 do PCSX2 Qt 2.8.2 e mantém o gerador RetroArch. Foi compilada contra a DLL oficial do LaunchBox 14.1. O mapeamento do PCSX2 interpreta índices padronizados SDL Gamepad. Use um perfil XML que já tenha sido convertido para esses índices.

## Pasta de teste

1. Feche os frontends. Numa cópia isolada do LaunchBox 14.1, coloque as duas DLLs em `Plugins/UnifiedEmulatorSetup`. Use os exemplos do pacote para o JSON e o XML. Se também testar o RetroArch, partilhe o XML e mantenha os dois JSON em separado.
2. Preencha ID do emulador, GUID, nome exato e índice do comando. Mantenha `InputEncoding` igual a `SdlGamepad`. Ative o JSON apenas na cópia de teste.
3. Na entrada do PCSX2, aponte para o executável portátil `pcsx2-qt.exe` e configure `-datapath "<pasta do plugin>\pcsx2-data" --`. Na versão 2.8.2, o programa cria o subdiretório `PCSX2` no caminho fornecido. Use a origem SDL nas definições de comandos. Coloque aí a cópia de teste da BIOS autorizada.
4. No primeiro arranque elegível, o plugin cria `pcsx2-data/PCSX2/inputprofiles/UnifiedEmulatorSetup.ini`. Em propriedades do jogo, selecione o perfil `UnifiedEmulatorSetup`. Para o ELF oficial PS2 Pad Tester desta revisão, a definição equivalente é `pcsx2-data/PCSX2/gamesettings/65BECCDC.ini`, com este conteúdo:

   ```ini
   [EmuCore]
   InputProfileName = UnifiedEmulatorSetup
   ```

5. Arranque o [PS2 Pad Tester oficial](https://github.com/PCSX2/tools/releases/tag/tests/pad) e confirme que o log menciona o perfil. O teste mostra botões, gatilhos e os valores RX, RY, LX e LY. Use as definições por jogo na 2.8.2. A opção `-gamecfg` da documentação mais recente não é aceite por esta compilação estável.

O plugin atualiza os mapeamentos de jogo de `[Pad1]` e preserva as restantes opções e secções do perfil. O [perfil opcional de atalhos RetroBat](Generic-XInput.md#atalhos-do-retrobat-no-pcsx2-e-no-dolphin) usa um ficheiro base para conservar também as ligações de teclado. As definições globais e as definições por jogo são configuradas no emulador.

## Sair só com o comando

O atalho de encerramento do PCSX2 2.8.2 pode abrir uma janela de confirmação que pede teclado ou rato. Para sair diretamente de um jogo, desative **Confirmar encerramento** nas opções de interface desse jogo. Na configuração do diagnóstico isolado, isso corresponde a `ConfirmShutdown = false` na secção `[UI]` de `gamesettings/65BECCDC.ini`. [Lógica de confirmação do PCSX2](https://github.com/PCSX2/pcsx2/blob/v2.8.2/pcsx2-qt/MainWindow.cpp#L1550-L1605)

Execute os testes na raiz do projeto com `dotnet run --project ./tests -c Release`.
