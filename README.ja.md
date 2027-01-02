<p align="center">
  <a href="README.md">English</a> &nbsp;|&nbsp;
  <a href="README.pt-BR.md">Português (Brasil)</a> &nbsp;|&nbsp;
  <strong>日本語</strong>
</p>

# XivCharViewer

![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)
![Godot 4.7 .NET](https://img.shields.io/badge/Godot-4.7%20(.NET%20%2F%20Forward%2B)-478CBF?logo=godotengine&logoColor=white)
![Lumina](https://img.shields.io/badge/Lumina-8.x%20(Read--Only)-C8A86B)
![AI Assisted](https://img.shields.io/badge/AI%E5%8D%94%E5%8A%9B%E9%96%8B%E7%99%BA-Google%20Antigravity-58B4FF)
![License: GPL v3](https://img.shields.io/badge/License-GPLv3-blue.svg)

**C# (.NET 10) + Godot 4.7 (.NET / Forward+) + Lumina** で開発された、*ファイナルファンタジーXIV*（**黄金のレガシー / Dawntrail 7.x** 対応）向けのデスクトップ 3D キャラクタークリエイター・プリセット読み込み・ミラプリ試着・エモート／ポーズ編集・フォトスタジオアプリです。ローカルにインストールされたゲームデータを **完全な読み取り専用（Read-Only）** で読み込みます。

> **AI 開発に関する透明性について**
>
> 本アプリケーションはリポジトリ作成者の企画のもと、**AI（Google Antigravity / Gemini）との協働によって開発されました**。アーキテクチャ設計、C# バイナリデコーダー、Godot PBR シェーダー、UI、および検証テストの構築・改善に AI を活用しています。

> **法的注意および読み取り専用モードについて**
>
> 本リポジトリには、株式会社スクウェア・エニックスの著作物である 3D モデル・テクスチャ・アニメーション・データ類は **一切含まれていません**。ユーザーが所有・インストールしているローカルの *FFXIV* の `.sqpack` ファイルやキャラクター保存データ（`.dat`）を読み取るのみで、ゲームフォルダへの書き込みや改変は一切行いません。ユーザーが保存したポーズ（`%AppData%\XivCharViewer\Poses`）、インポートした `.pmp` Mod（`%AppData%\XivCharViewer\Mods`）、Customize+ テンプレート（`%AppData%\XivCharViewer\CustomizePlus\templates`）、GPose スタジオプリセット（`%AppData%\XivCharViewer\StudioPresets`）、ワードローブ保存ルック（`%AppData%\XivCharViewer\Wardrobe`）、設定（`%AppData%\XivCharViewer\settings.json`）、スクリーンショット（`ピクチャ\XivCharViewer`）はユーザーフォルダのみに保存されます。

---

## 主な機能

### キャラクタークリエイター（Dawntrail 7.x 対応）
- **ゲームフォルダ自動検出:** Steam 版・Windows 通常版の FFXIV インストール先を自動検出し、手動選択にも対応。
- **全 16 部族 × 男女対応:** Dawntrail 形式モデル（`0x01000006`、4/8 ボーン・スキニング）のネイティブデコーダーと `human.pbd` による種族別プロポーション変形に対応。
- **体格・顔のフルカスタマイズ:**
  - **身長**、**胸囲**、**尾／耳の長さ**のリアルタイムスライダー。
  - **6 種類の顔パーツ変形（Shape Keys）:** 輪郭、目、瞳の大きさ、眉、鼻、口。
  - **7 種類のほくろや傷など（`atr_fv_a..g`）** をゲーム内公式アイコンで切り替え可能。
  - **オッドアイ（左右別の瞳色）**、**唇の色**（薄い／濃い）、**フェイスペイント・装飾色**、**BC4 フェイスペイント**（30 種類、左右反転・薄い／濃いパレット対応）。
- **公式サムネイル選択 UI:** ゲーム内アイコン（`CharaMakeType` / `CharaMakeCustomize`）を用いた顔・髪型（番号入力、*Glamourer* 互換の内部髪型 ID、*ヘアカタログ* フィルタ対応）・尾／耳のビジュアル選択。
- **公式カラーパレット:** `chara/xls/charamake/human.cmp` から直接読み込み（肌・髪・メッシュ・瞳・装飾 192 色、唇・フェイスペイント 薄い／濃い各 96 色）。

### 公式キャラクター保存データ（`.dat`）インポート＆エクスポート
- `ドキュメント\My Games\FINAL FANTASY XIV - A Realm Reborn`（OneDrive 同期フォルダや日本語版 Windows パスを含む）内の `FFXIV_CHARA_*.dat` を自動検出。
- 任意の `.dat` ファイルの読み込みに加え、**現在のキャラクターを公式 212 バイト形式の `FFXIV_CHARA_XX.dat` として書き出し**て FFXIV ゲーム内キャラクリで読み込むこともできます。

### ミラプリ・武器・アクセサリ・ファッションアクセサリー＆染色
- **頭・胴・手・脚・足**、**2,100 種以上のフル装備セット**（ロール別・ワンクリック一括装備）、**アクセサリ**（耳飾り・首飾り・腕輪・左右指輪）、**武器＆盾**（主道具・副道具・双剣／サブモデル含む）、**ファッションアクセサリー**（翼・傘・バッグ等）、および **黄金のレガシー 7.0+ フェイスアクセサリー／眼鏡（730 種以上）** に対応（種族・性別制限 `EquipRaceCategory` 自動フィルタ対応）。
- **抜刀／納刀・武器スケルトン・発光 AVFX:** 種族別 `.atch` による正確な納刀配置と滑らかな FK 抜刀／納刀アニメーション、武器固有アニメーション（`weapon.pap`：魔導書・弓・天球儀・大鎌・賢具・絵筆など）、および抜刀時のみ光るレリック／蛮神武器の `.avfx` オーラに対応。
- **公式カララント 125 色（`Stain`）** および **2 チャンネル染色（`Dye 1` / `Dye 2`）** に完全対応。
- 従来形式（`characterlegacy.shpk`）、Dawntrail 形式（`character.shpk` の 64 バイト ColorSet・ネイティブ `Roughness` / `Metalness`）、透け素材（`characterstockings.shpk`）に対応し、`.mtrl` の `HideBackfaces` に基づく片面／両面カリングでマントやコート裏地の Z ファイティングを防止。
- **装備の重なり補正・種族バリエーション・`/visor` 対応:** `equipmentparameter.eqp`（64 ビット完全対応：フルフェイス兜内の顔・眼鏡非表示 `HeadShowHead`、帽子下の髪 `atr_kam`＋`shp_hib`、ミコッテ／エレゼン／アウラ／ヴィエラの耳・角、尻尾穴 `atr_tls`/`atr_tlh`）、`.imc` バリアントマスク、および `gimmickparameter.gmp`＋`extra_met.est` による頭装備 **`/visor`** 開閉・発光切替に対応。

### エモート・戦闘アクション・VFX・小道具＆待機ポーズ（`/cpose`）
- 純 C# 実装の **Havok Tagfile v3 / v5** リーダー（`.sklb` / `.pap`）により、体ボーン（`b0001`）と種族別顔ボーン（`fXXXX`、計約 184 ボーン）を統合し、Mod 用カスタムスケルトンにも対応。
- **260 種類以上の公式エモート**（6 折りたたみカテゴリ・`/vpose` や `/devourtaco` などの **`/` コマンド検索**対応・`*_start` → `*_loop` の 2 段階再生対応）に加え、**装備武器に応じた 611 種の戦闘アクション**（専用カテゴリに分離）、種族別リターゲティング、自然な尾の待機カーブに対応。
- **エモート小道具＆`.avfx`/`.atex` VFX:** TMB `C198` による 53 種以上のエモート小道具（タコス・ピザ・花束・ジョッキ・紅茶・読書など、手のアニメーション追従＆種族 `.atch` スケール対応）および `.atex` テクスチャ・3D `Modl`・ボーン連動発光オーブ（*Divine Arm / Disk / Tiara*）を描画。
- **ゲーム内待機ポーズ＆`/cpose`:** **キャラクリ基準ポーズ（A ポーズ）** と **ゲーム内待機ポーズ**（抜刀時のジョブ別待機＋`/cpose`、納刀時の **立つ／椅子に座る／地面に座る／寝る**＋全 `/cpose`）を切替可能。ポーズ間を滑らかにクロスフェードし、表情も連動します。
- **座る／寝る姿勢向けスタジオ家具プロップ:** 7 種のプロシージャル PBR 家具（*スタジオ・スツール*、*クラシックベンチ*、*ベルベット肘掛け椅子*、*フォトキューブ*、*スタジオ・デイベッド*、*エオルゼア風ベッド*、*フロアクッション*）を内蔵。**椅子に座る／地面に座る／寝る** 姿勢に連動して自動表示され、アニメーション終了後の最終位置に最初から固定配置されるため遷移中のズレや貫通がなく、高さ・奥行き・布地カラー 6 色・透過撮影への含有切替に対応。
- **タイムライン連動フェイシャル（`C010`）:** エモート中の複数表情キューを滑らかに補間再生し、**29 種類の表情**個別選択や自動まばたき（`cfxb_blink1`）にも対応。
- **高機能・手動ボーンポーズエディター（3D ギズモ・Undo/Redo・左右反転）:** スライダーに加え、ビューポート上の関節をクリックして X/Y/Z 回転リングをドラッグできる **3D ボーンギズモ**（撮影・書き出し時は自動非表示）、**50 段階の元に戻す／やり直す（`Ctrl+Z` / `Ctrl+Y`）**、**単一ボーン＆全身ポーズのワンクリック左右反転（Mirror L⇄R）**、JSON 保存／読み込みに対応。

### ルック・ワードローブ（上部バー `ワードローブ` モーダル）
- キャラクターの完全なスナップショット（**外見＋装備・武器・眼鏡＋ポーズ・家具＋GPose スタジオ設定**）をスタジオ自動撮影サムネイル付きで `%AppData%\XivCharViewer\Wardrobe` に保存。
- サムネイル一覧から検索・上書き更新・複製・削除ができ、**読み込み範囲チェックボックス**（外見／装備／ポーズ／スタジオ）で必要なレイヤーだけを選択して呼び出せます。

### PBR レンダリング・10 種のスカイボックス・*Aether & Gold* UI
- **Godot Forward+ 専用シェーダー:**
  - *Pre-Integrated Skin SSS* と首元の継ぎ目補正を備えた肌シェーダー。
  - `.mtrl` の `HideBackfaces` フラグに応じた片面／両面自動切り替えとベイク済み *Vertex AO* を備えた髪シェーダー。
  - なめらかな半透明アルファ（`blend_mix`）の眉・まつ毛シェーダー、および瞳・タトゥー専用シェーダー。
- **継ぎ目のない 10 種類のプロシージャル背景（スカイボックス）**（床・3 点照明が自動同期＋グリッド表示切替）:
  1. ライトスタジオ
  2. ダークスタジオ
  3. エーテル空間（FFXIV キャラクリ風）
  4. 夕焼け（コスタ・デル・ソル風）
  5. 月夜（イシュガルド風）
  6. パステル空（エルピス風）
  7. 漆黒（スポットライト）
  8. ウォームスタジオ（クリーム）
  9. クロマキー（グリーン）
  10. クロマキー（ホワイト）
- ***Aether & Gold* テーマ・3 言語 UI・マルチ入力対応:** ダークネイビーとシャンパンゴールドを基調とした UI、ボーダーレス全画面、全身／顔アップのワンクリックカメラ切替、**日本語 / English / Português (Brasil)** のリアルタイム切替、**マルチタッチ**操作、さらにマウス＆キーボードと自動切替される **Xbox Series コントローラー**（ベクターボタンアイコン表示）に完全対応。

### Plugins タブ（Glamourer・Penumbra・Brio・Customize+ オプション連携）
- **Glamourer 連携（折りたたみカード・ON/OFF トグル）:** PC に保存された Glamourer の `.json` デザインを自動検出して読み込み／保存でき、**Glamourer Base64 共有文字列のインポート／エクスポート**（キャラクリ・装備・2 チャンネル染色・フェイスアクセサリー・`/visor` 対応）も可能です。
- **Penumbra Mod 連携（折りたたみカード・ON/OFF トグル・読み取り専用 VFS）:** ローカルの Penumbra Mod フォルダを読み込み、**`.pmp`** パッケージを `%AppData%\XivCharViewer\Mods` に展開して反映します（保存先パス表示・フォルダを開くボタン・ゴミ箱への安全なアンインストール対応。ゲーム本体や Penumbra フォルダは変更しません）。
  - Penumbra **FileVersion 3 / 4**（`meta.json`、`default_mod.json`、`group_*.json`）、ページ表示（`PageNames`）、全 4 種のオプショングループ（**`Single`**、**`Multi`**、**`Imc`** トグル、**`Combining`**）に対応。
  - 優先度スタッキング（上位 Mod が競合ファイルのみ上書き・`⚡` 競合表示）、メタ操作（**`Atr`**、**`Shp`**、**`Eqdp`**、**`Eqp`**、**`Imc`**、**`Est`**、**`Gmp`**）、GPU ネイティブ **BC7/BC5** テクスチャ描画（TexTools 連続ミップマップ補正対応）、`.mtrl` Sampler CRC32 解決、Havok v5 カスタムスケルトン、および対象装備・髪型のワンクリック **装備／適用** に対応。
- **Brio ポーズ連携（折りたたみカード・ON/OFF トグル）:** PC の Brio / Anamnesis ポーズフォルダを自動検出し、**`.pose` (v1〜v3)** および **CMTool (`.cmp`)** をモデル空間で読み込み可能（全身／体のみ／表情のみ、回転・位置・スケール選択対応）。現在のポーズを GPose 互換の **Brio v3 `.pose`** として書き出せます。
- **Customize+ 連携＆リアルタイム体型エディター（折りたたみカード・ON/OFF トグル）:** PC の Customize+ **プロファイル**（有効テンプレート統合）および **テンプレート（`.json` v4〜v7）**、**Base64 GZip v7** クリップボード入出力に対応。アプリ内で全ボーンのスケール・位置・回転・子への継承・左右反転コピーをリアルタイム編集し `.json` 保存できます。

### GPose Pro スタジオ＆フォト撮影（スクリーンショット＆切り抜き）
- **専用 `スタジオ` タブ（`5` キー）＆ プリセット保存（`.json`）:**
  - **GPose カメラ目線（カメラ中央・マウス追従）:** **瞳のみ** または **瞳＋頭** でカメラ中央またはマウスカーソルを滑らかに追従。上部バーのクイック切替と **`F` キー** での視線固定／解除に対応。
  - **カメラレンズ＆被写界深度（DoF / ボケ）:** 画角 **FOV**（`15°〜70°`、ポートレート／標準／広角プリセット）、**傾き（ロール）**（`-45°〜+45°`）、オートフォーカス連動の **DoF** に対応。
  - **3 灯カスタム GPose ライト:** ポイントライト／平行光源を独立制御（RGB＋色温度スウォッチ、**カメラ位置に配置**、環境光倍率、撮影時自動非表示の 3D マーカー、6 種のライティングプリセット）。
  - **カラーフィルター・ブルーム＆ビネット:** **8 種のフィルター**（ナチュラル、シネマティック、ウォーム、イシュガルド寒色、エルピスパステル、ビビッド、ノワール白黒、セピア）、露出／明度／コントラスト／彩度、**ブルーム**、**ビネット** に対応。
  - **カスタム背景画像:** 任意のローカル **PNG / JPG / WebP** を背景に設定可能（Cover / Contain、背景ぼかし、明るさ、床表示切替）。
- **HUD なし** のクリーンな 3D 撮影を **1×** または **2× スーパーサンプリング高解像度** で実行可能（撮影ボタンまたは `F12`）。
- **透過背景（キャラクターのみ）:** アルファチャンネルを解析する **自動トリミング（Auto-Crop）** により、キャラクター周囲の余白を自動で切り落として安全マージン付きの PNG を保存。
- **背景あり（スカイボックス込み）:** 保存前にインタラクティブな **プレビュー＆キャンバス切り抜きモーダル** を表示:
  - 比率プリセット: `Original`、`自由`、`16:9`、`9:16`、`4:5`、`3:4`、`1:1`。
  - 三分割法ガイド、枠のドラッグ移動、枠外クリックで中央合わせ、4 隅ハンドルでのリサイズ対応。
  - 最終出力解像度（ピクセル）をリアルタイム表示し、**クイック保存** または **PNG 書き出し...** を選択可能。

### 書き出しタブ — コミュニティ書き出し（`6` キー）
- **ミラプリカード（*Eorzea Collection* 風）:** 高精細 **横長 (`1920×1080`)** / **縦長 (`1080×1350`)** の PNG カードを 3 テーマ（エーテル＆ゴールド／パーチメント／ミニマル）で生成。2× キャラ画像に加え、**装備可能レベル・対応ジョブ**、公式アイテムアイコン、`/visor` 表示、**2 チャンネル染色**、プレビュー、ワンクリック **Discord / Markdown リストコピー** に対応。
- **絵師向け三面図・資料シート（Turnaround Sheet `2560×1440` PNG）:** **正面 (`0°`)・側面 (`±90°`)・背面 (`180°`)・顔アップ** の 4 視点を同一スケールで自動撮影し、プロポーション補助線、スポイト向けニュートラル／透過背景、**公式カラーパレット（`#HEX`）** を自動合成。
- **360° ターンテーブル＆エモート録画（GIF / PNG / WebM・MP4）:** 外部ソフト不要の **純 C# GIF89a + LZW + 255 色 Median-Cut エンコーダー** を内蔵（無限ループ・**透過背景＋全フレーム統一トリミング**対応）。無劣化 **連番 PNG** および `ffmpeg` 自動検出による **WebM（透過 VP9）/ MP4** 出力にも対応。

---

## 使用しているオープンソースソフトウェアと謝辞

本アプリは以下のオープンソース技術（それぞれの MIT ライセンスの下で提供）を活用しています:

| プロジェクト | XivCharViewer での用途 | ライセンス | リンク |
| --- | --- | --- | --- |
| **Godot Engine 4.7 (.NET)** | 3D Forward+ エンジン、GDShader 描画、撮影ビューポートおよび UI | MIT | https://godotengine.org |
| **Lumina & Lumina.Excel** | `.sqpack`、Excel（`Exd`）テーブルおよびアセットの読み取り専用アクセス | MIT | https://github.com/NotAdam/Lumina |
| **.NET 10 SDK / C#** | ランタイム、エンジン非依存のコアライブラリおよびテストスイート | MIT | https://github.com/dotnet/runtime |

### 参考にした FFXIV オープンソースプラグイン＆コミュニティへの謝辞
ゲーム本体を改変せずに読み取り専用の C# デコーダーおよび各プラグイン連携を実装できたのは、以下の FFXIV オープンソースプロジェクトの公開ソースコード・仕様研究のおかげです:

| コミュニティプロジェクト | 参照した仕様・互換機能 | リポジトリ |
| --- | --- | --- |
| **Penumbra & Penumbra.GameData** | `.pmp` v3/v4 構造、VFS 優先度スタッキング、オプショングループ（`Single`/`Multi`/`Imc`/`Combining`）、`Eqp`/`Eqdp`/`Imc`/`Est`/`Gmp`/`Atr`/`Shp` メタ操作 | https://github.com/xivdev/Penumbra |
| **Glamourer** | 保存 `.json` デザイン、Base64 v6 共有文字列、内部髪型 ID、フェイスアクセサリー、`/visor` | https://github.com/Ottermandias/Glamourer |
| **Brio** | `.pose` (v1〜v3) および旧 `.cmp` ポーズ形式、モデル空間変換、Anamnesis ボーン名マッピング | https://github.com/Etheirys/Brio |
| **Customize+** | プロファイル＆テンプレート（`.json` v4〜v7）、GZip+Base64 v7 クリップボード形式、モデル空間スケール＆子ボーン継承 | https://github.com/Aether-Tools/CustomizePlus |
| **Anamnesis / Ktisis / FFXIVClientStructs / TexTools** | `.mdl`・`.mtrl`・`.tex`・`human.cmp`・`human.pbd`・`.pap`/Havok・`FFXIV_CHARA_*.dat` のバイナリ仕様研究 | https://github.com/aers/FFXIVClientStructs |

---

## プロジェクト構成

```text
XivCharViewer/
├── .github/workflows/release.yml    # GitHub Actions による Windows x64 自動リリース
├── scripts/build-release.ps1        # ローカルでの Windows x64 配布用 ZIP 作成スクリプト
├── src/
│   ├── XivViewer.Core/              # Godot 非依存の純 C# コアライブラリ
│   │   ├── Decoders/                # Dawntrail MDL / MTRL / TEX / SKLB / Havok Tagfile・Spline
│   │   ├── Models/                  # キャラクター・装備・メッシュ・スケルトンモデル
│   │   └── Services/                # Lumina GameData / カタログ / パレット / .dat プリセット / PBD / EQP
│   └── XivViewer.Godot/             # Godot 4.7 (.NET / Forward+) デスクトップアプリ
│       ├── Assets/                  # アプリアイコン（icon.png / icon.ico）
│       ├── Scenes/                  # メインシーン（Main.tscn）
│       ├── Scripts/Rendering/       # 3D 構築・メッシュ・テクスチャ・カメラ・ポーズ制御
│       ├── Scripts/UI/              # Aether & Gold テーマ・パネル・切り抜きモーダル
│       └── Shaders/                 # PBR シェーダー（肌・片面/両面髪・眉・瞳・装備・背景）
└── tests/
    └── XivViewer.Core.Tests/        # ローカルゲームデータに対する 166 項目の検証テスト
```

---

## ダウンロード（ビルド不要 — Windows x64）

コンパイルや Godot / .NET SDK のインストールは不要です。**[GitHub Releases](https://github.com/otaconlink/XivCharViewer/releases)** から最新の `.zip` をダウンロードしてください:

1. `XivCharViewer-vX.Y.Z-win-x64.zip` をダウンロードして任意のフォルダに展開します。
2. `XivCharViewer.exe` を実行します。
3. 初回起動時に Windows SmartScreen の警告が表示される場合があります（商用コード署名がないため）。*「詳細情報」→「実行」* で起動できます。公式リリースは本リポジトリのソースコードから **GitHub Actions** によって自動ビルドされており、`SHA256SUMS.txt` が同梱されています。

---

## ソースからのビルド方法

### 必要環境
- **.NET 10 SDK**
- **Godot Engine 4.7.2+ (.NET / C#)**
- ローカルにインストールされた **ファイナルファンタジーXIV**

### ビルド・テスト・パッケージ作成

```powershell
# 1. NuGet パッケージ復元とビルド
dotnet restore XivCharViewer.sln
dotnet build XivCharViewer.sln

# 2. （任意）コア検証テストの実行
dotnet run --project tests/XivViewer.Core.Tests/XivViewer.Core.Tests.csproj

# 3. （任意）Windows x64 配布用 ZIP をローカルで生成
.\scripts\build-release.ps1 -Version "0.12.0"
```

エディターから起動する場合は、**Godot 4.7 (.NET)** で `src/XivViewer.Godot/project.godot` を開いて **F5** を押してください。

### 操作・ショートカット
- **マウス／キーボード:** 左ドラッグ（回転）、右／中ドラッグ（平行移動）、ホイール（ズーム）、`1`–`6`（タブ切替）、`F`（視線固定／解除）、`Ctrl+Z` / `Ctrl+Y`（ポーズ Undo/Redo）、`Tab`（パネル切替）、`F11`（全画面）、`F12`（クイック撮影）、`Esc`（モーダルを閉じる）。
- **Xbox Series コントローラー:** `D-Pad`（UI 移動）、`A`（決定）、`B`（戻る／閉じる）、`LB`/`RB`（タブ切替）、`RS`（カメラ回転）、`LS`（平行移動）、`LT`/`RT`（ズーム）、`Y`（撮影）、`X`（全身／顔切替）、`View`（HUD 切替）、`Menu`（全画面）。
- **タッチ操作:** 1 本指ドラッグ（回転）、2 本指ピンチ（ズーム）、2 本指ドラッグ（平行移動）。

---

## ライセンス

本プロジェクトは **[GNU General Public License v3.0](LICENSE)**（`GPL-3.0-only`）の下で公開されており、Glamourer・Penumbra・Brio・Customize+ など FFXIV オープンソースプラグインエコシステムとの高い互換性を備えています。
