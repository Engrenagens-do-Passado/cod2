# Chamado do Dever 2 · campanha soviética

A primeira hora do vídeo local vai de 299,2 s a 3.899,2 s. Começa no clareamento da carroceria e termina durante uma recarga com vista para o pátio ferroviário. Inclui transições, telas de vitória e diário. Os 23 marcos, cinco vídeos da Helengine e o recibo técnico estão no diretório privado `demake-harness/output/private/coletanea-20261226/primeira-hora/cod2`. A reprodução integral dessa hora ainda depende da integração dos personagens, do combate e dos scripts.

## Reprodução por comandos em Moscou

A meta atual é de 1.800 segundos contínuos desde o começo. A pasta privada `primeira-hora/cod2/partidas` separa as provas da simulação dos vídeos de cenário. A contagem de partida validada é **0 s**. Ainda faltam regras nativas da campanha, a colisão original do caminhão e os eventos de animação dos soldados. A última prova de diagnóstico vai até o aviso de uso no quadro 1.264. O visor do fuzil já aparece no quadro seguinte da referência.

O projeto `Campanha/Partida.csproj` compila em .NET 9 e usa a Helengine em precisão 64/64. A partir da raiz dos projetos, com o caminho da própria reserva ativa do Sweet Storage em `$reserva`, execute

```powershell
$clipes = 'demake-harness\output\private\coletanea-20261226\primeira-hora\cod2\partidas'
& .\cod2\ProvarPartida.ps1 -Lease $reserva -Measurements "$clipes\moscow-003\medidas.csv" -XModels -Video
```

O mesmo script lê a versão 002 sem `-XModels` e a versão 001 com `-Legacy001`. Sem `-Video`, executa apenas os testes e os dois passes físicos. Ele mantém os artefatos, os logs e os arquivos de erro na reserva. Usa `Invoke-QuietTask.ps1` e os pacotes do cache local. A verificação compara entradas, trajetória, eventos, hashes e tempos com o recibo publicado no diretório das medidas. Com vídeo, exige H.264 silencioso, 640 × 360 a 30 Hz e o número correto de quadros. O SHA-256 do MP4 permite conferir a codificação na mesma máquina.

* `estimate-003` lê o CSV `frame,x,y,z,yaw,pitch` com olho em unidades do mapa, graus e pitch positivo para cima. O último quadro é exclusivo. Os ângulos intermediários usam as observações da HelenUI e do fluxo. O estimador calcula comandos analógicos por realimentação de XY e velocidade. O motor resolve Z, apoios e colisões.
* `replay-003` lê apenas a fita sequencial HCTP da Helengine com avanço, lateral, yaw, pitch e ações. A identidade da fita inclui os hashes da referência, do nível, do perfil, da malha física e das instâncias. A câmera acompanha a cápsula a cada quatro passos de 120 Hz. A gravação usa os materiais sem iluminação calculada.
* `checks` executa testes isolados dos roteiros em `CampaignChecks` e `MoscowLessonChecks`. O segundo fornece um inventário e sinais sintéticos de fim de fala e dano somente durante o teste. A reprodução interrompe qualquer pedido de ativação de item sem a regra nativa de campanha.

## Conversão dos contatos e modelos

O programa compilado em `$reserva\build\bin\Partida\release\Partida.dll` aceita os comandos `contacts <mapa> <arquivo.d3dbsp> <novo.h2c>` e `instances <mapa> <arquivo.d3dbsp> <novo.json>`. Use apenas arquivos locais das revisões indicadas em `Campanha/Contatos.cs`. Os destinos permanentes já preparados são `private/<mapa>/contacts.h2c` e `private/<mapa>/instances.json`. As quatro listas foram comparadas com cada entrada do bloco 37, incluindo origem, escala, orientação e modelo de detalhe máximo disponível.

| Mapa | Volumes sólidos do mundo | Faces de terreno | Vértices implícitos | Triângulos emitidos | Objetos estáticos |
|---|---:|---:|---:|---:|---:|
| moscow | 8.178 | 9.953 | 511 | 190.025 | 768 |
| demolition | 13.889 | 10.575 | 421 | 277.663 | 1.674 |
| tankhunt | 19.561 | 22.365 | 680 | 342.931 | 845 |
| trainyard | 9.673 | 39.489 | 2.595 | 179.710 | 1.499 |

