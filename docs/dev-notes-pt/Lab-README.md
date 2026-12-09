# LaunchBox Unified Emulator Setup

Prova de conceito em C# para Windows e LaunchBox/Big Box 14.1. Converte um perfil de comando EmulationStation em configurações de input para o jogador 1. Inclui gerador de linha de comandos para RetroArch, testes locais e um adaptador para o hook de pré-lançamento. As instruções por emulador estão em [PCSX2](PCSX2.md), [Dolphin GameCube](Dolphin.md) e [Dolphin Wii](Wii.md).

## Executar os testes com fixtures

Na raiz do projeto, com o SDK .NET 10 e PowerShell 7:

```powershell
dotnet run --project ./tests -c Release
dotnet build ./tools/Generate -c Release
if ($LASTEXITCODE -ne 0) { throw 'Falhou a compilação do gerador.' }
$overlay = dotnet ./tools/Generate/bin/Release/net10.0/UnifiedEmulatorSetup.Generate.dll ./tests/Fixtures/es_input.cfg 03000000aabb0000ccdd000000000000 'Test Pad' 0
if ($LASTEXITCODE -ne 0) { throw 'Falhou a geração do ficheiro de teste.' }
$overlay | Set-Content -Encoding utf8 ./unified-emulator-setup.input.cfg
```

O executável de testes devolve código diferente de zero quando um teste falha. A CLI escreve a configuração em stdout e devolve código 1 para dados inválidos ou erro de leitura, e 2 para argumentos inválidos. O exemplo escreve apenas na raiz do projeto extraído. O `retroarch.cfg` de teste usa `config_save_on_exit = "false"` e contém opções de vídeo, áudio e input de outro jogador para comparação.

## Testar o hook numa cópia isolada

1. Prepare uma cópia de teste do LaunchBox 14.1 e um RetroArch portátil de teste com um único comando ligado. Use um jogo e um core de teste. Feche ambas as aplicações antes de copiar a DLL. Confirme os runtimes em `LaunchBox.runtimeconfig.json` e `BigBox.runtimeconfig.json`, se estiverem presentes. Localize a DLL dentro da cópia de teste:

   ```powershell
   Get-ChildItem 'C:\Lab\LaunchBox' -Filter Unbroken.LaunchBox.Plugins.dll -File -Recurse |
     Select-Object -ExpandProperty FullName
   dotnet build ./src/LaunchBox -c Release '-p:LaunchBoxSdk=C:\Lab\LaunchBox\Core\Unbroken.LaunchBox.Plugins.dll'
   ```

   Substitua o caminho do exemplo pelo resultado do seu ambiente. Copie `UnifiedEmulatorSetup.LaunchBox.dll` e `UnifiedEmulatorSetup.Core.dll` de `src/LaunchBox/bin/Release/net10.0-windows` para `Plugins\UnifiedEmulatorSetup` na cópia de teste. A DLL do SDK é fornecida pelo anfitrião. A descoberta do plugin nessa subpasta faz parte do ensaio.

2. Copie `tests/Fixtures/unified-emulator-setup.json` e `tests/Fixtures/es_input.cfg` para a pasta das DLLs. Para o primeiro ensaio, use o perfil de fixture. Consulte `Data\Emulators.xml` na cópia de teste para obter o ID da entrada RetroArch e preencha `EmulatorId`. Mantenha `Enabled: false` num primeiro arranque e confirme que o ficheiro gerado não aparece. Feche o frontend e mude para `Enabled: true`. Lance o jogo e confirme que aparece `unified-emulator-setup.input.cfg` na pasta do plugin. Repita em Big Box, removendo primeiro o ficheiro de laboratório. Uma segunda execução com os mesmos dados pode reutilizar o ficheiro existente.

3. Na entrada RetroArch da cópia de teste, acrescente o argumento abaixo à linha efetiva de arranque, preservando os argumentos do core e do jogo. Use um caminho absoluto para o ficheiro gerado. Confirme com `--verbose` e o log do emulador que o ficheiro é carregado **no primeiro arranque elegível**, desde que esse caminho ainda não exista. Para um ensaio determinista, indique explicitamente a configuração base de teste com `--config` se o perfil ainda não o fizer. Verifique que esta tem `config_save_on_exit = "false"`.

   ```text
   --appendconfig "C:\Lab\LaunchBox\Plugins\UnifiedEmulatorSetup\unified-emulator-setup.input.cfg"
   ```

