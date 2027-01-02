<p align="center">
  <a href="README.md">English</a> &nbsp;|&nbsp;
  <strong>Português (Brasil)</strong> &nbsp;|&nbsp;
  <a href="README.ja.md">日本語</a>
</p>

# XivCharViewer

![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)
![Godot 4.7 .NET](https://img.shields.io/badge/Godot-4.7%20(.NET%20%2F%20Forward%2B)-478CBF?logo=godotengine&logoColor=white)
![Lumina](https://img.shields.io/badge/Lumina-8.x%20(Read--Only)-C8A86B)
![AI Assisted](https://img.shields.io/badge/Desenvolvido%20com-IA%20(Google%20Antigravity)-58B4FF)
![Licença: GPL v3](https://img.shields.io/badge/Licen%C3%A7a-GPLv3-blue.svg)

Aplicativo desktop em **C# (.NET 10) + Godot 4.7 (.NET / Forward+) + Lumina** para criação, importação de presets, glamour, poses, emotes e estúdio de fotos 3D de personagens de *Final Fantasy XIV* (compatível com **Dawntrail 7.x**), lendo diretamente os arquivos locais do jogo em modo **estritamente somente leitura (read-only)**.

> **Transparência — Projeto Desenvolvido com Assistência de IA**
>
> Este aplicativo foi idealizado pelo autor do repositório e **desenvolvido de forma colaborativa com o auxílio de Inteligência Artificial (Google Antigravity / Gemini)**. Arquitetura, decodificadores binários em C#, shaders PBR em Godot, interface gráfica e suíte de testes foram construídos e refinados iterativamente com assistência de IA.

> **Aviso Legal e Modo Somente Leitura**
>
> Este repositório **não contém nem distribui** nenhum asset, modelo 3D, textura, animação ou dado proprietário da Square Enix. O aplicativo apenas lê os arquivos `.sqpack` e presets `.dat` da instalação local de *Final Fantasy XIV* que o próprio usuário já possui no PC, sem escrever ou modificar nada na pasta do jogo. Arquivos gerados pelo usuário ficam exclusivamente em pastas locais do usuário (`%AppData%\XivCharViewer\Poses` para poses, `%AppData%\XivCharViewer\Mods` para pacotes `.pmp` importados, `%AppData%\XivCharViewer\CustomizePlus\templates` para templates Customize+, `%AppData%\XivCharViewer\StudioPresets` para presets do Estúdio GPose, `%AppData%\XivCharViewer\Wardrobe` para looks do Armário, `%AppData%\XivCharViewer\settings.json` para preferências e `Imagens\XivCharViewer` para fotos salvas rapidamente).

---

## Funcionalidades

### Criador de Personagens (Dawntrail 7.x)
- **Autodetecção da instalação:** encontra automaticamente a pasta local do FFXIV (Steam ou Standalone) e permite seleção manual.
- **Todas as 16 tribos/clãs × 2 gêneros:** decodificador nativo de modelos Dawntrail (`0x01000006`, skinning de 4 e 8 ossos) com deformação racial proporcional via `human.pbd`.
- **Customização completa de corpo e rosto:**
  - Sliders ao vivo de **Altura**, **Busto** e **Tamanho de Cauda / Orelhas**.
  - **6 Shape Keys faciais:** Mandíbula, Forma dos Olhos, Tamanho da Íris, Sobrancelhas, Nariz e Boca.
  - **7 Características Faciais** (`atr_fv_a..g` — cicatrizes, marcas, tatuagens) com ícones oficiais do jogo.
  - **Heterocromia (Odd Eyes)**, **Cor dos Lábios** (Claro/Escuro), **Cor de Tatuagens/Marcas** e **Pintura Facial BC4** (30 opções, com opção *Espelhar* e paletas Clara/Escura).
- **Seletores visuais oficiais:** grades com miniaturas decodificadas do jogo (`CharaMakeType` / `CharaMakeCustomize`) para Rosto, Cabelo (com busca por número, ID interno compatível com *Glamourer* e filtro *Modern Aesthetics*) e Cauda/Orelhas.
- **Paletas oficiais:** cores lidas diretamente de `chara/xls/charamake/human.cmp` (192 cores para Pele, Cabelo, Mechas, Olhos e Tatuagens; 96 cores Claro/Escuro para Lábios e Pintura Facial).

### Importador e Exportador de Presets Oficiais do FFXIV (`.dat`)
- Detecta automaticamente os presets salvos pelo criador de personagens do jogo (`FFXIV_CHARA_*.dat`) em `Documentos\My Games\FINAL FANTASY XIV - A Realm Reborn` (incluindo pastas sincronizadas no OneDrive e nomes localizados no Windows).
- Permite abrir qualquer arquivo `.dat` manualmente **e exportar o personagem atual para um arquivo oficial `FFXIV_CHARA_XX.dat` de 212 bytes** compatível com o Criador de Personagens do FFXIV.

### Glamour, Armas, Acessórios, Acessórios de Moda e Tinturas
- Catálogo pesquisável com milhares de peças equipáveis (**Cabeça, Tronco, Mãos, Pernas e Pés**), **mais de 2.100 Sets / Armaduras Completas** (equipa todos os slots correspondentes em 1 clique, separados por função), **Acessórios** (**Brincos, Colar, Braceletes, Anéis Dir./Esq.**), **Armas e Escudos** (Mão Principal, Secundária, armas duplas e pares acoplados), **Acessórios de Moda / Ornamentos** (asas, guarda-chuvas, mochilas) e **Óculos / Facewear do Dawntrail 7.0+ (730+ itens)**, com filtro automático de restrições por raça e gênero (`EquipRaceCategory`).
- **Armas Autênticas (Embainhar, Esqueletos Animados e Brilho AVFX):** posicionamento oficial por raça via `.atch` com transição suave por FK ao sacar/guardar a arma, esqueletos animados de armas (`weapon.pap` — Grimórios, Arcos, Globos de AST, Foices de RPR, Nouliths de SGE, Pincéis de PCT) e auras luminosas `.avfx` de armas relíquia/primais que desligam automaticamente ao embainhar.
- **125 tinturas oficiais (`Stain`)** com suporte completo a **2 canais de tintura** (`Dye 1` e `Dye 2`).
- Suporte aos formatos de material clássico (`characterlegacy.shpk`), Dawntrail (`character.shpk` com ColorSet de 64 bytes, `Roughness` e `Metalness` nativos) e tecidos translúcidos (`characterstockings.shpk`), respeitando a flag `HideBackfaces` do `.mtrl` (`cull_back` vs `cull_disabled`) para eliminar *Z-fighting* em capas e casacos com forro.
- **Recorte anti-clipping, variantes raciais e `/visor`:** suporte completo aos 64 bits do `equipmentparameter.eqp` (calças/botas, mangas/luvas, ocultação de rosto e óculos em elmos fechados via `HeadShowHead`, ocultação de topo do cabelo `atr_kam` + `shp_hib` sob chapéus, orelhas/chifres de Miqo'te/Elezen/Au Ra/Viera, buraco de cauda racial `atr_tls`/`atr_tlh`), máscaras `.imc` e alternância de **`/visor`** animado/brilho via `gimmickparameter.gmp` e `extra_met.est`.

### Emotes, Skills de Combate, VFX, Props e Postura Padrão / `/cpose`
- Leitor puro em C# de arquivos **Havok Tagfile v3 e v5** (`.sklb` e `.pap`) com fusão do esqueleto corporal (`b0001`) + esqueleto facial racial (`fXXXX`, ~184 ossos) e suporte a esqueletos customizados de mods.
- Decodificador completo de `hkaSplineCompressedAnimation` para **mais de 260 emotes oficiais** (em 6 categorias retráteis, com busca por nome ou **comando `/`** como `/vpose`, `/devourtaco`, `/bouquet`) com introdução em duas etapas (`*_start` → `*_loop`), **611 Habilidades de Combate filtradas pela arma equipada** (em categoria separada), retargeting de altura entre raças e curvatura/balanço natural da cauda (`resident/idle.pap`).
- **Props de Emotes e VFX Reais (`.avfx` / `.atex`):** decodifica mais de 53 props via TMB `C198` (*Devour Taco*, *Eat Pizza*, *Bouquet*, *Gridanian Gulp*, *Drink Tea*, *Read*, *Tomestone*) com posição animada na mão e escala racial `.atch`, além de VFX com texturas `.atex`, geometria 3D `Modl` e pontos luminosos ancorados em ossos (*Divine Arm*, *Divine Disk*, *Divine Tiara*).
- **Postura Padrão do Jogo e `/cpose`:** alterna entre **Pose do Criador (A-Pose)** e **Pose Padrão do Jogo** (Idle de combate com arma na mão + `/cpose`, ou arma guardada **Em Pé / Sentar na Cadeira / Sentar no Chão / Deitar** + todas as variantes oficiais de `/cpose`) com *crossfade* direto entre poses e expressões faciais sincronizadas.
- **Móveis de Estúdio para Poses de Sentar e Deitar:** 7 móveis PBR procedurais (*Banqueta de Estúdio*, *Banco Clássico*, *Poltrona de Veludo*, *Cubo Editorial*, *Divã de Estúdio*, *Cama Eorzeana* e *Almofada de Chão*) que aparecem automaticamente em **Sentar (Cadeira)**, **Sentar (Chão)** e **Deitar**, já ancorados na posição final da animação (sem deslizar nem clipar durante a transição), somem automaticamente durante emotes e oferecem ajuste de altura/profundidade, 6 cores de tecido e opção para fotos transparentes.
- **Animações faciais cronometradas (`C010`):** sincroniza automaticamente múltiplos eventos faciais ao longo do emote com transições suaves, seletor com **29 expressões faciais** (`/smile`, `/wink`, `/angry`, `/sad`, etc.) e piscar automático dos olhos (`cfxb_blink1`).
- **Editor manual de poses Pro (Gizmo 3D, Desfazer/Refazer e Espelhamento):** ajuste rotações X/Y/Z por sliders ou diretamente na cena 3D com o **Gizmo 3D de Ossos** (clique nas articulações e arraste os anéis X/Y/Z, oculto automaticamente em fotos e exportações), histórico de **50 níveis (`Ctrl+Z` / `Ctrl+Y`)**, **Espelhar Osso e Espelhar Pose Completa L⇄R** em 1 clique e salvar/carregar JSON.

### Armário de Looks (Botão Rápido `Armário` na Barra Superior)
- Salve snapshots completos da personagem (**Aparência + Glamour/Armas/Facewear + Pose/Móvel + Estúdio GPose**) em `%AppData%\XivCharViewer\Wardrobe` com captura automática de miniatura em estúdio.
- Grade visual com busca, atualização, duplicação, exclusão e **carregamento seletivo por camada** (*Aparência*, *Roupas*, *Pose* e *Estúdio*).

### Renderização PBR, 10 Skyboxes e Interface *Aether & Gold*
- **Shaders dedicados em Godot Forward+:**
  - Pele com *Pre-Integrated Skin SSS* e equalização de tonalidade na emenda do pescoço.
  - Cabelo com respeito à flag `HideBackfaces` do `.mtrl` (roteamento automático entre shaders 1-sided e 2-sided) e *Vertex AO* interno.
  - Sobrancelhas e cílios com alfa suave (`blend_mix`), além de shaders próprios para olhos e tatuagens faciais.
- **10 cenários / skyboxes procedurais sem emendas**, com chão e iluminação 3-pontos sincronizados + opção de exibir/ocultar grade:
  1. Estúdio Claro
  2. Estúdio Escuro
  3. Etéreo (inspirado no Criador do FFXIV)
  4. Pôr do Sol (Costa del Sol)
  5. Luar (Ishgard)
  6. Céu Pastel (Elpis)
  7. Preto Infinito (Spotlight)
  8. Estúdio Quente (Creme)
  9. Chroma Key (Verde)
  10. Chroma Key (Branco)
- **Interface *Aether & Gold*, 3 idiomas e múltiplos controles:** tema inspirado no visual moderno de *Final Fantasy*, tela cheia em janela, enquadramento rápido (**Corpo** / **Rosto**), seletor de idioma ao vivo (**Português**, **English**, **日本語**), gestos **multitoque** e suporte completo a **controle Xbox Series** com troca automática entre modo Teclado/Mouse e Controle e ícones vetoriais dos botões.

### Aba Plugins (Integrações Opcionais com Glamourer, Penumbra, Brio e Customize+)
- **Integração Glamourer (cartão retrátil liga/desliga):** detecta automaticamente os presets `.json` salvos pelo Glamourer no PC, permite carregar/salvar presets e **importar/exportar strings Base64 do Glamourer** (incluindo aparência, roupas, 2 tinturas, Facewear e `/visor`).
- **Integração Penumbra (cartão retrátil liga/desliga, VFS somente-leitura):** lê sua pasta local de mods do Penumbra e importa pacotes **`.pmp`** para `%AppData%\XivCharViewer\Mods` (com caminho visível, botão para abrir a pasta e desinstalação segura para a Lixeira do Windows) sem alterar arquivos do jogo nem do Penumbra.
  - Compatível com Penumbra **FileVersion 3 e 4** (`meta.json`, `default_mod.json`, `group_*.json`), páginas (`PageNames`) e todos os 4 tipos de grupo (**`Single`**, **`Multi`**, **`Imc`** toggles e **`Combining`**).
  - Suporta empilhamento por prioridade (mods acima sobrescrevem os de baixo apenas nos arquivos em conflito, com indicador `⚡`), manipulações de metadados (**`Atr`**, **`Shp`**, **`Eqdp`**, **`Eqp`**, **`Imc`**, **`Est`**, **`Gmp`**), texturas **BC7/BC5** via GPU (incluindo mipmaps contíguos do TexTools), samplers CRC32 nos `.mtrl`, esqueletos Havok v5 e lista de **Itens / Cabelos Afetados** com botão **`Equipar / Aplicar`** em 1 clique.
- **Integração Brio Poses (cartão retrátil liga/desliga):** detecta bibliotecas locais de poses do Brio/Anamnesis, importa arquivos **`.pose` (v1–v3)** e **CMTool legado (`.cmp`)** em *Model Space* com escopos **Pose Completa / Só Corpo / Só Expressão** e filtros de **Rotação / Posição / Escala**, além de exportar poses **Brio v3 `.pose`** compatíveis diretamente com o GPose do jogo.
- **Integração Customize+ & Editor de Ossos (cartão retrátil liga/desliga):** detecta automaticamente **Perfis** (mesclando templates ativos) e **Templates (`.json` v4–v7)** do Customize+ no PC, importa/exporta strings **Base64 GZip v7**, e oferece um **Editor de Corpo & Ossos** em tempo real (`Escala XYZ`, `Posição XYZ`, `Rotação XYZ`, propagação de filhos, `Espelhar L⇄R` e salvar `.json`).

### Estúdio GPose Pro & Captura de Fotos (Screenshot & Recorte)
- **Aba dedicada `Estúdio` (`Tecla 5`) com Presets (`.json`):**
  - **Olhar GPose (*Look-At* — Câmera & Mouse):** acompanha suavemente o centro real da câmera ou o cursor do mouse com **Só Olhos** ou **Olhos + Cabeça**, atalho rápido na barra superior e **tecla `F`** para congelar/descongelar a direção do olhar.
  - **Câmera Cinematográfica & Profundidade de Campo (DoF / Bokeh):** controle de **FOV** (`15°–70°`, presets *Retrato / Padrão / Ampla*), **Inclinação (Roll)** (`-45°..+45°`) e **DoF** com **Autofoco** ou foco manual.
  - **3 Luzes GPose Posicionáveis:** 3 luzes *Pontuais (Omni)* ou *Direcionais* independentes com cor RGB + atalhos de temperatura, botão **Posicionar na Câmera**, luz ambiente, marcadores 3D opcionais (ocultos na foto) e **6 climas prontos** (*Automático, Retrato Suave, Dramático, Rim Neon, Pôr do Sol Dourado, Luar Frio*).
  - **Filtros de Cor, Bloom & Vinheta:** **8 filtros prontos** (*Natural, Cinematográfico, Quente/Dourado, Frio/Ishgard, Pastel/Elpis, Vívido, Noir P&B, Sépia*), controles manuais de Exposição/Brilho/Contraste/Saturação, **Bloom / Glow** e **Vinheta** suave.
  - **Fundo com Imagem Personalizada:** carregue qualquer **PNG / JPG / WebP** atrás do personagem com **Preencher / Ajustar**, **Desfoque (Blur)**, **Brilho** e opção de manter o chão do estúdio.
- Captura limpa da cena 3D **sem HUD**, com opção de resolução nativa (**1×**) ou **2× (supersampling)** para máxima nitidez, acessível pelo botão de foto ou pela tecla `F12`.
- **Somente personagem (fundo transparente):** aplica **Auto-Crop automático** no canal alfa, removendo todo o espaço transparente vazio ao redor da personagem e preservando apenas uma margem segura antes de salvar o PNG.
- **Com fundo / Skybox:** abre o modal interativo **Prévia & Recorte do Canvas** antes da exportação, com:
  - Proporções prontas: `Original`, `Livre`, `16:9`, `9:16`, `4:5`, `3:4` e `1:1`.
  - Grade de regra dos terços, arraste do quadro, clique fora para centralizar e 4 cantos redimensionáveis.
  - Prévia da resolução final em pixels em tempo real, com **Salvar Rápido** ou **Exportar PNG...**.

### Aba Exportar — Exportação para Comunidade (`Tecla 6`)
- **Card de Glamour (estilo *Eorzea Collection*):** gera cards em alta definição **Paisagem (`1920×1080`)** ou **Retrato (`1080×1350`)** em 3 temas (*Aether & Gold*, *Pergaminho Claro* e *Minimalista*) combinando foto 2× da personagem com **nível mínimo**, **classes compatíveis**, ícones oficiais do jogo, tag `/visor`, **Tinturas 1 e 2**, prévia interativa e botão **Copiar Lista (Discord / Markdown)**.
- **Folha de Referência para Artistas (*Turnaround Sheet* — `2560×1440` PNG):** captura automaticamente 4 vistas na mesma escala (**Frente `0°`**, **Perfil `±90°`**, **Costas `180°`** e **Close do Rosto**) com linhas-guia sutis opcionais, fundo neutro ou transparente, opção de cores fiéis e **Paleta Oficial com códigos `#HEX`**.
- **Turntable 360° & Clipe de Emote (GIF / PNG / WebM & MP4):** encoder **GIF89a + LZW + quantização Median-Cut (255 cores) em C# puro** (zero dependências externas) com loop infinito e **fundo transparente com auto-crop unificado**, **Sequência PNG** sem perdas e detecção automática de `ffmpeg` para **WebM (VP9 alpha) / MP4**.

---

## Soluções Open Source Utilizadas

Este projeto apoia-se em tecnologias e bibliotecas de código aberto (que mantêm suas respectivas licenças MIT):

| Projeto | Uso no XivCharViewer | Licença | Link |
| --- | --- | --- | --- |
| **Godot Engine 4.7 (.NET)** | Motor 3D (Forward+), shaders GLSL/GDShader, viewport de captura e UI | MIT | https://godotengine.org |
| **Lumina & Lumina.Excel** | Leitura somente-leitura de arquivos `.sqpack`, tabelas Excel (`Exd`) e assets do FFXIV | MIT | https://github.com/NotAdam/Lumina |
| **.NET 10 SDK / C#** | Runtime, biblioteca core desacoplada da engine e suíte de testes | MIT | https://github.com/dotnet/runtime |

### Plugins Open Source de FFXIV Consultados e Agradecimentos
A implementação dos decodificadores próprios em C# (somente-leitura, sem alterar o jogo) e das integrações opcionais da aba Plugins foi viabilizada pelo código aberto e documentação técnica mantidos pela comunidade de FFXIV:

| Projeto da Comunidade | Formatos e Compatibilidade Consultados | Repositório |
| --- | --- | --- |
| **Penumbra & Penumbra.GameData** | Estrutura `.pmp` v3/v4, empilhamento VFS por prioridade, grupos (`Single`/`Multi`/`Imc`/`Combining`) e manipulações `Eqp`/`Eqdp`/`Imc`/`Est`/`Gmp`/`Atr`/`Shp` | https://github.com/xivdev/Penumbra |
| **Glamourer** | Presets `.json`, strings Base64 v6, IDs internos de cabelos, Facewear e `/visor` | https://github.com/Ottermandias/Glamourer |
| **Brio** | Arquivos de pose `.pose` (v1–v3) e `.cmp` legado, transformações em *Model Space* e mapa de ossos do Anamnesis | https://github.com/Etheirys/Brio |
| **Customize+** | Perfis e Templates (`.json` v4–v7), formato de área de transferência GZip+Base64 v7, escala em *Model Space* e propagação de ossos filhos | https://github.com/Aether-Tools/CustomizePlus |
| **Anamnesis / Ktisis / FFXIVClientStructs / TexTools** | Documentação dos formatos binários `.mdl`, `.mtrl`, `.tex`, `human.cmp`, `human.pbd`, `.pap`/Havok e `FFXIV_CHARA_*.dat` | https://github.com/aers/FFXIVClientStructs |

---

## Arquitetura do Projeto

```text
XivCharViewer/
├── .github/workflows/release.yml    # Workflow automático de Release Windows x64 no GitHub Actions
├── scripts/build-release.ps1        # Script local para gerar o .zip standalone do Windows x64
├── src/
│   ├── XivViewer.Core/              # Biblioteca C# pura (independente do Godot)
│   │   ├── Decoders/                # MDL Dawntrail, MTRL, TEX, SKLB, Havok Tagfile/Spline
│   │   ├── Models/                  # Estruturas de personagem, equipamentos, malhas e esqueleto
│   │   └── Services/                # Lumina GameData, Catálogos, Paletas, Presets .dat, PBD, EQP
│   └── XivViewer.Godot/             # Aplicação desktop Godot 4.7 (.NET / Forward+)
│       ├── Assets/                  # Ícones da aplicação (icon.png / icon.ico)
│       ├── Scenes/                  # Cena principal (Main.tscn)
│       ├── Scripts/Rendering/       # Montagem 3D, malhas, texturas, câmera orbital e pose/animação
│       ├── Scripts/UI/              # Tema Aether & Gold, painéis, seletores e modal de recorte
│       └── Shaders/                 # Shaders PBR (pele, cabelo 1/2-sided, sobrancelhas, olhos, gear, skybox)
└── tests/
    └── XivViewer.Core.Tests/        # Suíte de validação (166 testes sobre dados reais do jogo)
```

---

## Download (Versão Pronta — Windows x64)

Se você não quer compilar o projeto, basta baixar o `.zip` mais recente na aba **[Releases](https://github.com/otaconlink/XivCharViewer/releases)**:

1. Baixe `XivCharViewer-vX.Y.Z-win-x64.zip` e extraia em qualquer pasta.
2. Execute `XivCharViewer.exe` (não precisa instalar Godot nem .NET SDK).
3. Na primeira abertura, o Windows SmartScreen pode exibir o aviso padrão de app sem assinatura comercial (*Mais informações → Executar assim mesmo*). Os releases oficiais são compilados automaticamente via **GitHub Actions** a partir deste código-fonte e acompanham `SHA256SUMS.txt`.

---

## Como Compilar do Código-Fonte

### Requisitos
- **.NET 10 SDK**
- **Godot Engine 4.7.2+ (.NET / C#)**
- Instalação local de **Final Fantasy XIV** no PC

### Compilar, Testar e Empacotar

```powershell
# 1. Restaurar pacotes NuGet e compilar a solução
dotnet restore XivCharViewer.sln
dotnet build XivCharViewer.sln

# 2. (Opcional) Rodar a suíte de validação do Core
dotnet run --project tests/XivViewer.Core.Tests/XivViewer.Core.Tests.csproj

# 3. (Opcional) Gerar o pacote .zip pronto para Windows x64 localmente
.\scripts\build-release.ps1 -Version "0.12.0"
```

Para executar a aplicação pelo editor, abra `src/XivViewer.Godot/project.godot` no **Godot 4.7 (.NET)** e pressione **F5**.

### Controles e Atalhos
- **Mouse / Teclado:** botão esquerdo + arrastar (orbitar), direito/meio + arrastar (pan), roda do mouse (zoom), teclas `1`–`6` (abas), `F` (congelar/descongelar Olhar), `Ctrl+Z` / `Ctrl+Y` (Desfazer/Refazer pose), `Tab` (ocultar painel), `F11` (tela cheia), `F12` (foto rápida), `Esc` (fechar modais).
- **Controle Xbox Series:** `D-Pad` (navegar na interface), `A` (selecionar/confirmar), `B` (voltar/fechar), `LB`/`RB` (trocar abas), `RS` (orbitar câmera), `LS` (mover câmera), `LT`/`RT` (zoom), `Y` (foto rápida), `X` (alternar Corpo/Rosto), `View` (ocultar HUD), `Menu` (tela cheia).
- **Tela de Toque:** 1 dedo (orbitar), pinça com 2 dedos (zoom), arrastar com 2 dedos (pan).

---

## Licença

Este projeto é distribuído sob a **[GNU General Public License v3.0](LICENSE)** (`GPL-3.0-only`), garantindo compatibilidade com o ecossistema open source de plugins da comunidade FFXIV (como Glamourer, Penumbra, Brio e Customize+).