O IBSP 4 usa materiais no bloco 0, planos e volumes nos blocos 4–6, vértices e faces físicas nos blocos 29 e 31, partições e limites nos blocos 33–34 e intervalos de modelo no 35. Os índices de vértice −1 exigem a interseção dos três planos locais da face. Em trainyard, as partições 33, 4262 e 5245 não têm folhas com máscara de conteúdo e ficam de fora. A máscara de contato 0x02810011 vem de `CoD2MP_s.exe`, funções `sub_4f7f50` e `sub_4f9880` para o jogador ativo. Em Moscou a Helengine aceitou 189.385 triângulos estáticos após filtrar degenerados. A caixa 113 requer subida em uma superfície com inclinação de cerca de 1,3°. O teste `sloped-steps` em `helengine.character.tests` confere a opção `AllowSlopedSteps` desligada por padrão, ambas as orientações do triângulo, altura máxima, teto baixo e patamar plano.

Em `windows-20261226/cod2`, as bibliotecas `rigs`, `hele`, `english` e `materials.json` já contêm malhas, esqueletos, imagens e vínculos de materiais. A cadeia sem classe nativa recuperada é `CoD2MP_s.exe`, `sub_48e3a0` → `sub_48dfb0` para os níveis de detalhe e `sub_48e330` → `sub_48dc70` → `sub_48d910` e `sub_48d9a0` para os encaixes na pose de referência. `Cod2Rigs.cs` preservou os encaixes em HSKN, mas pulou os registros de colisão lidos em `sub_48e0d0`. A revisão 003 usa os 5.542 triângulos visuais de `vehicle_opel_blitz_snow` como apoio diagnóstico. A lista de Moscou inclui sete objetos adicionais, entre eles as duas posições da porta. Seis instâncias usam `mtl_egypt_well1`, sem mapa de cor convertido, e foram omitidas da imagem.

## Limites da campanha de Moscou

`windows-20261226/LEIA-ME.md` registra o SHA-256 de `Setup/Data/COD2SP_s.exe` como `03e98cb56c6c1096c6ac6c5328dc5d963507a5e0ae0ca4e3a67d8d5125bef933` e a ausência de código SP identificado para as referências procuradas. A seleção local de pseudocódigo corresponde à versão MP. Em `sub_4f5060` os registros de `g_useholdtime` e `g_useholdspawndelay` têm valores 0 e 1. Não foi localizado consumidor que determine a coleta do item. A versão específica da campanha permanece sem essa função.

Em `Setup/Data/main/iw_07.iwd/maps/moscow.gsc`, sem classe, o caminho PC normal considera `jumpto` vazio e `level.invertaxis` falso. `main` chama `takeallweapons` antes de dar a batata com carregador vazio. `misc` espera 0,05 s e 0,1 s antes de aplicar a origem de `intro_truck/tag_player` e yaw 290°. A simulação começa na pose desse encaixe. A relação entre a inicialização do script, a tela de título e o instante zero da gravação ainda não foi recuperada.

`grab_gun_door` consome o sinal de `gotcha_trig`, troca os modelos `intro_door` e `auto8498` e elimina `auto8493`, o volume *196. Já `intro_shooters_gungrab_anim` aguarda as animações de salto dos soldados. Só depois, no ramo com pausa, dispara `player_blocker_moves_and_deletes`. Este desloca *197 duas vezes por (115, −57,5, 0), em 1,4 s por movimento, com pausa de 0,6 s após o primeiro e exclusão 1 s após iniciar o segundo. Sem o instante do evento de animação, a prova omite o bloqueador e os três fuzis manipulados pelos aliados.

`look_training_rifle_hint` usa `grab_rifle_trig` apenas para a dica. `look_training` consulta `hasweapon("mosin_nagant")` a cada 0,1 s. A confirmação autoriza fornecer e selecionar a TT30 e pedir 10 cartuchos no carregador e 1.000 na reserva de cada uma das duas armas. A capacidade efetiva depende do inventário nativo. `maintain_ammo` repõe a arma atual com fração inferior a 0,2 a cada segundo até `grenade_training_done`. Após o retorno, `look_fire_hint` aguarda o fim de `moscow_rs1_goodcompass`. `look_waittilldamage` recebe um evento de dano por urso. `look_training` aguarda mais 0,25 s e abre o menu de inversão com controles congelados. Se houver nova tentativa, repete a espera por dois alvos distintos. Esses ramos passaram em testes de sinais isolados.