4. Para validar input físico, use uma **cópia** do seu `es_input.cfg`, substitua GUID/nome no JSON e confirme no RetroArch o índice e a correspondência dos botões/eixos para o driver selecionado. Teste o jogador 1 e compare o hash do `retroarch.cfg` antes e depois. Verifique também um lançamento não RetroArch, uma aplicação adicional e um arranque com XML inválido. Se o anfitrião encaminhar `Trace`, procure os avisos de geração no seu diagnóstico.

Para desligar a experiência retire o argumento `--appendconfig` e desative o JSON. Em caso de falha, o hook deixa o lançamento prosseguir e um ficheiro gerado anteriormente pode continuar a ser lido se o argumento estiver configurado. Elimine esse ficheiro de laboratório antes de repetir o teste de falha. Faça os ensaios sequencialmente, com apenas um frontend a usar a mesma cópia.

### Crédito com Select no RetroArch

Numa entrada RetroArch dedicada a jogos arcade, use o caminho absoluto para `retroarch.exe` e o driver de comandos `xinput`. Ative `GenericXInput`, `RetroBatHotkeys` e `RetroArchCoinOnSelectRelease` no `unified-emulator-setup.json` dessa entrada. O core deve associar o Select do jogador 1 a crédito e `F13` deve estar livre para a configuração gerada.

O crédito é enviado quando se larga Select sozinho. Premir outro botão ou um gatilho durante o toque cancela o crédito. O plugin acompanha o primeiro comando XInput detetado e envia `F13` apenas enquanto a instância do RetroArch aberta para esse jogo está em primeiro plano. A opção é facultativa e deve ficar desligada em perfis que usem Select durante o jogo.

## O que foi verificado

- Geração determinística de botões, hats cardinais e eixos, incluindo os dois sentidos de eixos analógicos a partir de esquerda/cima no XML. Os perfis são escolhidos por GUID e nome exatos, com comparação do GUID sem distinguir maiúsculas.
- O preparador só publica para `retroarch.exe` com o ID selecionado quando o JSON está ativo. Publica por substituição de um ficheiro temporário na mesma pasta e conserva a versão anterior quando a validação da entrada falha. Os testes comparam byte a byte os ficheiros de origem e base.
- O ficheiro gerado contém `input_player1_joypad_index` e pares `_btn`/`_axis` das ações presentes no perfil. O par inclui `nul` para a modalidade não usada. As opções facultativas acrescentam as hotkeys ou a tecla de crédito descritas acima. O ficheiro base conserva as opções de vídeo, áudio, drivers, autodeteção, remaps e os restantes jogadores.
- O adaptador compilou contra a DLL oficial do LaunchBox 14.1. Os ensaios isolados usam o hook de pré-lançamento do LaunchBox e do Big Box.

## Análise técnica

### RetroBat

