using System.Globalization;

namespace XivViewer.Core.Services;

/// <summary>
/// Lightweight multi-language localization service supporting Português (Brasil), English, and 日本語
/// — matching the 3 languages of the project READMEs.
/// </summary>
public static class L
{
    public static readonly (string Code, string NativeName)[] SupportedLanguages =
    [
        ("pt-BR", "Português"),
        ("en", "English"),
        ("ja", "日本語")
    ];

    public static string CurrentLanguage { get; private set; } = "pt-BR";

    public static string DetectDefaultLanguage()
    {
        string two = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
        return two switch
        {
            "pt" => "pt-BR",
            "ja" => "ja",
            _ => "en"
        };
    }

    public static void SetLanguage(string? languageCode)
    {
        if (string.IsNullOrWhiteSpace(languageCode))
        {
            CurrentLanguage = DetectDefaultLanguage();
            return;
        }

        string norm = languageCode.Trim().ToLowerInvariant();
        CurrentLanguage = norm switch
        {
            "pt" or "pt-br" or "pt_br" => "pt-BR",
            "ja" or "ja-jp" or "jp" => "ja",
            _ => "en"
        };
    }

    public static string T(string key)
    {
        if (Strings.TryGetValue(key, out var tuple))
        {
            return CurrentLanguage switch
            {
                "en" => tuple.En,
                "ja" => tuple.Ja,
                _ => tuple.Pt
            };
        }
        return key;
    }

    public static string F(string key, params object[] args)
    {
        string fmt = T(key);
        try
        {
            return string.Format(fmt, args);
        }
        catch
        {
            return fmt;
        }
    }