## Ensaio histórico de percurso

Com uma reserva própria ativa do MCP Sweet Storage, execute na raiz dos projetos em uma sessão do PowerShell em que `$reserva` contenha o caminho absoluto da reserva.

```powershell
& .\cod2\VerificarCampanha.ps1 -Lease $reserva
```

O script usa o lançador da raiz, a suíte de personagens com física habilitada, o compilador do SDK instalado e as referências do .NET 9. Compila separadamente as quatro fontes da campanha com `COD2_ROUTE_CHECK` e verifica duas execuções sem abrir janelas. Logs, erros e as duas versões das trajetórias ficam em `cod2-check` na reserva. O teste exige o mapa HELE já convertido em `cod2/private/moscow`. O executável original e o Desktop legado ficam fora desse processo.

O ensaio usa o Core da Helengine, o desserializador HELE 64/64, `StaticTriangleScene`, `CapsuleMotor`, `CharacterSimulation`, `FirstPersonView` e a fila de eventos do jogador. As ações programadas viram entrada de avanço e orientação por passo. O primeiro ponto fica sobre o chão na origem horizontal do caminhão, com orientação de 290°. Cada destino intermediário exige aproximação real da cápsula. No depósito, `MoscowTraining.TryPickup` verifica estado, distância e direção. A orientação de retorno também passa pelo controlador. A gravação para quando a cápsula toca a área de volta.

| Medida | Resultado |
|---|---|
| Física a 120 Hz | 4.603 passos, 4.408 com apoio, 176.385 triângulos |
| Eventos | Sala no passo 2.617, fuzil no 3.044, retorno confirmado no 4.603 |
| Câmera de Moscou | 960 poses com duração de 0,04 s, inclusive a última pausa |
| SHA-256 de `private/moscow/walk.json` | `8e25d6a8033639abe5dfcef1975ca3d59ddb4b10ef6b0fa3b88345dc4c902ba3` |
| SHA-256 de `private/moscow/walk-proof.json` | `a9476ccdf5ffdb30db6f8ca0b6a7de6eea2fcaa31f9818235b628e28446fe44f` |

Os dois arquivos coincidiram byte a byte entre as execuções locais. Esses hashes identificam a execução usada nos vídeos. A comparação automática procura divergências entre as execuções atuais para permitir futuras mudanças da engine.

## Dados e gravação

Na mídia local de PC, `Setup/Data/main`, os IBSP de versão 4 vêm de `iw_02.iwd` (moscow), `iw_01.iwd` (demolition) e `iw_03.iwd` (tankhunt e trainyard). `iw_13.iwd` fornece os materiais. O conversor lê os nomes do bloco 0, superfícies do 7, vértices do 8, índices do 9 e referências de cor dos materiais. A pesquisa dos gatilhos consultou o texto de entidades no bloco 37. Os quatro perfis passaram em `windows-test`. A conferência dos 452 modelos e 416 texturas locais incluiu SHA-256. Dos 938.304 triângulos, 937.952 têm uma referência de textura.

A CLI `StaticMeshConversionTests` aceita `windows-level cod2-<mapa> <main> <texturas-HELE> <novo-destino>`. A base de texturas já convertidas está em `demake-harness/output/private/windows-20261226/cod2/hele`. O comando `scene-footage <mapa-HELE> <câmera-json> <nova-saída> 0.0254` usa posições do mapa com Z para cima. Ambos devem passar pelo lançador da raiz, com saída de erro registrada e código de saída conferido.

O gravador fez uma segunda passagem na Helengine com a trajetória simulada em Moscou. Os demais vídeos usam caminhos de câmera interpolados. Demolição tem uma tomada no porão e outra na praça. A linha telefônica usa o beco de tankhunt e a estação usa os trilhos de trainyard. Todas as gravações foram verificadas com ffprobe, em H.264 960 × 540 a 25 quadros/s, formato yuv420p, sem áudio. Os vídeos não incorporam quadros da referência.

## Referências e limites