Revisão do commit `2b713647a29747d7838c66d77abbad95f928028b` de 23/11/2026. O launcher usa argumentos `-pNindex`, `-pNguid`, `-pNpath`, `-pNname` e contagens de inputs vindos do EmulationStation. `LoadControllerConfiguration` reconstrói os jogadores e lê `home/es_input.cfg` por `EsInput.Load`. Associa primeiro GUID compatível com nome, depois GUID e depois nome, com tratamento específico do teclado. `Controller` correlaciona dispositivos e índices SDL, DirectInput e XInput. Só depois `Program` seleciona o gerador e chama `Generate` para preparar o processo. [Program.cs](https://github.com/RetroBat-Official/emulatorlauncher/blob/2b713647a29747d7838c66d77abbad95f928028b/emulatorLauncher/Program.cs#L1261), [EsInput.cs](https://github.com/RetroBat-Official/emulatorlauncher/blob/2b713647a29747d7838c66d77abbad95f928028b/EmulatorLauncher.Common/EmulationStation/EsInput.cs), [Controller.cs](https://github.com/RetroBat-Official/emulatorlauncher/blob/2b713647a29747d7838c66d77abbad95f928028b/emulatorLauncher/Controller.cs).

O gerador Libretro lê `retroarch.cfg`, chama `WriteControllersConfig`, resolve índices e códigos conforme o backend ou deixa atuar os perfis nativos do RetroArch, consoante as opções, e guarda `retroarch.cfg` quando chega ao ramo de gravação. Há também caminhos para remaps, core options e overrides. Na prova de conceito, a separação é feita pelo mecanismo `--appendconfig` do RetroArch, com geração independente do caminho da configuração base. [Gerador Libretro](https://github.com/RetroBat-Official/emulatorlauncher/blob/2b713647a29747d7838c66d77abbad95f928028b/emulatorLauncher/Generators/LibRetro.Generator.cs#L1590), [Gerador de comandos](https://github.com/RetroBat-Official/emulatorlauncher/blob/2b713647a29747d7838c66d77abbad95f928028b/emulatorLauncher/Generators/Libretro.Controllers.cs), [CLI RetroArch](https://docs.libretro.com/guides/cli-intro/), [Sintaxe RetroArch](https://github.com/libretro/RetroArch/blob/master/retroarch.cfg).

O launcher e a biblioteca comum destinam-se ao .NET Framework 4.0, com Client Profile no launcher. Acoplam referências do Windows, Newtonsoft.Json, SharpDX/DirectInput e SQLite. O código de comandos também utiliza APIs nativas, incluindo SDL2/SDL3 e XInput. Migrar os projetos em bloco traria dependências que excedem o necessário para ler XML e emitir o ficheiro de input. [Projeto do launcher](https://github.com/RetroBat-Official/emulatorlauncher/blob/2b713647a29747d7838c66d77abbad95f928028b/emulatorLauncher/emulatorLauncher.csproj), [Projeto comum](https://github.com/RetroBat-Official/emulatorlauncher/blob/2b713647a29747d7838c66d77abbad95f928028b/EmulatorLauncher.Common/EmulatorLauncher.Common.csproj), [SDL](https://github.com/RetroBat-Official/emulatorlauncher/blob/2b713647a29747d7838c66d77abbad95f928028b/EmulatorLauncher.Common/Joysticks/SdlGameController.cs).

### Licenças e reuso

A distribuição RetroBat declara LGPL v3 para código próprio salvo licença upstream, distingue materiais da obra em CC BY-NC-SA 4.0 e inclui termos ligados à distribuição. O checkout de `emulatorlauncher` inspecionado não contém uma licença de raiz e os ficheiros centrais examinados não apresentam cabeçalhos de licença próprios. Essa declaração geral, por si só, não resolve a proveniência e os termos de cada módulo. O reuso direto deve partir da confirmação de licença e titularidade do ficheiro e das dependências, incluindo obrigações de distribuição e compatibilidade com o SDK do anfitrião. [Licença da distribuição RetroBat](https://github.com/RetroBat-Official/retrobat/blob/main/license.txt), [Árvore do commit inspecionado](https://github.com/RetroBat-Official/emulatorlauncher/tree/2b713647a29747d7838c66d77abbad95f928028b), [Licenciamento de repositórios GitHub](https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/customizing-your-repository/licensing-a-repository).

A prova de conceito reaproveita o formato de interoperabilidade e o padrão de geradores. A implementação e as fixtures são novas, com APIs da biblioteca base do .NET. O pacote contém código-fonte e dados sintéticos, sem código, binários ou recursos do RetroBat, do RetroArch ou do LaunchBox. Uma licença de distribuição para o código novo fica por decidir se o projeto for publicado.

### LaunchBox e Big Box

A referência oficial do SDK 14.1 documenta `IGameLaunchingPlugin` para LaunchBox e Big Box. `OnBeforeGameLaunching(IGame?, IAdditionalApplication?, IEmulator?)` é o evento de preparação. `OnAfterGameLaunched(IGame, IAdditionalApplication?, IEmulator?)` só é útil depois de um arranque bem-sucedido, e `OnGameExited()` pode ocorrer cedo para processos intermediários. O hook de pré-lançamento devolve `void` e não expõe um objeto de argumentos efetivos nem um cancelamento. O adaptador prepara o ficheiro de forma síncrona e a linha do emulador na cópia de teste aponta para o ficheiro por configuração explícita. O alvo 14.1 usa .NET 10 segundo o changelog. A versão 13.3 passou para .NET 6 e versões anteriores à 14.1 ficam fora deste alvo de compilação. [Hook oficial](https://contributors.launchbox-app.com/plugins/reference/Unbroken.LaunchBox.Plugins.IGameLaunchingPlugin), [IEmulator](https://contributors.launchbox-app.com/plugins/reference/Unbroken.LaunchBox.Plugins.Data.IEmulator), [Changelog oficial](https://api.launchbox-app.com/about/changelog), [Anúncio 13.3](https://www.youtube.com/watch?v=I3c3qlY56to).

A correspondência entre o perfil ES e o backend é uma condição do ensaio. O driver SDL2 do RetroArch pode usar índices SDL GameController para botões/eixos e índices SDL Joystick para dispositivos sem perfil reconhecido. Ligar um comando, por si só, não confirma que o índice ou os códigos ES funcionam em RetroArch. Também há que validar a precedência dos remaps e dos overrides do core num jogo real. [Driver SDL2 do RetroArch](https://github.com/libretro/RetroArch/blob/master/input/drivers_joypad/sdl2_joypad.c), [Overrides e remaps](https://docs.libretro.com/guides/overrides/).

### Próximos passos

1. **RetroArch** — estabelecer um teste de arranque em ambos os frontends e observar o caminho efetivo de configuração. Depois introduzir uma fonte de dispositivos independente do XML que distingue comandos iguais, traduz os códigos para o backend efetivo e resolve ordem de jogadores e hot-plug. Tratar geração falhada sem aplicar mapeamentos antigos e avaliar o isolamento por sessão antes de suportar lançamentos concorrentes. Acrescentar fixtures para mudanças de backend, concorrência e conflito com a autoconfiguração nativa.
2. **PCSX2 Qt** — começar por dois perfis sintéticos de comando padrão. Confirmar a pasta ativa, as secções `[Pad1]` e `[InputSources]` no `inis/PCSX2.ini` e a sintaxe de `SDL-N/…` ou `XInput-N/…`. Validar primeiro se existe uma forma suportada de selecionar um perfil isolado na versão alvo. Se for preciso editar um INI de teste, limitar as alterações às chaves de input conhecidas e testar repetição/ordem de chaves. Reservar multitap e periféricos para etapas posteriores. [Gerador PCSX2](https://github.com/RetroBat-Official/emulatorlauncher/blob/2b713647a29747d7838c66d77abbad95f928028b/emulatorLauncher/Generators/Pcsx2.Generator.cs#L584), [Comandos PCSX2](https://github.com/RetroBat-Official/emulatorlauncher/blob/2b713647a29747d7838c66d77abbad95f928028b/emulatorLauncher/Generators/Pcsx2.Controllers.cs#L118).
3. **Dolphin** — começar por GameCube em modo portátil com `User/Config/GCPadNew.ini`, preservando as secções e portas alheias. Confirmar `Device`, o índice para dispositivos com o mesmo nome e a sintaxe de inputs SDL por versão. Tratar Wii e `WiimoteNew.ini` separadamente, incluindo a seleção de fonte e extensões sem alterar hotkeys ou opções gerais. [GameCube no RetroBat](https://github.com/RetroBat-Official/emulatorlauncher/blob/2b713647a29747d7838c66d77abbad95f928028b/emulatorLauncher/Generators/Dolphin.GCControllers.cs), [Wii no RetroBat](https://github.com/RetroBat-Official/emulatorlauncher/blob/2b713647a29747d7838c66d77abbad95f928028b/emulatorLauncher/Generators/Dolphin.WiiControllers.cs), [Nomes SDL no gerador](https://github.com/RetroBat-Official/emulatorlauncher/blob/2b713647a29747d7838c66d77abbad95f928028b/emulatorLauncher/Generators/Dolphin.Controllers.cs#L762).
