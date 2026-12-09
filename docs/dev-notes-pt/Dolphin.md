# LaunchBox Unified Emulator Setup para Dolphin

Esta versão acrescenta a porta 1 de GameCube no Dolphin 2609b para comandos XInput. Mantém o suporte do RetroArch e do PCSX2. O JSON do Dolphin é separado e fica desativado no exemplo.

1. Na cópia isolada do LaunchBox 14.1, coloque as duas DLLs, o JSON e o `es_input.cfg` na pasta `Plugins/UnifiedEmulatorSetup`. Se já tiver um XML com os seus perfis, use esse ficheiro. O XML sintético serve para os testes do projeto.
2. Preencha o ID do emulador, o GUID, o nome exato e o índice XInput (0 a 3). A origem representa valores padronizados de SDL Gamepad. Use `InputEncoding = SdlGamepad` e `Backend = XInput` nos valores do JSON.
3. Aponte para `Dolphin.exe` portátil. Na entrada do emulador, passe `--user="<pasta do plugin>\dolphin-user" --exec %romfile%`. Ative a porta 1 como Standard Controller nas definições dessa cópia. O gerador prepara `dolphin-user/Config/GCPadNew.ini` na pré-execução. Atualiza apenas os mapeamentos que gere em `[GCPad1]`, preservando outras portas e os restantes valores.
4. Abra uma aplicação de diagnóstico como o [GCC Test Suite](https://github.com/greenwave-1/GTS/releases/tag/0.14.4). O GTS 0.14.4 precisa de NTSC ou EURGB60. No comando 8BitDo em modo XInput, A/B/X/Y mantêm a posição de Xbox, RB corresponde a Z e os gatilhos controlam L/R. O stick direito corresponde ao C-stick. O perfil é de GameCube, cujos comandos não incluem cliques nos sticks.

O executável do Dolphin, o ELF/DOL de teste e eventuais licenças ficam fora deste pacote. Execute os testes com `dotnet run --project ./tests -c Release`.