O pseudocódigo de `windows-20261226/cod2` provém de `CoD2MP_s.exe`, sem nomes de classes recuperados. `leitura.cpp` aponta o campo de visão em 0x004C8F40. Em `funcoes.cpp`, a atualização em `sub_4faa20`, o movimento em pé em `sub_50fdc0`, o cálculo de velocidade em `sub_50f670`, o atrito em `sub_50f170`, a aceleração em `sub_50f3c0` e o movimento aéreo em `sub_50fc80` sustentam o perfil inicial em `scene.json`. A velocidade é 190 polegadas/s à frente, com fatores 0,7 atrás e 0,8 de lado, gravidade de 800 polegadas/s², aceleração em pé de 9/s e arrasto de 5,5/s. O levantamento dos scripts e worldspawn da campanha não mostrou sobrescrita de gravidade ou velocidade para este trecho. A equivalência com as rotinas nativas de campanha permanece uma hipótese.

Os scripts de campanha estão legíveis em `iw_07.iwd/maps`. As linhas abaixo identificam a origem das regras reescritas em C#. A fila de tempos fica em `ActionScope` da Helengine.

| Arquivo e rotinas | Comportamento consultado |
|---|---|
| `moscow.gsc`, `main`, `misc` (1099), `look_training` (1475), `look_training_letlevobj2` (1382) | O início normal usa o encaixe `tag_player` de `intro_truck`. A aproximação à mesa considera a espera de 1 + 8 + 2 s e `gotcha_trig`. A sala usa `training_indoors_check`. O retorno usa `goback_trig`. |
| `moscow.gsc`, `objectives` (4390), `objective_breaks` (4326), `shoot_training` (2045), `shoot_training_skipcheck` (2172), `shoot_training_part2` (2187), `check_adsbutton` (1974) | Meta inicial 8, depois 3 ao terminar a fala ou 6 se quatro garrafas forem quebradas antes. O sinal de conclusão só muda ao atingir um alvo. Se três já quebraram durante a fala, é necessário mais um acerto. Depois vêm cinco acertos com mira de ao menos 85%. O script amostra a mira a cada 0,05 s. |
| `moscow.gsc`, `difficulty_test`, `mannequin_training`, `objective_nades`, `weapon_switch_training`, `waitforgrabwaepon` | Janela de 15 s para capacetes, golpe no manequim e três alvos distintos para batatas. A saída do arsenal exige PPSh, granada de fumaça americana e Stielhandgranate. |
| `moscow.gsc`, `smoke_waittill_thrown2`, `smoke_guy_dialogue`, `objective_nebelwerfer`, e `_gameskill.gsc`, `setSkill` (177–221) | O volume da fumaça é reavaliado após 1 s. A liberação depende do diálogo. A carga do lançador leva 10 s no fácil e 5 s nas outras dificuldades de PC. |
| `demolition.gsc`, `tntThink` (1666), `endingStart` (1798) | O sexto objetivo exige três cargas antes da retirada. |
| `tankhunt.gsc`, `cable_objective`, `cable_bypassed`, `cable`, `radio`, `get_sticky_bombs`, `tanks`, `tanks_objective`, `tank_ondeath` | Seis reparos com atalhos. A porta do porão libera quando resta um. O rádio ocupa 16 s. Sem a carga adesiva, a missão aguarda a coleta e mais 2 s. Após 1 s adicional começa o objetivo de três tanques distintos. |
| `trainyard.gsc`, `Trigger_PipeKill` (430), `Trigger_PipeHurt` (472) | Após os dois soldados chegarem e a espera de 0,25 s, os 44 pontos de efeitos determinam a janela de perigo de 1,35 s até antes de 2,45 s. |

`CampaignChecks` fornece eventos isolados às regras posteriores ao retorno. A reprodução ainda não dirige esses encontros no mapa. O caminho de fumaça testado é o da instrução normal. Os casos de arremesso antes de subir a escada, a duração das falas, o cálculo do dano, a criação dos tanques e a animação dos soldados continuam pendentes.

No ensaio histórico, a cápsula e o piso usam dimensões aproximadas e colisão sobre triângulos visíveis. Os testes de alcance de 96 unidades e alinhamento de 0,9 na coleta são hipóteses compiladas somente com `COD2_ROUTE_CHECK`. Os volumes usam o centro da cápsula e a coleta só atualiza o inventário lógico. Nessa versão anterior faltavam caminhão, mesa e fuzil. Há aberturas visíveis na neve em Moscou, materiais incompletos e sobreposição de decalques. A câmera do gravador usa sua própria projeção.

A contagem de 4.786 instâncias de `misc_model` da conversão atual exclui entidades de veículos, personagens e armas.