    // Key -> (Português BR, English, 日本語)
    private static readonly Dictionary<string, (string Pt, string En, string Ja)> Strings = new(StringComparer.Ordinal)
    {
        // === TOP BAR & NAVIGATION ===
        ["app.game_folder"] = ("Pasta FFXIV", "FFXIV Folder", "FFXIV フォルダ"),
        ["app.game_folder.tip"] = ("Selecionar pasta de instalação do Final Fantasy XIV (Somente Leitura)", "Select Final Fantasy XIV installation folder (Read-Only)", "FFXIV インストールフォルダを選択（読み取り専用）"),
        ["app.detecting"] = ("Detectando FFXIV...", "Detecting FFXIV...", "FFXIV を検出中..."),
        ["app.not_detected"] = ("FFXIV não detectado", "FFXIV not detected", "FFXIV が見つかりません"),
        ["app.not_detected.hint"] = ("Clique em 'Pasta FFXIV' no topo para selecionar a instalação do jogo.", "Click 'FFXIV Folder' at the top to select your game installation.", "上部の「FFXIV フォルダ」からゲームのインストール先を選択してください。"),
        ["app.initializing"] = ("Inicializando...", "Initializing...", "初期化中..."),
        ["app.select_ffxiv_title"] = ("Selecionar pasta do Final Fantasy XIV", "Select Final Fantasy XIV folder", "FFXIV フォルダを選択"),
        ["app.lang.tip"] = ("Idioma da interface (Português / English / 日本語)", "Interface language (Português / English / 日本語)", "表示言語（Português / English / 日本語）"),

        ["cam.body"] = ("Corpo", "Body", "全身"),
        ["cam.body.tip"] = ("Enquadrar corpo inteiro (Xbox: X)", "Frame full body (Xbox: X)", "全身を表示（Xbox: X）"),
        ["cam.face"] = ("Rosto", "Face", "顔"),
        ["cam.face.tip"] = ("Focar câmera no rosto (Xbox: X)", "Focus camera on face (Xbox: X)", "顔にフォーカス（Xbox: X）"),
        ["cam.light"] = ("Luz", "Light", "照明"),
        ["cam.light.tip"] = ("Exposição da iluminação do estúdio", "Studio lighting exposure", "スタジオ照明の露出"),
        ["cam.skybox.tip"] = ("Selecionar cenário / skybox e iluminação do estúdio (Xbox: L3)", "Select studio backdrop / skybox & lighting (Xbox: L3)", "背景／スカイボックスと照明を選択（Xbox: L3）"),
        ["cam.grid"] = ("Grade", "Grid", "グリッド"),
        ["cam.grid.tip"] = ("Mostrar/ocultar grade arquitetônica do fundo e do chão", "Show/hide backdrop and floor grid", "背景と床のグリッドを表示／非表示"),
        ["cam.photo"] = ("📷 Foto", "📷 Photo", "📷 撮影"),
        ["cam.photo.tip"] = ("Capturar PNG da personagem (com ou sem fundo, até 2× resolução) — F12 / Xbox View", "Capture character PNG (with or without background, up to 2× res) — F12 / Xbox View", "PNG スクリーンショットを撮影（透過／背景あり、最大 2× 解像度）— F12 / Xbox View"),
        ["cam.fullscreen"] = ("⛶ Tela Cheia", "⛶ Fullscreen", "⛶ 全画面"),
        ["cam.windowed"] = ("❐ Janela", "❐ Windowed", "❐ ウィンドウ"),
        ["cam.fullscreen.tip"] = ("Alternar Tela Cheia em Janela (Borderless) — Atalho: F11", "Toggle Borderless Fullscreen — Shortcut: F11", "ボーダーレス全画面を切り替え（ショートカット: F11）"),

        // === SKYBOXES (0..9) ===
        ["sky.0"] = ("Estúdio Claro", "Light Studio", "ライトスタジオ"),
        ["sky.1"] = ("Estúdio Escuro", "Dark Studio", "ダークスタジオ"),
        ["sky.2"] = ("Etéreo (Criador FFXIV)", "Aetherial (FFXIV Creator)", "エーテル空間（キャラクリ風）"),
        ["sky.3"] = ("Pôr do Sol (Costa del Sol)", "Sunset (Costa del Sol)", "夕焼け（コスタ・デル・ソル）"),
        ["sky.4"] = ("Luar (Ishgard)", "Moonlight (Ishgard)", "月夜（イシュガルド）"),
        ["sky.5"] = ("Céu Pastel (Elpis)", "Pastel Sky (Elpis)", "パステル空（エルピス）"),
        ["sky.6"] = ("Preto Infinito (Spotlight)", "Infinite Black (Spotlight)", "漆黒（スポットライト）"),
        ["sky.7"] = ("Estúdio Quente (Creme)", "Warm Studio (Cream)", "ウォームスタジオ（クリーム）"),
        ["sky.8"] = ("Chroma Key (Verde)", "Chroma Key (Green)", "クロマキー（グリーン）"),
        ["sky.9"] = ("Chroma Key (Branco)", "Chroma Key (White)", "クロマキー（ホワイト）"),

        // === SIDE RAIL TABS ===
        ["tab.character.rail"] = ("◈\nPersonagem", "◈\nCharacter", "◈\nキャラ"),
        ["tab.character.tip"] = ("Customizar Raça, Rosto, Cabelo e Cores (Tecla 1 / Xbox LB·RB)", "Customize Race, Face, Hair & Colors (Key 1 / Xbox LB·RB)", "種族・顔・髪・色をカスタマイズ（キー 1 / Xbox LB·RB）"),
        ["tab.character.title"] = ("PERSONAGEM", "CHARACTER", "キャラクター"),

        ["tab.glamour.rail"] = ("❖\nRoupas", "❖\nGlamour", "❖\n装備"),
        ["tab.glamour.tip"] = ("Glamour, Facewear, /visor e Tinturas 2 Canais (Tecla 2 / Xbox LB·RB)", "Glamour, Facewear, /visor & 2-Channel Dyes (Key 2 / Xbox LB·RB)", "装備試着・眼鏡・/visor・2チャンネル染色（キー 2 / Xbox LB·RB）"),
        ["tab.glamour.title"] = ("ROUPAS / GLAMOUR", "GLAMOUR / EQUIPMENT", "装備・ミラプリ"),

        ["tab.anim.rail"] = ("▶\nAnimações", "▶\nAnimations", "▶\nポーズ"),
        ["tab.anim.tip"] = ("Emotes, Expressões Faciais e Poses 3D (Tecla 3 / Xbox LB·RB)", "Emotes, Facial Expressions & 3D Poses (Key 3 / Xbox LB·RB)", "エモート・表情・3D ポーズ編集（キー 3 / Xbox LB·RB）"),
        ["tab.anim.title"] = ("ANIMAÇÕES & POSES", "ANIMATIONS & POSES", "エモート＆ポーズ"),

        ["tab.plugins.rail"] = ("✦\nPlugins", "✦\nPlugins", "✦\nプラグイン"),
        ["tab.plugins.tip"] = ("Integração Glamourer e Penumbra Mods (Tecla 4 / Xbox LB·RB)", "Glamourer & Penumbra Mods Integration (Key 4 / Xbox LB·RB)", "Glamourer・Penumbra Mod 連携（キー 4 / Xbox LB·RB）"),
        ["tab.plugins.title"] = ("PLUGINS (GLAMOURER / PENUMBRA)", "PLUGINS (GLAMOURER / PENUMBRA)", "プラグイン（GLAMOURER / PENUMBRA）"),

        ["rail.hide"] = ("▸\nOcultar", "▸\nHide", "▸\n隠す"),
        ["rail.show"] = ("◂\nPainel", "◂\nPanel", "◂\nパネル"),
        ["rail.toggle.tip"] = ("Ocultar / Mostrar painel lateral (Tab / Xbox Y)", "Hide / Show side panel (Tab / Xbox Y)", "サイドパネルを表示／非表示（Tab / Xbox Y）"),

        // === BOTTOM HINTS (MOUSE/TOUCH vs XBOX) ===
        ["hint.desktop"] = ("Arraste Esq. / 1 Dedo: Girar  •  Arraste Dir. / 2 Dedos: Mover  •  Scroll / Pinça: Zoom  •  F11: Tela Cheia  •  F12: Foto  •  Tab: Painel",
                            "Left Drag / 1-Finger: Orbit  •  Right Drag / 2-Finger: Pan  •  Wheel / Pinch: Zoom  •  F11: Fullscreen  •  F12: Photo  •  Tab: Panel",
                            "左ドラッグ／1本指: 回転  •  右ドラッグ／2本指: 移動  •  ホイール／ピンチ: ズーム  •  F11: 全画面  •  F12: 撮影  •  Tab: パネル"),
        ["hint.xbox"] = ("🎮 [RS] Girar  •  [LT/RT] Zoom  •  [LS/D-Pad] Navegar/Mover  •  [LB/RB] Abas  •  [X] Corpo/Rosto  •  [Y] Painel  •  [View] Foto  •  [Menu] Play/Pause  •  [R3] Reset  •  [L3] Cenário",
                         "🎮 [RS] Orbit  •  [LT/RT] Zoom  •  [LS/D-Pad] Navigate/Pan  •  [LB/RB] Tabs  •  [X] Body/Face  •  [Y] Panel  •  [View] Photo  •  [Menu] Play/Pause  •  [R3] Reset  •  [L3] Skybox",
                         "🎮 [RS] 回転  •  [LT/RT] ズーム  •  [LS/十字] 操作／移動  •  [LB/RB] タブ  •  [X] 全身／顔  •  [Y] パネル  •  [View] 撮影  •  [Menu] 再生／停止  •  [R3] リセット  •  [L3] 背景"),

        // Short labels for authentic Xbox Series button glyph bars
        ["gp.move"] = ("Mover", "Pan", "移動"),
        ["gp.orbit"] = ("Girar", "Orbit", "回転"),
        ["gp.zoom"] = ("Zoom", "Zoom", "ズーム"),
        ["gp.nav"] = ("Navegar", "Navigate", "選択移動"),
        ["gp.select"] = ("Selecionar", "Select", "決定"),
        ["gp.back"] = ("Voltar", "Back", "戻る"),
        ["gp.tabs"] = ("Abas", "Tabs", "タブ切替"),
        ["gp.cam"] = ("Corpo/Rosto", "Body/Face", "全身／顔"),
        ["gp.panel"] = ("Painel", "Panel", "パネル"),
        ["gp.photo"] = ("Foto", "Photo", "撮影"),
        ["gp.play"] = ("Play/Pause", "Play/Pause", "再生／停止"),
        ["gp.reset"] = ("Reset", "Reset", "リセット"),
        ["gp.sky"] = ("Cenário", "Skybox", "背景"),
        ["gp.resize"] = ("Tamanho", "Resize", "サイズ"),
        ["gp.ratio"] = ("Proporção", "Ratio", "比率"),

        // === CHARACTER TAB ===
        ["char.presets.title"] = ("Presets do Criador do FFXIV (.dat)", "FFXIV Character Creator Presets (.dat)", "FFXIV キャラクリ保存データ（.dat）"),
        ["char.presets.searching"] = ("Procurando presets salvos no PC...", "Searching saved presets on PC...", "PC 内の保存データを検索中..."),
        ["char.presets.found"] = ("{0} preset(s) encontrado(s) no FFXIV", "{0} FFXIV preset(s) found", "FFXIV 保存データ {0} 件を検出"),
        ["char.presets.none"] = ("Nenhum preset salvo encontrado", "No saved presets found", "保存データが見つかりません"),
        ["char.presets.import"] = ("Importar Preset", "Import Preset", "プリセット読込"),
        ["char.presets.import.tip"] = ("Carregar todas as customizações de rosto, corpo, cabelo e cores deste preset do FFXIV", "Load all face, body, hair, and color settings from this FFXIV preset", "顔・体格・髪・色設定をすべて読み込みます"),
        ["char.presets.refresh.tip"] = ("Atualizar lista de presets salvos do FFXIV", "Refresh saved FFXIV preset list", "保存データ一覧を更新"),
        ["char.presets.open_dat"] = ("Abrir .dat...", "Open .dat...", ".dat を開く..."),
        ["char.presets.open_dat.tip"] = ("Selecionar manualmente qualquer arquivo FFXIV_CHARA_XX.dat", "Manually pick any FFXIV_CHARA_XX.dat file", "任意の FFXIV_CHARA_XX.dat ファイルを選択"),
        ["char.presets.export_dat"] = ("Exportar .dat...", "Export .dat...", ".dat を書き出す..."),
        ["char.presets.export_dat.tip"] = ("Salvar aparência atual como arquivo oficial FFXIV_CHARA_XX.dat compatível com o Criador do FFXIV", "Save current appearance as an official FFXIV_CHARA_XX.dat preset file", "現在のキャラクリを公式 FFXIV_CHARA_XX.dat 形式で保存"),
        ["char.presets.open_dialog"] = ("Abrir Preset do FFXIV (FFXIV_CHARA_*.dat)", "Open FFXIV Preset (FFXIV_CHARA_*.dat)", "FFXIV プリセットを開く (FFXIV_CHARA_*.dat)"),
        ["char.presets.save_dialog"] = ("Exportar Preset Oficial do FFXIV (.dat)", "Export Official FFXIV Preset (.dat)", "FFXIV 公式プリセットを書き出す (.dat)"),
        ["char.presets.none_dropdown"] = ("Nenhum FFXIV_CHARA_*.dat detectado", "No FFXIV_CHARA_*.dat detected", "FFXIV_CHARA_*.dat が見つかりません"),
        ["char.presets.no_folder"] = ("Pasta de presets não encontrada (use 'Abrir .dat...')", "Preset folder not found (use 'Open .dat...')", "保存フォルダが見つかりません（「.dat を開く...」を使用）"),
        ["char.presets.none_in_folder"] = ("Nenhum preset em {0}", "No presets in {0}", "{0} にプリセットがありません"),
        ["char.presets.invalid"] = ("Arquivo inválido: selecione um preset FFXIV_CHARA_XX.dat válido do jogo.", "Invalid file: select a valid FFXIV_CHARA_XX.dat preset.", "無効なファイル：有効な FFXIV_CHARA_XX.dat を選択してください。"),
        ["char.presets.exported"] = ("Preset FFXIV exportado: {0}", "FFXIV preset exported: {0}", "FFXIV プリセットを書き出しました: {0}"),
        ["char.presets.imported"] = ("Preset importado: {0}", "Preset imported: {0}", "プリセットを読み込みました: {0}"),
        ["char.presets.removed_items"] = ("Removido(s) por raça/gênero: {0}", "Removed due to race/gender: {0}", "種族・性別制限により解除: {0}"),
        ["char.features.toggle_tip"] = ("{0} (Clique para ativar/desativar)", "{0} (Click to toggle)", "{0}（クリックで切替）"),

        ["char.sec.race_body"] = ("Raça / Clã e Corpo", "Race / Clan & Body", "種族・部族＆体格"),
        ["char.gender.male"] = ("Masculino", "Male", "男性"),
        ["char.gender.female"] = ("Feminino", "Female", "女性"),
        ["char.slider.height"] = ("Altura:", "Height:", "身長:"),
        ["char.slider.bust"] = ("Busto:", "Bust:", "胸囲:"),
        ["char.slider.tail"] = ("Cauda:", "Tail:", "尾の長さ:"),
        ["char.slider.ears"] = ("Orelhas:", "Ears:", "耳の長さ:"),

        ["char.sec.face"] = ("Rosto e Traços Faciais", "Face & Facial Features", "顔＆輪郭・パーツ"),
        ["char.face"] = ("Rosto", "Face", "顔のタイプ"),
        ["char.shape.jaw"] = ("Mandíbula", "Jaw", "輪郭"),
        ["char.shape.eye"] = ("Forma dos Olhos", "Eye Shape", "目のタイプ"),
        ["char.shape.iris"] = ("Tamanho da Íris", "Iris Size", "瞳の大きさ"),
        ["char.shape.eyebrows"] = ("Sobrancelhas", "Eyebrows", "眉のタイプ"),
        ["char.shape.nose"] = ("Nariz", "Nose", "鼻の形"),
        ["char.shape.mouth"] = ("Boca", "Mouth", "口の形"),
        ["char.shape.type_n"] = ("Tipo {0}", "Type {0}", "タイプ {0}"),
        ["char.iris.large"] = ("Grande", "Large", "大きい"),
        ["char.iris.small"] = ("Pequena", "Small", "小さい"),
        ["char.features.title"] = ("Características Faciais (Cicatrizes / Marcas)", "Facial Features (Scars / Markings)", "ほくろや傷など"),

        ["char.sec.hair_tail"] = ("Cabelo e Cauda / Orelhas", "Hair & Tail / Ears", "髪型＆尾・耳"),
        ["char.hair"] = ("Cabelo", "Hairstyle", "髪型"),
        ["char.hair.unlockable"] = ("Incluir desbloqueáveis (Modern Aesthetics ★)", "Include unlockable hairstyles (Modern Aesthetics ★)", "ヘアカタログ追加髪型を含める（★）"),
        ["char.tail_or_ears"] = ("Cauda / Orelhas", "Tail / Ears", "尾／耳"),
        ["char.tail"] = ("Cauda", "Tail", "尾の形"),
        ["char.ears"] = ("Orelhas (Viera)", "Ears (Viera)", "耳の形（ヴィエラ）"),

        ["char.sec.colors"] = ("Cores Oficiais e Maquiagem (human.cmp)", "Official Colors & Makeup (human.cmp)", "公式カラー＆メイク（human.cmp）"),
        ["char.color.skin"] = ("Cor da Pele", "Skin Color", "肌の色"),
        ["char.color.hair"] = ("Cor do Cabelo", "Hair Color", "髪の色"),
        ["char.color.highlights_toggle"] = ("Ativar Mechas (Highlights)", "Enable Highlights", "メッシュを入れる"),
        ["char.color.highlights"] = ("Cor das Mechas", "Highlight Color", "メッシュの色"),
        ["char.color.eye_left"] = ("Cor dos Olhos (Esq.)", "Eye Color (Left)", "瞳の色（左）"),
        ["char.color.odd_eyes"] = ("Heterocromia (Olho Dir. diferente)", "Odd Eyes (Different Right Eye)", "オッドアイ（右目を別色にする）"),
        ["char.color.eye_right"] = ("Cor do Olho Dir.", "Right Eye Color", "瞳の色（右）"),
        ["char.lip.label"] = ("Lábios:", "Lips:", "唇の色:"),
        ["char.lip.none"] = ("Nenhum (Natural)", "None (Natural)", "なし（ナチュラル）"),
        ["char.lip.light"] = ("Claro (Suave)", "Light", "薄い"),
        ["char.lip.dark"] = ("Escuro (Intenso)", "Dark", "濃い"),
        ["char.lip.color"] = ("Cor dos Lábios", "Lip Color", "唇の色選択"),
        ["char.color.tattoo"] = ("Cor de Tatuagem / Características", "Tattoo / Feature Color", "刺青・装飾の色"),
        ["char.facepaint"] = ("Pintura Facial", "Face Paint", "フェイスペイント"),
        ["char.facepaint.flip"] = ("Inverter Pintura Facial (Espelhar)", "Flip Face Paint", "フェイスペイントを左右反転"),
        ["char.facepaint.light"] = ("Pintura Clara (Suave)", "Light Face Paint", "薄いフェイスペイント"),
        ["char.facepaint.dark"] = ("Pintura Escura (Intensa)", "Dark Face Paint", "濃いフェイスペイント"),
        ["char.facepaint.color"] = ("Cor da Pintura Facial", "Face Paint Color", "フェイスペイントの色"),

        // === ICON GRID & PALETTE ===
        ["grid.toggle.tip"] = ("Clique para abrir/fechar os previews", "Click to expand/collapse thumbnails", "サムネイル一覧を開閉"),
        ["grid.num.id_tip"] = ("Digite o ID interno do jogo (mesmo número usado no Glamourer)", "Enter internal game ID (same number used in Glamourer)", "ゲーム内部 ID を入力（Glamourer と同じ番号）"),
        ["grid.num.idx_tip"] = ("Digite o número do item para selecionar automaticamente", "Enter item number to select automatically", "番号を入力して選択"),
        ["grid.unlockable.tip"] = ("ID #{0} ★ Desbloqueável (Modern Aesthetics)", "ID #{0} ★ Unlockable (Modern Aesthetics)", "ID #{0} ★ ヘアカタログ追加"),

        // === EQUIPMENT SLOTS & GLAMOUR PANEL ===
        ["slot.head"] = ("Cabeça", "Head", "頭"),
        ["slot.body"] = ("Tronco", "Body", "胴"),
        ["slot.hands"] = ("Mãos", "Hands", "手"),
        ["slot.legs"] = ("Pernas", "Legs", "脚"),
        ["slot.feet"] = ("Pés", "Feet", "足"),
        ["slot.ears"] = ("Brincos", "Earrings", "耳飾り"),
        ["slot.neck"] = ("Colar", "Necklace", "首飾り"),
        ["slot.wrists"] = ("Braceletes", "Bracelets", "腕輪"),
        ["slot.ring_r"] = ("Anel Direito", "Right Ring", "指輪（右）"),
        ["slot.ring_l"] = ("Anel Esquerdo", "Left Ring", "指輪（左）"),
        ["slot.mainhand"] = ("Arma Principal", "Main Hand", "主道具／メイン武器"),
        ["slot.offhand"] = ("Mão Secundária / Escudo", "Off Hand / Shield", "副道具／盾"),
        ["slot.fashion"] = ("Acessório de Moda (Asas / Guarda-chuva)", "Fashion Accessory (Wings / Parasol)", "ファッションアクセサリー（翼・傘）"),

        ["glam.loading"] = ("Carregando catálogo de equipamentos...", "Loading equipment catalog...", "装備カタログを読み込み中..."),
        ["glam.summary"] = ("{0:N0} itens • {1} óculos (Facewear) • {2} tinturas", "{0:N0} items • {1} Facewear • {2} dyes", "装備 {0:N0} 点 • 眼鏡 {1} 点 • カララント {2} 色"),
        ["glam.reset_all"] = ("Limpar Tudo (Roupa Base)", "Clear All (Smallclothes)", "すべて外す（初期装備）"),
        ["glam.empty_head"] = ("Sem chapéu / elmo", "No headgear", "頭装備なし"),
        ["glam.empty_body"] = ("Roupa base (Smallclothes)", "Smallclothes", "初期下着（Smallclothes）"),
        ["glam.change"] = ("Trocar", "Change", "変更"),
        ["glam.remove.tip"] = ("Remover item", "Unequip item", "装備を外す"),
        ["glam.dye1"] = ("Tintura 1", "Dye 1", "染色 1"),
        ["glam.dye2"] = ("Tintura 2", "Dye 2", "染色 2"),
        ["glam.visor.none"] = ("Visor (/visor): Sem item equipado", "Visor (/visor): No headgear", "頭装備の操作 (/visor): 未装備"),
        ["glam.visor.unsupported"] = ("Visor (/visor): Não suportado", "Visor (/visor): Not supported", "頭装備の操作 (/visor): 非対応"),
        ["glam.visor.unsupported.tip"] = ("Esta peça de cabeça não possui opção de /visor no jogo.", "This headgear does not support /visor.", "この頭装備は /visor に対応していません。"),
        ["glam.visor.open"] = ("Visor (/visor): Aberto", "Visor (/visor): Open", "頭装備の操作 (/visor): 開く"),
        ["glam.visor.closed"] = ("Visor (/visor): Fechado", "Visor (/visor): Closed", "頭装備の操作 (/visor): 閉じる"),
        ["glam.visor.tip"] = ("Alternar Visor (/visor) — {0}", "Toggle Visor (/visor) — {0}", "/visor 切り替え — {0}"),
        ["glam.facewear.label"] = ("Óculos / Facewear (Dawntrail)", "Facewear / Glasses (Dawntrail)", "フェイスアクセサリー（眼鏡）"),
        ["glam.facewear.empty"] = ("Sem óculos (Facewear)", "No Facewear", "眼鏡なし"),
        ["glam.facewear.remove.tip"] = ("Remover óculos", "Remove Facewear", "眼鏡を外す"),
        ["glam.facewear.pick_title"] = ("Escolher Óculos / Facewear", "Select Facewear / Glasses", "フェイスアクセサリーを選択"),
        ["glam.facewear.not_found"] = ("Nenhum Facewear encontrado.", "No Facewear found.", "該当するフェイスアクセサリーがありません。"),
        ["glam.pick_title"] = ("Escolher {0}", "Select {0}", "{0}装備を選択"),
        ["glam.sets.btn"] = ("Sets / Armaduras Completas ({0:N0})", "Full Armor Sets ({0:N0})", "フル装備セット ({0:N0})"),
        ["glam.sets.title"] = ("Escolher Set / Armadura Completa", "Select Complete Armor Set", "フル装備セットを選択"),
        ["glam.sets.search.ph"] = ("Buscar set (ex: No.2 Type B, Abyssos, Valentione, Ironworks)...", "Search armor set (e.g. No.2 Type B, Abyssos, Valentione)...", "セット名で検索（例: No.2 Type B, Abyssos, Valentione）..."),
        ["glam.sets.not_found"] = ("Nenhum set compatível encontrado.", "No compatible armor sets found.", "該当する装備セットが見つかりません。"),
        ["glam.sets.pieces"] = ("{0} peças", "{0} pcs", "{0} 部位"),
        ["glam.search_item.ph"] = ("Digite o nome do item (ex: Dalmascan, 2B, Hempen)...", "Search item name (e.g. Dalmascan, 2B, Hempen)...", "装備名で検索（例: Dalmascan, 2B, Hempen）..."),
        ["glam.only_compat"] = ("Mostrar apenas itens compatíveis com Raça/Gênero", "Show only Race/Gender compatible items", "現在の種族・性別に装備可能なアイテムのみ表示"),
        ["glam.item_not_found"] = ("Nenhum item compatível encontrado.", "No compatible items found.", "該当する装備が見つかりません。"),
        ["glam.locked.tip"] = ("Bloqueado para esta raça/gênero ({0})", "Locked for current race/gender ({0})", "現在の種族・性別では装備不可（{0}）"),
        ["glam.dye_title"] = ("{0} — Tintura {1}", "{0} — Dye {1}", "{0} — 染色 {1}"),
        ["glam.search_dye.ph"] = ("Buscar tintura (ex: Jet Black, Pure White, Red)...", "Search dye (e.g. Jet Black, Pure White, Red)...", "カララントを検索（例: Jet Black, Pure White）..."),
        ["glam.no_dye"] = ("Sem Tintura", "No Dye", "染色なし"),
        ["glam.sub.armor"] = ("Armaduras", "Armor", "防具"),
        ["glam.sub.weapons"] = ("Armas", "Weapons", "武器"),
        ["glam.sub.accessories"] = ("Acessórios", "Accessories", "アクセ"),
        ["glam.weapon.empty_mh"] = ("Sem arma principal", "No Main Hand", "メイン武器なし"),
        ["glam.weapon.empty_oh"] = ("Sem mão secundária / escudo", "No Off Hand / Shield", "サブ武器・盾なし"),
        ["glam.weapon.sheathed"] = ("Embainhar armas (costas / cintura)", "Sheathe weapons (back / hip)", "納刀状態にする（背中／腰）"),
        ["glam.weapon.cat_all"] = ("Todas as Categorias ({0:N0})", "All Weapon Types ({0:N0})", "すべての武器種 ({0:N0})"),
        ["glam.weapon.search.ph"] = ("Buscar arma (ex: Excalibur, Katana, Bow, Shield)...", "Search weapon (e.g. Excalibur, Katana, Bow, Shield)...", "武器名で検索（例: Excalibur, Katana, Shield）..."),
        ["glam.weapon.not_found"] = ("Nenhuma arma compatível encontrada.", "No compatible weapons found.", "該当する武器が見つかりません。"),
        ["glam.weapon.dual_hint"] = ("Inclui par secundário", "Includes off-hand pair", "両手／サブモデル含む"),
        ["glam.acc.empty"] = ("Sem acessório equipado", "No accessory equipped", "未装備"),
        ["glam.acc.search.ph"] = ("Buscar acessório (ex: Ronkan, Menphina, Abyssos)...", "Search accessory (e.g. Ronkan, Menphina, Abyssos)...", "アクセサリ名で検索（例: Ronkan, Menphina）..."),
        ["glam.acc.not_found"] = ("Nenhum acessório compatível encontrado.", "No compatible accessories found.", "該当するアクセサリが見つかりません。"),
        ["glam.fashion.empty"] = ("Sem acessório de moda", "No Fashion Accessory", "ファッションアクセなし"),
        ["glam.fashion.pick_title"] = ("Escolher Acessório de Moda ({0})", "Select Fashion Accessory ({0})", "ファッションアクセサリーを選択 ({0})"),
        ["glam.fashion.search.ph"] = ("Buscar asas, guarda-chuva, mochila (ex: Angel Wings, Parasol)...", "Search wings, parasol, backpack (e.g. Angel Wings, Parasol)...", "翼・傘・バッグを検索（例: Angel Wings, Parasol）..."),
        ["glam.fashion.not_found"] = ("Nenhum acessório de moda encontrado.", "No Fashion Accessories found.", "該当するファッションアクセサリーがありません。"),

        // === ANIMATIONS & POSES TAB ===
        ["anim.loading"] = ("Carregando emotes e esqueleto...", "Loading emotes and skeleton...", "エモートとスケルトンを読み込み中..."),
        ["anim.summary"] = ("{0} emotes • {1} expressões faciais (.pap)", "{0} emotes • {1} facial expressions (.pap)", "エモート {0} 種 • 表情 {1} 種 (.pap)"),
        ["anim.sec.idle"] = ("Postura Padrão (Idle / /cpose)", "Default Posture (Idle / /cpose)", "待機姿勢（アイドル／ポーズを変える）"),
        ["anim.idle.mode_label"] = ("Base:", "Base:", "基本:"),
        ["anim.idle.mode_creator"] = ("Pose do Criador (A-Pose)", "Creator Rest Pose (A-Pose)", "キャラクリ基準ポーズ（Aポーズ）"),
        ["anim.idle.mode_ingame"] = ("Pose Padrão do Jogo (Idle)", "In-Game Default Idle", "ゲーム内待機ポーズ"),
        ["anim.idle.weapon_label"] = ("Arma:", "Weapon:", "武器:"),
        ["anim.idle.weapon_sheathed"] = ("Guardada", "Sheathed", "納刀"),
        ["anim.idle.weapon_drawn"] = ("Na Mão", "Drawn", "抜刀"),
        ["anim.idle.weapon_none_tip"] = ("Equipe uma arma (Roupas → Armas) para usar poses com arma na mão.", "Equip a weapon (Glamour → Weapons) to use drawn-weapon idle poses.", "武器を装備すると抜刀待機ポーズが使用できます。"),
        ["anim.idle.stance_label"] = ("Postura:", "Stance:", "姿勢:"),
        ["anim.idle.stand"] = ("Em Pé", "Stand", "立つ"),
        ["anim.idle.sit_chair"] = ("Sentar (Cadeira)", "Sit (Chair)", "座る（椅子）"),
        ["anim.idle.sit_ground"] = ("Sentar (Chão)", "Sit (Ground)", "座る（地面）"),
        ["anim.idle.lie"] = ("Deitar", "Lie Down", "寝る"),
        ["anim.idle.cpose_btn"] = ("Mudar Pose (/cpose) — {0}/{1}", "Change Pose (/cpose) — {0}/{1}", "ポーズを変える (/cpose) — {0}/{1}"),
        ["anim.sec.emotes"] = ("Emotes do Jogo (.pap)", "In-Game Emotes (.pap)", "ゲーム内エモート (.pap)"),
        ["anim.grp.label"] = ("Tipo:", "Type:", "種類:"),
        ["anim.grp.all"] = ("Todas as Categorias ({0})", "All Categories ({0})", "すべてのカテゴリ ({0})"),
        ["anim.grp.social"] = ("Sociais & Saudações", "Social & Greetings", "挨拶・交流"),
        ["anim.grp.reactions"] = ("Reações & Emoções", "Reactions & Emotions", "リアクション・感情"),
        ["anim.grp.dances"] = ("Danças", "Dances", "ダンス"),
        ["anim.grp.poses"] = ("Poses & Sentar", "Poses & Sitting", "ポーズ・座る"),
        ["anim.grp.combat"] = ("Combate & Vitória", "Combat & Victory", "戦闘・勝利"),
        ["anim.grp.combat_skills"] = ("Habilidades de Combate", "Combat Skills", "戦闘アクション"),
        ["anim.need_weapon"] = ("Equipe uma arma (Roupas → Armas) para usar habilidades de combate e poses de batalha/vitória.", "Equip a weapon (Glamour → Weapons) to unlock compatible combat skills and battle/victory poses.", "武器を装備すると対応する戦闘アクションや勝利ポーズが使用可能になります。"),
        ["anim.need_weapon_tip"] = ("Requer uma arma equipada (varia conforme a classe da arma)", "Requires an equipped weapon (varies by weapon class)", "武器の装備が必要です（ジョブによって変化）"),
        ["anim.grp.special"] = ("Atividades & Especiais", "Activities & Special", "アクティビティ・スペシャル"),
        ["anim.search.ph"] = ("Buscar emote, /comando ou skill (ex: Dance, /vpose, /devourtaco)...", "Search emote, /command, or skill (e.g. Dance, /vpose, /devourtaco)...", "エモート・/コマンド・戦闘技を検索（例: Dance, /vpose, /devourtaco）..."),
        ["anim.none_active"] = ("Nenhum emote ativo (Pose Base)", "No active emote (Rest Pose)", "エモート停止中（基本ポーズ）"),
        ["anim.pause"] = ("⏸ Pausar", "⏸ Pause", "⏸ 一時停止"),
        ["anim.play"] = ("▶ Play", "▶ Play", "▶ 再生"),
        ["anim.stop"] = ("⏹ Parar", "⏹ Stop", "⏹ 停止"),
        ["anim.loop"] = ("Loop", "Loop", "ループ"),
        ["anim.speed"] = ("Velocidade:", "Speed:", "再生速度:"),
        ["anim.sec.facial"] = ("Expressão Facial", "Facial Expression", "表情（フェイシャル）"),
        ["anim.expr.auto"] = ("Automática (segue o Emote)", "Automatic (Follow Emote)", "自動（エモート連動）"),
        ["anim.expr.neutral"] = ("Neutra (Sem expressão)", "Neutral (No expression)", "無表情（ニュートラル）"),
        ["anim.autoblink"] = ("Piscar olhos automaticamente", "Auto eye blink", "自動まばたき"),
        ["anim.sec.pose"] = ("Editor de Poses Manual (Ossos 3D)", "Manual Pose Editor (3D Bones)", "手動ポーズエディター（3D ボーン）"),
        ["anim.show_all_bones"] = ("Mostrar todos os ossos (100+)", "Show all bones (100+)", "すべてのボーンを表示（100+）"),
        ["anim.reset_bone"] = ("Zerar Osso", "Reset Bone", "ボーン初期化"),
        ["anim.reset_all"] = ("Resetar Toda Pose", "Reset Full Pose", "全ポーズ初期化"),
        ["anim.save_pose"] = ("Salvar Pose (.json)", "Save Pose (.json)", "ポーズ保存 (.json)"),
        ["anim.load_pose"] = ("Carregar Pose...", "Load Pose...", "ポーズ読込..."),
        ["anim.pose_tip"] = ("Dica: você pode pausar um emote e ajustar os ossos manualmente!", "Tip: pause any emote and tweak individual bones manually!", "ヒント：エモートを一時停止して手動でボーンを調整できます！"),
        ["anim.pose_saved"] = ("Salvo em: {0} (%AppData%\\XivCharViewer\\Poses)", "Saved: {0} (%AppData%\\XivCharViewer\\Poses)", "保存しました: {0} (%AppData%\\XivCharViewer\\Poses)"),
        ["anim.pose_loaded"] = ("Pose carregada: {0}", "Pose loaded: {0}", "ポーズを読み込みました: {0}"),
        ["anim.load_dialog"] = ("Carregar Pose (.json)", "Load Pose (.json)", "ポーズを読み込む (.json)"),

        // Curated bone names
        ["bone.j_kao"] = ("Cabeça (j_kao)", "Head (j_kao)", "頭 (j_kao)"),
        ["bone.j_kubi"] = ("Pescoço (j_kubi)", "Neck (j_kubi)", "首 (j_kubi)"),
        ["bone.j_f_ago"] = ("Mandíbula / Boca (j_f_ago)", "Jaw / Mouth (j_f_ago)", "顎／口 (j_f_ago)"),
        ["bone.j_f_eye_l"] = ("Olho Esq. (j_f_eye_l)", "Left Eye (j_f_eye_l)", "左目 (j_f_eye_l)"),
        ["bone.j_f_eye_r"] = ("Olho Dir. (j_f_eye_r)", "Right Eye (j_f_eye_r)", "右目 (j_f_eye_r)"),
        ["bone.j_sebo_c"] = ("Tórax / Peito (j_sebo_c)", "Chest / Upper Spine (j_sebo_c)", "胸／背骨上 (j_sebo_c)"),
        ["bone.j_sebo_b"] = ("Coluna Média (j_sebo_b)", "Mid Spine (j_sebo_b)", "背骨中 (j_sebo_b)"),
        ["bone.j_sebo_a"] = ("Cintura / Coluna Inf. (j_sebo_a)", "Waist / Lower Spine (j_sebo_a)", "腰／背骨下 (j_sebo_a)"),
        ["bone.j_kosi"] = ("Quadril / Pelve (j_kosi)", "Pelvis / Hips (j_kosi)", "骨盤／腰 (j_kosi)"),
        ["bone.n_hara"] = ("Corpo Inteiro / Raiz (n_hara)", "Full Body / Root (n_hara)", "全身／ルート (n_hara)"),
        ["bone.j_sako_l"] = ("Clavícula Esq. (j_sako_l)", "Left Clavicle (j_sako_l)", "左鎖骨 (j_sako_l)"),
        ["bone.j_ude_a_l"] = ("Braço Esq. (j_ude_a_l)", "Left Upper Arm (j_ude_a_l)", "左上腕 (j_ude_a_l)"),
        ["bone.j_ude_b_l"] = ("Antebraço Esq. (j_ude_b_l)", "Left Forearm (j_ude_b_l)", "左前腕 (j_ude_b_l)"),
        ["bone.j_te_l"] = ("Mão Esq. (j_te_l)", "Left Hand (j_te_l)", "左手 (j_te_l)"),
        ["bone.j_sako_r"] = ("Clavícula Dir. (j_sako_r)", "Right Clavicle (j_sako_r)", "右鎖骨 (j_sako_r)"),
        ["bone.j_ude_a_r"] = ("Braço Dir. (j_ude_a_r)", "Right Upper Arm (j_ude_a_r)", "右上腕 (j_ude_a_r)"),
        ["bone.j_ude_b_r"] = ("Antebraço Dir. (j_ude_b_r)", "Right Forearm (j_ude_b_r)", "右前腕 (j_ude_b_r)"),
        ["bone.j_te_r"] = ("Mão Dir. (j_te_r)", "Right Hand (j_te_r)", "右手 (j_te_r)"),
        ["bone.j_asi_a_l"] = ("Coxa Esq. (j_asi_a_l)", "Left Thigh (j_asi_a_l)", "左太もも (j_asi_a_l)"),
        ["bone.j_asi_b_l"] = ("Joelho Esq. (j_asi_b_l)", "Left Knee / Calf (j_asi_b_l)", "左膝／すね (j_asi_b_l)"),
        ["bone.j_asi_c_l"] = ("Tornozelo Esq. (j_asi_c_l)", "Left Ankle (j_asi_c_l)", "左足首 (j_asi_c_l)"),
        ["bone.j_asi_a_r"] = ("Coxa Dir. (j_asi_a_r)", "Right Thigh (j_asi_a_r)", "右太もも (j_asi_a_r)"),
        ["bone.j_asi_b_r"] = ("Joelho Dir. (j_asi_b_r)", "Right Knee / Calf (j_asi_b_r)", "右膝／すね (j_asi_b_r)"),
        ["bone.j_asi_c_r"] = ("Tornozelo Dir. (j_asi_c_r)", "Right Ankle (j_asi_c_r)", "右足首 (j_asi_c_r)"),
        ["bone.n_sippo_a"] = ("Cauda Base (n_sippo_a)", "Tail Base (n_sippo_a)", "尾・付け根 (n_sippo_a)"),
        ["bone.n_sippo_b"] = ("Cauda Meio 1 (n_sippo_b)", "Tail Mid 1 (n_sippo_b)", "尾・中1 (n_sippo_b)"),
        ["bone.n_sippo_c"] = ("Cauda Meio 2 (n_sippo_c)", "Tail Mid 2 (n_sippo_c)", "尾・中2 (n_sippo_c)"),
        ["bone.n_sippo_d"] = ("Cauda Ponta (n_sippo_d)", "Tail Tip (n_sippo_d)", "尾・先端 (n_sippo_d)"),
        ["bone.j_mimi_l"] = ("Orelha Esq. (j_mimi_l)", "Left Ear (j_mimi_l)", "左耳 (j_mimi_l)"),
        ["bone.j_mimi_r"] = ("Orelha Dir. (j_mimi_r)", "Right Ear (j_mimi_r)", "右耳 (j_mimi_r)"),

        // === PLUGINS TAB (GLAMOURER & PENUMBRA) ===
        ["plug.active"] = ("● Ativo", "● Active", "● 有効"),
        ["plug.inactive"] = ("○ Desativado", "○ Disabled", "○ 無効"),
        ["plug.glam.enable"] = ("Habilitar integração com Glamourer", "Enable Glamourer integration", "Glamourer 連携を有効化"),
        ["plug.glam.hint"] = ("Permite listar, carregar e salvar presets do Glamourer salvos no PC, além de importar/exportar strings Base64 (incluindo Facewear e /visor).",
                              "Browse, load, and save Glamourer PC presets, and import/export Glamourer Base64 design strings (including Facewear & /visor).",
                              "PC に保存された Glamourer プリセットの読込・保存や、Base64 文字列のインポート／エクスポート（眼鏡・/visor 対応）が行えます。"),
        ["plug.glam.apply_cust"] = ("Aplicar Aparência", "Apply Customize", "外見を適用"),
        ["plug.glam.apply_equip"] = ("Aplicar Roupas/Óculos", "Apply Gear/Facewear", "装備・眼鏡を適用"),
        ["plug.glam.b64_title"] = ("Importar / Exportar Design (Base64)", "Import / Export Design (Base64)", "デザイン読込／書き出し（Base64）"),
        ["plug.glam.b64_ph"] = ("Cole aqui a string Base64 (ou JSON) do Glamourer...", "Paste Glamourer Base64 (or JSON) string here...", "Glamourer の Base64（または JSON）を貼り付け..."),
        ["plug.glam.paste"] = ("Colar", "Paste", "貼付"),
        ["plug.glam.import_b64"] = ("Importar Base64", "Import Base64", "Base64 読込"),
        ["plug.glam.copy_b64"] = ("Copiar Base64", "Copy Base64", "Base64 コピー"),
        ["plug.glam.pc_title"] = ("Presets do Glamourer no PC", "Saved Glamourer Presets on PC", "PC 上の Glamourer プリセット"),
        ["plug.glam.folder"] = ("Pasta...", "Folder...", "フォルダ..."),
        ["plug.glam.save_ph"] = ("Nome para salvar novo preset...", "Name for new preset...", "新しいプリセット名..."),
        ["plug.glam.save_json"] = ("Salvar (.json)", "Save (.json)", "保存 (.json)"),
        ["plug.glam.filter_ph"] = ("Filtrar presets salvos do Glamourer...", "Filter saved Glamourer presets...", "Glamourer プリセットを検索..."),
        ["plug.glam.load"] = ("Carregar", "Load", "読込"),
        ["plug.glam.none"] = ("Nenhum preset .json do Glamourer encontrado nesta pasta.", "No Glamourer .json presets found in this folder.", "このフォルダに Glamourer の .json プリセットが見つかりません。"),
        ["plug.glam.no_match"] = ("Nenhum preset corresponde à busca.", "No presets match your search.", "検索条件に一致するプリセットがありません。"),
        ["plug.glam.copied"] = ("Design do Glamourer (Base64) copiado para a área de transferência!", "Glamourer Base64 design copied to clipboard!", "Glamourer Base64 デザインをクリップボードにコピーしました！"),
        ["plug.glam.invalid"] = ("String Base64/JSON do Glamourer inválida.", "Invalid Glamourer Base64/JSON string.", "無効な Glamourer Base64/JSON 文字列です。"),

        ["plug.pen.enable"] = ("Habilitar integração com Penumbra", "Enable Penumbra integration", "Penumbra 連携を有効化"),
        ["plug.pen.hint"] = ("Carrega mods locais do Penumbra (ou pacotes .pmp importados) em um VFS somente-leitura, sobrepondo .mdl, .mtrl, .tex e .sklb sem alterar o jogo.",
                             "Loads local Penumbra mods (or imported .pmp packages) in a read-only VFS overlay without modifying FFXIV or Penumbra.",
                             "ローカルの Penumbra Mod や .pmp を読み取り専用 VFS として適用します（ゲームや Penumbra のファイルは一切変更しません）。"),
        ["plug.pen.title"] = ("Mods do Penumbra (VFS)", "Penumbra Mods (VFS)", "Penumbra Mods (VFS)"),
        ["plug.pen.import_pmp"] = ("Importar .pmp...", "Import .pmp...", ".pmp インポート..."),
        ["plug.pen.disable_all"] = ("Desativar Todos", "Disable All", "すべて無効化"),
        ["plug.pen.prio_hint"] = ("Prioridade: mods no topo (#1) sobrescrevem os de baixo apenas nos arquivos em conflito. Clique em ⚙ para opções e itens afetados.",
                                  "Priority: top mods (#1) override lower ones only on conflicting files. Click ⚙ for options & affected items.",
                                  "優先度：上位（#1）の Mod が競合ファイルのみ下位を上書きします。⚙ からオプションと対象装備を確認できます。"),
        ["plug.pen.filter_ph"] = ("Filtrar mods instalados...", "Filter installed mods...", "インストール済み Mod を検索..."),
        ["plug.pen.none"] = ("Nenhum mod Penumbra encontrado. Selecione a pasta de mods ou clique em 'Importar .pmp...'.",
                             "No Penumbra mods found. Choose your mod folder or click 'Import .pmp...'.",
                             "Penumbra Mod が見つかりません。フォルダを選択するか「.pmp インポート...」を押してください。"),
        ["plug.pen.no_match"] = ("Nenhum mod corresponde à busca.", "No mods match your search.", "検索条件に一致する Mod がありません。"),
        ["plug.pen.affected_items"] = ("── Itens Afetados ──", "── Changed Items ──", "── 対象アイテム ──"),
        ["plug.pen.equip"] = ("Equipar", "Equip", "試着"),
        ["plug.pen.apply_hair"] = ("Aplicar", "Apply", "適用"),
        ["plug.pen.hair_item"] = ("Cabelo #{0} (h{0:D4})", "Hairstyle #{0} (h{0:D4})", "髪型 #{0} (h{0:D4})"),
        ["plug.pen.install_dir"] = ("Instalados em: {0}", "Installed in: {0}", "保存先: {0}"),
        ["plug.pen.open_dir"] = ("Abrir", "Open", "開く"),
        ["plug.pen.open_dir.tip"] = ("Abrir pasta onde os mods importados estão instalados", "Open folder where imported mods are installed", "インポートした Mod の保存先フォルダを開く"),
        ["plug.pen.uninstall.tip"] = ("Desinstalar mod (enviar arquivos para a Lixeira)", "Uninstall mod (move files to Recycle Bin)", "Mod をアンインストール（ごみ箱へ移動）"),
        ["plug.pen.uninstall.title"] = ("Desinstalar Mod (Lixeira)", "Uninstall Mod (Recycle Bin)", "Mod をアンインストール（ごみ箱へ移動）"),
        ["plug.pen.uninstall.body"] = ("Enviar a pasta do mod '{0}' para a Lixeira do Windows?\n\nCaminho: {1}", "Move mod folder '{0}' to the Windows Recycle Bin?\n\nPath: {1}", "Mod フォルダ「{0}」をごみ箱へ移動しますか？\n\nパス: {1}"),
        ["plug.pen.uninstalled"] = ("Mod enviado para a Lixeira: {0}", "Mod moved to Recycle Bin: {0}", "Mod をごみ箱へ移動しました: {0}"),
        ["plug.pen.uninstall_err"] = ("Não foi possível enviar para a Lixeira: {0}", "Could not move to Recycle Bin: {0}", "ごみ箱への移動に失敗しました: {0}"),
        ["plug.pen.hair_applied"] = ("Cabelo #{0} aplicado via Penumbra", "Hairstyle #{0} applied via Penumbra", "Penumbra 経由で髪型 #{0} を適用しました"),
        ["plug.pen.vanilla"] = ("0 mods ativos • Visual original (vanilla)", "0 active mods • Vanilla appearance", "有効な Mod なし • バニラ表示"),
        ["plug.pen.disabled"] = ("Integração Penumbra desativada • Visual original", "Penumbra integration disabled • Vanilla", "Penumbra 連携オフ • バニラ表示"),
        ["plug.pen.summary"] = ("{0} mod(s) ativo(s) • {1} arquivo(s){2}", "{0} active mod(s) • {1} file(s){2}", "有効 Mod {0} 件 • ファイル {1} 件{2}"),
        ["plug.pen.conflicts"] = ("⚡ Conflitos: vence {0}, sobrescrito {1} ({2})", "⚡ Conflicts: wins {0}, overridden {1} ({2})", "⚡ 競合: 優先 {0} 件・上書き {1} 件 ({2})"),

        // === PLUGINS TAB — BRIO POSES ===
        ["plug.brio.enable"] = ("Habilitar integração com Brio", "Enable Brio integration", "Brio 連携を有効化"),
        ["plug.brio.hint"] = ("Importa e exporta poses nos formatos Brio / Anamnesis (.pose) e CMTool (.cmp), compatíveis com o GPose do jogo.",
                              "Import and export Brio / Anamnesis (.pose) and legacy CMTool (.cmp) pose files compatible with in-game GPose.",
                              "ゲーム内 GPose と互換性のある Brio / Anamnesis (.pose) や CMTool (.cmp) のポーズを読み込み・書き出しできます。"),
        ["plug.brio.scope"] = ("Aplicar em:", "Apply to:", "適用範囲:"),
        ["plug.brio.scope.full"] = ("Pose Completa", "Full Pose", "全身ポーズ"),
        ["plug.brio.scope.body"] = ("Só Corpo", "Body Only", "体のみ"),
        ["plug.brio.scope.expr"] = ("Só Expressão", "Expression Only", "表情のみ"),
        ["plug.brio.comp.rot"] = ("Rotação", "Rotation", "回転"),
        ["plug.brio.comp.pos"] = ("Posição", "Position", "位置"),
        ["plug.brio.comp.scale"] = ("Escala", "Scale", "スケール"),
        ["plug.brio.import_file"] = ("Importar .pose...", "Import .pose...", ".pose 読込..."),
        ["plug.brio.export_file"] = ("Exportar .pose...", "Export .pose...", ".pose 書き出し..."),
        ["plug.brio.clear"] = ("Limpar Pose", "Clear Pose", "ポーズ解除"),
        ["plug.brio.pc_title"] = ("Poses do Brio no PC", "Saved Brio Poses on PC", "PC 上の Brio ポーズ"),
        ["plug.brio.filter_ph"] = ("Filtrar poses .pose / .cmp...", "Filter .pose / .cmp files...", ".pose / .cmp ファイルを検索..."),
        ["plug.brio.none"] = ("Nenhuma pose (.pose / .cmp) encontrada nesta pasta.", "No .pose / .cmp files found in this folder.", "このフォルダにポーズファイル（.pose / .cmp）が見つかりません。"),
        ["plug.brio.no_match"] = ("Nenhuma pose corresponde à busca.", "No poses match your search.", "検索条件に一致するポーズがありません。"),
        ["plug.brio.active_pose"] = ("Pose ativa: {0} ({1} ossos)", "Active pose: {0} ({1} bones)", "適用中のポーズ: {0}（{1} ボーン）"),
        ["plug.brio.no_active"] = ("Nenhuma pose Brio ativa.", "No active Brio pose.", "適用中の Brio ポーズなし。"),
        ["plug.brio.loaded"] = ("Pose Brio carregada: {0} ({1} ossos)", "Brio pose loaded: {0} ({1} bones)", "Brio ポーズを読み込みました: {0}（{1} ボーン）"),
        ["plug.brio.saved"] = ("Pose Brio exportada ({0} ossos): {1}", "Brio pose exported ({0} bones): {1}", "Brio ポーズを書き出しました（{0} ボーン）: {1}"),
        ["plug.brio.cleared"] = ("Pose Brio removida.", "Brio pose cleared.", "Brio ポーズを解除しました。"),
        ["plug.brio.err"] = ("Erro ao ler/salvar pose Brio: {0}", "Failed to load/save Brio pose: {0}", "Brio ポーズの読込／保存エラー: {0}"),

        // === PLUGINS TAB — CUSTOMIZE+ ===
        ["plug.cp.enable"] = ("Habilitar integração com Customize+", "Enable Customize+ integration", "Customize+ 連携を有効化"),
        ["plug.cp.hint"] = ("Personaliza escala, posição e rotação de qualquer osso do corpo/rosto além dos limites do jogo, com suporte a perfis, templates e strings Base64 do Customize+.",
                            "Customize scale, position, and rotation of any body/face bone beyond in-game limits, with full Customize+ profile, template, and Base64 support.",
                            "ゲームの制限を超えて体や顔のボーンのスケール・位置・回転を自由に調整でき、Customize+ のプロファイル・テンプレート・Base64 文字列に対応します。"),
        ["plug.cp.summary"] = ("{0} osso(s) modificado(s) no Customize+", "{0} modified bone(s) in Customize+", "Customize+ で {0} 個のボーンを編集済み"),
        ["plug.cp.none_edited"] = ("Nenhuma modificação Customize+ ativa.", "No active Customize+ edits.", "有効な Customize+ 編集なし。"),
        ["plug.cp.reset_all"] = ("Resetar Tudo", "Reset All", "すべてリセット"),
        ["plug.cp.b64_title"] = ("Importar / Exportar (Base64)", "Import / Export (Base64)", "インポート／エクスポート（Base64）"),
        ["plug.cp.b64_ph"] = ("Cole aqui a string Base64 (ou JSON) do Customize+...", "Paste Customize+ Base64 (or JSON) string here...", "Customize+ の Base64（または JSON）を貼り付け..."),
        ["plug.cp.copied"] = ("Template Customize+ (Base64) copiado para a área de transferência!", "Customize+ Base64 template copied to clipboard!", "Customize+ テンプレート（Base64）をクリップボードにコピーしました！"),
        ["plug.cp.invalid"] = ("String Base64/JSON do Customize+ inválida: {0}", "Invalid Customize+ Base64/JSON string: {0}", "無効な Customize+ Base64/JSON 文字列です: {0}"),
        ["plug.cp.editor_title"] = ("Editor de Corpo & Ossos (Customize+)", "Body & Bone Editor (Customize+)", "体型・ボーンエディター（Customize+）"),
        ["plug.cp.bone"] = ("Osso:", "Bone:", "ボーン:"),
        ["plug.cp.show_all"] = ("Todos os ossos (100+)", "All bones (100+)", "すべてのボーン（100+）"),
        ["plug.cp.scale"] = ("Escala", "Scale", "スケール"),
        ["plug.cp.link_xyz"] = ("Proporcional (XYZ)", "Uniform (XYZ)", "均等 (XYZ)"),
        ["plug.cp.pos"] = ("Posição", "Position", "位置"),
        ["plug.cp.rot"] = ("Rotação (°)", "Rotation (°)", "回転 (°)"),
        ["plug.cp.prop_scale"] = ("Prop. Escala", "Prop. Scale", "子へスケール継承"),
        ["plug.cp.prop_pos"] = ("Prop. Posição", "Prop. Pos", "子へ位置継承"),
        ["plug.cp.prop_rot"] = ("Prop. Rotação", "Prop. Rot", "子へ回転継承"),
        ["plug.cp.mirror"] = ("Espelhar L⇄R", "Mirror L⇄R", "左右反転コピー"),
        ["plug.cp.reset_bone"] = ("Zerar Osso", "Reset Bone", "ボーン初期化"),
        ["plug.cp.pc_title"] = ("Perfis & Templates no PC", "Saved Profiles & Templates on PC", "PC 上のプロファイル＆テンプレート"),
        ["plug.cp.save_ph"] = ("Nome do template para salvar...", "Template name to save...", "保存するテンプレート名..."),
        ["plug.cp.filter_ph"] = ("Filtrar perfis e templates...", "Filter profiles & templates...", "プロファイル・テンプレートを検索..."),
        ["plug.cp.none"] = ("Nenhum perfil ou template do Customize+ encontrado nesta pasta.", "No Customize+ profiles or templates found in this folder.", "このフォルダに Customize+ のプロファイルやテンプレートが見つかりません。"),
        ["plug.cp.no_match"] = ("Nenhum item corresponde à busca.", "No items match your search.", "検索条件に一致する項目がありません。"),
        ["plug.cp.loaded"] = ("Customize+ aplicado: {0} ({1} ossos)", "Customize+ applied: {0} ({1} bones)", "Customize+ を適用しました: {0}（{1} ボーン）"),
        ["plug.cp.saved"] = ("Template Customize+ salvo: {0} ({1} ossos)", "Customize+ template saved: {0} ({1} bones)", "Customize+ テンプレートを保存しました: {0}（{1} ボーン）"),
        ["plug.cp.mirrored"] = ("Osso espelhado: {0} → {1}", "Mirrored bone: {0} → {1}", "ボーンを左右反転コピーしました: {0} → {1}"),
        ["plug.cp.no_mirror"] = ("Este osso não possui par esquerdo/direito (_l / _r).", "This bone has no left/right twin (_l / _r).", "このボーンには左右対（_l / _r）がありません。"),
        ["plug.cp.tag_profile"] = ("Perfil", "Profile", "プロファイル"),
        ["plug.cp.tag_template"] = ("Template", "Template", "テンプレート"),

        // === PHOTO CAPTURE & CROP MODAL ===
        ["photo.title"] = ("CAPTURAR FOTO (PNG SEM HUD)", "CAPTURE PHOTO (HUD-FREE PNG)", "スクリーンショット撮影（HUD なし PNG）"),
        ["photo.transparent"] = ("Fundo transparente (só personagem)", "Transparent background (character only)", "透過背景（キャラクターのみ）"),
        ["photo.hires"] = ("Alta qualidade (2× resolução do canvas)", "High quality (2× canvas resolution)", "高画質（キャンバス 2× 解像度）"),
        ["photo.preview_crop"] = ("Prévia & Recorte...", "Preview & Crop...", "プレビュー＆切抜..."),
        ["photo.export_png"] = ("Exportar PNG...", "Export PNG...", "PNG 書き出し..."),
        ["photo.quick_save"] = ("Salvar Rápido", "Quick Save", "クイック保存"),
        ["photo.open_folder"] = ("Abrir Pasta de Fotos", "Open Photos Folder", "写真フォルダを開く"),
        ["photo.save_dialog"] = ("Salvar Foto da Personagem (PNG)", "Save Character Photo (PNG)", "キャラクター画像を保存 (PNG)"),
        ["photo.out_transparent"] = ("Saída: até {0}×{1} px (Auto-Crop transparente)", "Output: up to {0}×{1} px (Transparent Auto-Crop)", "出力: 最大 {0}×{1} px（透過自動トリミング）"),
        ["photo.out_bg"] = ("Saída: {0}×{1} px (com prévia de recorte)", "Output: {0}×{1} px (with crop preview)", "出力: {0}×{1} px（切り抜きプレビュー付）"),
        ["photo.preview_crop.tip"] = ("Renderiza com skybox e abre a prévia para escolher o canvas antes de exportar", "Renders with skybox and opens preview to crop canvas before saving", "背景付きで撮影し、切り抜きプレビューを開きます"),
        ["photo.export_png.tip"] = ("Renderiza só a personagem com recorte automático e escolhe onde salvar", "Renders character only with auto-crop and picks where to save", "キャラのみ透過自動トリミングで保存先を選択します"),
        ["photo.quick_save.tip"] = ("Salva direto na pasta Imagens\\XivCharViewer com recorte automático (F12 / Xbox View)", "Saves directly to Pictures\\XivCharViewer with auto-crop (F12 / Xbox View)", "ピクチャ\\XivCharViewer に自動トリミングで即保存（F12 / Xbox View）"),
        ["photo.open_folder.tip"] = ("Abrir pasta Imagens\\XivCharViewer no Windows Explorer", "Open Pictures\\XivCharViewer in File Explorer", "ピクチャ\\XivCharViewer フォルダを開く"),
        ["photo.saved"] = ("📸 Foto salva ({0}×{1}, {2}): {3}", "📸 Photo saved ({0}×{1}, {2}): {3}", "📸 写真を保存しました ({0}×{1}, {2}): {3}"),
        ["photo.bg_transparent"] = ("transparente recortado", "cropped transparent", "透過トリミング"),
        ["photo.bg_skybox"] = ("com skybox", "with skybox", "背景あり"),
        ["photo.save_error"] = ("Erro ao salvar PNG ({0}): {1}", "Failed to save PNG ({0}): {1}", "PNG 保存エラー ({0}): {1}"),

        ["status.char_stats"] = ("{0} partes • {1} malhas • {2} ossos • Alt: {3:F2}m ({4:N0} tri)", "{0} parts • {1} meshes • {2} bones • H: {3:F2}m ({4:N0} tri)", "{0} パーツ • {1} メッシュ • {2} ボーン • 身長: {3:F2}m ({4:N0} tri)"),
        ["status.glam_loaded"] = ("Design Glamourer carregado: {0} ({1})", "Glamourer design loaded: {0} ({1})", "Glamourer デザイン読込: {0} ({1})"),
        ["status.pen_equip"] = ("Equipado via Penumbra: {0} ({1})", "Equipped via Penumbra: {0} ({1})", "Penumbra 経由で装備: {0} ({1})"),
        ["status.pen_incompat"] = ("'{0}' não é compatível com a raça/gênero atual ({1}).", "'{0}' is not compatible with current race/gender ({1}).", "「{0}」は現在の種族・性別では装備できません（{1}）。"),

        ["crop.title"] = ("PRÉVIA & RECORTE DO CANVAS (COM FUNDO)", "CANVAS PREVIEW & CROP (WITH BACKGROUND)", "キャンバスプレビュー＆切り抜き（背景あり）"),
        ["crop.ratio"] = ("Proporção:", "Aspect Ratio:", "比率:"),
        ["crop.original"] = ("Original", "Original", "元の比率"),
        ["crop.free"] = ("Livre", "Free", "自由"),
        ["crop.cancel"] = ("Cancelar", "Cancel", "キャンセル"),
        ["crop.hint"] = ("Arraste o quadro ou os cantos dourados para ajustar o enquadramento.", "Drag the frame or gold corners to adjust framing.", "枠や金色の角をドラッグして構図を調整してください。"),
        ["crop.info"] = ("Recorte final: {0} × {1} px  (Original: {2} × {3}) — arraste o quadro ou os cantos",
                         "Final crop: {0} × {1} px  (Original: {2} × {3}) — drag frame or corners",
                         "出力サイズ: {0} × {1} px（元画像: {2} × {3}）— 枠または角をドラッグ"),
    };
}
