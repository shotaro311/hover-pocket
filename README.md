# ホバーポケット (HoverPocket)

ホバーポケットは、画面上端へマウスを重ねるだけで、ミラー、ディスプレイ/音量/メディア操作、Google Calendar、クリップボード履歴、付箋メモ、タイマー、電卓を素早く開ける macOS / Windows アプリです。

画面上部に小さな黒いハンドルを置き、そこへホバーすると暗いユーティリティパネルが表示されます。必要なものをポケットからパッと取り出す体験を、両OSで共通して重視しています。

## 名前と配布状態

- 表示名: `ホバーポケット`
- 実行ファイル / SwiftPM product / release asset 名: `HoverPocket`
- Bundle ID: `local.codex.hover-pocket`
- GitHub repository: `shotaro311/hover-pocket`
- macOS は `macos-latest`、Windows は `win-v...` の専用Releaseから配信します。
- macOS公開ZIPはDeveloper ID署名、Apple notarization、staple済みです。
- Windows公開ベータはVelopackの`win` channelを使い、macOSのLatest / appcastと分離しています。

## 設定画面

左側の「一般・表示・素材と同期・撮影・AI・詳細」から選びます。表示する機能は「表示」、音声と自作ツールは「AI」、カレンダーと天気は「一般」にまとめました。補足説明や接続の詳細は折りたたんでいます。カテゴリを切り替えても入力途中のツール依頼は保持します。

ライブラリの端末接続は「素材と同期」でコードを表示し、もう一方の端末で入力します。両方に同じ確認番号が表示されたら共有を許可します。両PCでSyncthingが必要です。[使い方](docs/usage/asset-library-sync.md)。Macをソースからビルドする場合は、Swift/Xcodeに加えてRust 1.92以降が必要です。ビルドスクリプトが接続ヘルパーとライセンスを同梱します。

## 個人用ツール（macOS）

設定の「AI」で「自作ツールを使う」を有効にすると、欲しいツールを文章で依頼できます。生成した画面をプレビューで試し、「このツールを追加・更新」でパネルへ追加します。続けて修正内容を入力するか、導入済みツールの「会話で修正」を選ぶと、その定義を引き継いで編集できます。

標準の記録管理画面と、通信やファイルへの直接アクセスを制限した独自HTML画面を使えます。生成はGPT-6 Astra、既定の推論強度はMediumで、設定から変更できます。作成途中の履歴を残し、復元後も記録したデータを保持します。保存項目の変更には移行内容の確認を出します。

実際のHoverPocketパネルに共通の暗い配色と文字サイズ設定を適用し、一覧を先に表示します。追加・編集時だけ入力欄を開き、パネルの大きさに合わせて操作できます。タイマーと付箋の操作は本体の確認画面を経て実行し、結果を表示します。

自作ツールの「削除…」では、記録と作成履歴を残すアンインストール、記録・作成履歴も含む削除を選べます。アンインストール済みのツールは専用欄から復元できます。完全削除では、そのツールの定義、記録、作成履歴、内部の移行前バックアップをmacOSのゴミ箱へ移します。標準のカレンダーやミラー、ツールを使って作成した付箋・タイマー・予定、書き出したバックアップは保持します。

音声では「通常操作を音声で確認」と「削除・取消操作を音声で確認」を個別に設定できます。両方オフなら、削除を含め追加の確認なしで依頼を実行します。確認をオンにした操作も、マウスを使わず音声で承認・取消できます。天気は設定済みの地域と温度単位で取得します。

macOSの追加実装・配信状況は[音声操作と天気の記録](progress/2026-09/2026-09-07_hover-pocket-voice-only-weather-release.md)を参照してください。Windows版の個人用ツールは未実装です。

macOS版642では、自作ツールの「機能ライブラリ」から利用可能な機能と利用中のツールを確認できます。有効なライブラリをCodexが選んで組み合わせ、未使用の機能は無効化・再有効化できます。利用中のツールや復元用の履歴がある機能は保護します。ライブラリの追加配布はアプリ更新で行います。[実装・検証](progress/2026-09/2026-09-08_hover-pocket-libraries.md)。 生成したHTMLツールからのAI文章処理も利用できます。送信内容を毎回確認し、要約などの結果をツールへ返します。[本番配信とAI処理の検証](progress/2026-09/2026-09-08_hover-pocket-ai-release.md)。

macOS版644では、付箋の作成・編集画面からリマインダー日時を設定できます。指定時刻に画面と音で知らせ、付箋を非表示にしていても通知を停止できます。「10分後に資料を送る、とリマインダー付きの付箋を作って」のように音声でCodexへ依頼することもできます。スリープ中・終了中の未確認通知は復帰・次回起動時に表示します。[実装・配信記録](progress/2026-09/2026-09-11_hover-pocket-sticky-reminders.md)。

macOS版643を本番配信しました。音声の開始・終了は波形ボタン、ミュート切替はマイクボタンに分けました。閉じたノッチの左マイクでミュートを切り替え、右の波形で会話を終了できます。ミュート時の波形はグレーの点だけになり、Codex更新後の接続判定も再検査します。署名・Apple公証・公開物の検証と、このMacの更新を完了しています。[変更・配信記録](progress/2026-09/2026-09-10_hover-pocket-voice-controls.md)。

macOSの640では、音声バーの高さを画面の上端領域内に収め、下端に1物理ピクセルの余裕を残すよう修正しました。[修正・配信記録](progress/2026-09/2026-09-08_hover-pocket-voice-height.md)。

macOSの639では、会話中の波形、ミュートの斜線、ノッチ左右／ノッチなし画面の会話表示、音声による会話終了を追加し、試験機能Today Focusを削除しました。署名・Apple公証・公開ファイルの検証と、このMacの更新を完了しています。実マイクでの発話は未検証です。[実装・配信記録](progress/2026-09/2026-09-08_hover-pocket-voice-activity.md)。

## ダウンロードとインストール

### macOS

[HoverPocket-macOS-app.zipをダウンロード](https://github.com/shotaro311/hover-pocket/releases/download/macos-latest/HoverPocket-macOS-app.zip)

解凍すると `HoverPocket.app` だけが出ます。この `HoverPocket.app` を `アプリケーション` フォルダへ移動して起動します。

### Windows公開ベータ

[HoverPocket Windows 0.2.24 Setup.exeをダウンロード](https://github.com/shotaro311/hover-pocket/releases/download/win-v0.2.24/HoverPocketWin-win-Setup.exe)

インストールせずに試す場合は、[Portable ZIP](https://github.com/shotaro311/hover-pocket/releases/download/win-v0.2.24/HoverPocketWin-win-Portable.zip)を利用できます。Windows版0.2.24はWindows 11 x64向けの公開ベータです。現時点ではAuthenticode未署名のため、初回起動時にMicrosoft Defender SmartScreenの警告が表示される場合があります。1.0正式版ではタイムスタンプ付きAuthenticode署名を必須にします。

GitHub が自動で表示する `Source code (zip)` / `Source code (tar.gz)` は開発者向けのソースコード一式です。アプリ本体ではないため、通常のインストールでは使いません。

## 現在できること

macOSローカル開発版668には、素材ライブラリ内のドラッグ整理と取り込みパネル、カメラ写真・動画・録音、音声プレビュー、パネル内で直接入力・返信を読めるCodexチャットを追加しています。AIによる素材の検索・整理・撮影操作も利用できます。任意の[Mac・Windows間の素材同期](docs/usage/asset-library-sync.md)を追加し、Syncthingで原本と変更履歴を交換します。公開macOS版644への配信はまだ行っていません。[使い方](docs/usage/macos-asset-library.md)と[検証結果・残る実機確認](progress/2026-10/2026-10-05_hover-pocket-mac-assets.md)を参照してください。

現在は組み込みの `Mirror`、`Controls`、`Calendar`、`Clipboard`、`Sticky Notes`、`Timer`、`Calculator` プロバイダーを搭載しています。macOSでは設定の「AI」から音声操作と個人用ツールの作成を有効にできます。

### ミラー

- ノッチハンドルへホバーすると、MacBook のカメラを使った鏡表示を開けます。
- カメラ映像は左右反転し、実際の鏡のように表示します。
- カメラはミラーパネルが有効な間だけ起動し、閉じると停止します。
- 初回利用時は macOS のカメラ権限ダイアログが表示されます。
- 設定から、ミラー下部にコンパクトなマイクチェック UI を表示できます。
- マイクチェック UI 表示中は音声レベルメーターを確認でき、一時録音、停止、再生もできます。
- 録音データはメモリ上だけで扱い、音声ファイルとして保存しません。

### Google Calendar

- Google アカウントで接続し、カレンダー予定を表示できます。
- 日付へホバーすると、その日の予定をプレビューできます。
- 日付をクリックすると、その日の予定詳細を固定表示できます。
- 書き込み可能なカレンダーでは、予定の追加、編集、削除ができます。
- 編集では、タイトル、開始/終了時刻、終日、場所、メモを変更できます。
- 日時入力は手入力に加えて、インラインの調整バー、スクロール、ドラッグで微調整できます。
- 日付セルのダブルクリックから、新規予定作成を起動できます。
- macOS版ではCalendarの下段全幅を天気エリアとして区切り、左側に選択地域の本日の天気、右側に見やすい今後7日間の予報を表示します。
- Calendarパネルを開くと、本日の天気アイコンから週間予報へ順に一度だけ表示されます。本日のアイコンは、macOS 15以上では晴れのRotate、晴れ時々曇りの太陽だけのRotate、曇り・霧のBreathe、雨のVariable Color、雪のWiggle、雷のPulseを約5秒だけ再生します。macOS 14ではPulse / Variable Colorへ自動的に戻ります。週間予報はアイコンの形にかかわらず曜日・アイコン・数値の各行が揃います。繰り返し再生せず、macOSの「視差効果を減らす」が有効な場合はアニメーションなしで即時表示します。
- 上段右側の予定詳細と編集フォームは、内容が下段の天気エリアまで達する場合にスクロールできます。
- 天気の地域はSettingsから、現在地、世界の都市・郵便番号検索、日本47都道府県の簡易選択で設定できます。選択地点と直近の予報をこのMacへ保存します。
- 通信できない場合は保存済み予報を警告付きで表示し、保存済み予報もない場合は再試行表示へ切り替えます。

### クリップボード

- 「すべて」と「お気に入り」の2タブで表示します。どちらのタブもテキストを左、画像を右へ等分した split view です。
- テキストと画像の各履歴カードは星アイコンでお気に入り登録できます。
- お気に入り登録した履歴は、通常の履歴クリアでは消えません。
- どちらのタブでも、各カードのゴミ箱アイコンから履歴項目を個別に削除できます。
- 履歴項目をクリックすると、パネルいっぱいに拡大表示します。再度クリックすると閉じます。
- 長いテキストの拡大表示はスクロールできます。
- コピーアイコンをクリックすると、再びクリップボードへコピーできます。
- テキストや画像を他のアプリへドラッグできます。
- 画像履歴はローカルの Application Support 配下に保存します。

### Sticky Notes

- 付箋メモをボードグリッドで表示できます。
- 付箋はタイトルと本文を持ちます。タイトルは空欄でもよく、その場合は本文の先頭が一覧上の見出しになります。
- 付箋クリックで、そのカードがふわっと拡大する inline editor に切り替わります。
- 編集中の内容は、別の付箋や付箋外をクリックしたタイミングでも保存されます。
- `Control + Enter` で編集を確定できます。
- タイトルと本文が空欄の新規付箋は保存せずに破棄します。
- 色スウォッチのダブルクリックで、その色の新規付箋を作れます。
- 付箋グリッドサイズは `S / M / L` で切り替えられます。
- 付箋のドラッグ並び替えに対応しています。
- 付箋を外部へドラッグすると、他のメモアプリやテキスト入力欄へ本文を渡せます。
- 付箋ドラッグ中は下部にゴミ箱エリアが表示され、そこへドロップするとアーカイブできます。
- 右クリックメニューから、編集、色変更、アーカイブ、削除ができます。
- アーカイブ / 削除後の Undo toast は Settings から表示/非表示を切り替えられます。
- データは `Application Support/HoverPocket/StickyNotes/notes.json` に JSON として保存します。

### Controls

- ディスプレイごとの明るさをバーで表示し、対応しているディスプレイではドラッグで調整できます。
- 明るさバー右側の月 / 太陽アイコンで、最小輝度と最大輝度をトグルできます。
- 外部ディスプレイなど OS 側の明るさ API が使えない画面は `非対応` と表示し、操作を無効化します。
- 音量は CoreAudio 経由で取得、調整できます。
- 音量バー右側のアイコンでミュートを切り替えられます。
- 再生中メディアがある場合は、対象ブラウザウィンドウを ScreenCaptureKit の `SCStream` で30fps表示します。画面収録権限がない場合、対象ウィンドウを取得できない場合、ストリーム開始や初回フレーム取得に失敗した場合は、アートワークまたはプレースホルダーへ自動フォールバックします。
- メディアのサムネイルをクリックすると、再生中URLと一致するブラウザタブを前面へ表示し、HoverPocketパネルを閉じます。
- ライブプレビューは Controls パネル表示中だけ動作し、パネルを閉じると停止します。受動表示から画面収録権限を自動要求しません。
- 再生位置バー、前/次のトラック、10秒戻し、再生/一時停止、10秒送り、倍速調整を操作できます。
- Now Playing の取得と再生/停止・シーク操作は、同梱の mediaremote-adapter（Apple 署名の perl 経由で MediaRemote を中継するヘルパー）で行います。macOS 15.4 以降ではこの経路がないとメディア操作コマンドが OS に遮断されるためです。
- パネル表示中は Now Playing の変更通知を購読し、イベント駆動で表示を更新します。adapter が使えない環境では従来のポーリング読み取りへフォールバックします。
- 倍速調整はブラウザ（Chrome/Safari 等）の HTML5 動画を直接制御します。DiaでJavaScript操作が許可されていない通常起動時のYouTubeは、対象タブを確認してからYouTubeのショートカットを使い、実際の再生速度が指定方向へ変わった場合だけ成功として表示します。Chrome/Safari では「Apple Events からの JavaScript を許可」（開発メニュー）が有効な場合に最も確実に動作します。
- Windows版は、再生セッションから一意に特定できた画面だけをサムネイルクリックで前面に表示します。倍速は「− / ＋」で0.25倍刻みに変更し、Windowsメディアセッションから読み戻せた実値だけを表示します。

### 電卓

- ホバーパネル内で四則演算ができます。
- `6+5+9/2+3-5` のような連続式を入力し、最後に `=` でまとめて計算できます。
- 小数入力、符号反転、パーセント、バックスペース、AC に対応しています。
- 計算履歴を表示し、履歴の数値クリックで入力へ反映できます。
- 履歴右側の戻るアイコンから、その時点の計算状態へ戻れます。
- 履歴サイドバー上部のゴミ箱アイコンから、履歴をまとめてクリアできます。
- 計算結果はコピーできます。
- 数字、演算子、Enter、Escape、Backspace などのキーボード入力に対応しています。
- 日本語キーボードでは、Shift なしの `;` キーを `+`、`:` キーを `×` として入力できます。
- 0 除算など計算できない入力は `Error` と表示します。

### Timer

- タイマーパネル内で、100分の1秒表示のストップウォッチを開始、一時停止、再開、停止、リセットできます。パネルを閉じたり別の機能へ切り替えたりしても、アプリを終了するまでは計測を続けます。
- macOS版とWindows版は「ストップウォッチ」「タイマー」「ポモドーロタイマー」の3つのコンパクトな追加カードを横並びで表示します。3種類すべてに「名前を設定（任意）」と4色の設定があり、左上の種類アイコンから色を変更できます。Timer / Pomodoroは音あり/なしも設定できます。
- 種類アイコンは、ストップウォッチ、砂時計、ターゲットの3形状に分け、色だけに頼らず見分けられます。
- 時間は直接入力に加えて、Calendar 編集と同じインラインの調整バー（ドラッグ/スクロール）で微調整できます。
- ポモドーロタイマーは作業時間と休憩時間を設定でき、フェーズが自動で交互に切り替わります。
- 開始したストップウォッチ、Timer、Pomodoroは上部の「実行中」に薄い横長の1行カードとして表示され、設定名、時間、操作を揃えて縦に並びます。「実行中」と「新しく追加」はsurfaceとaccent lineで分離しています。macOS版とWindows版は、カウントダウン4つとストップウォッチ4つを別枠で同時に扱えます。
- 実行中タイマーのピン留めマークを押すと、その設定をピン留めとして固定し、繰り返し使えます。ピン留めは4つまでストックできます。
- 実行中タイマーは一時停止、再開、停止ができます。残り時間は終了時刻ベースで計算するため、スリープ復帰後も狂いません。
- タイマーが終了すると、ノッチ横のバーが上端から下へぴょこぴょこ顔を出すようにバウンスして通知します。
- 終了時はホバーウィンドウが自動的に開いてタイマー画面を表示し、そこでアラームを停止できます。
- 音ありの場合はシステムサウンドを停止まで繰り返し再生します。
- Reduce Motion 有効時はアニメーションを省略し、静的なハイライトのみ表示します。
- 入力カード・ピン留め・実行中タイマーは `Application Support/HoverPocket/Timer/` に JSON として保存します。

## 設定

- 表示先ディスプレイ: `Main / Sub / All`
- パネルサイズ: `Small / Medium / Large / Extra Large`。`Small=520x372`、`Medium=600x430`、`Large=680x488`、`Extra Large=760x546` です。
- パネル右下のつまみで連続的にサイズを変更できます。本文とヘッダーの基準は520×372〜880×630 ptで、会話欄等の高さを加えて画面内へ収めます。カレンダーなどの配置は実際の表示領域に合わせて更新します。
- ホバーパネル内の文字サイズ: `Small / Medium / Large / Extra Large`
- 表示するプロバイダーの ON / OFF
- プロバイダーの表示順
- 前回開いたプロバイダーを優先するか、固定のデフォルトパネルを使うか
- プロバイダーアイコンの切り替え方式: `Click / Hover`
- ノッチ横の小さな handle area の表示 / 非表示
- handle icon: `B / C / None`
- Mirror の microphone check row 表示 / 非表示
- Sticky Notes の Undo toast 表示 / 非表示
- Calendar天気の表示地域（現在地、世界の都市・郵便番号、日本47都道府県）
- Calendar天気の温度単位（自動 / ℃ / ℉）
- Sparkle による手動アップデート確認

## 動かし方

```bash
./script/build_and_run.sh
```

ビルド、起動、プロセス存在確認まで行う場合は次のコマンドを使います。

```bash
./script/build_and_run.sh --verify
```

成功すると `HoverPocket launched` と表示されます。

macOSのCodex app-server経路を確認する場合は、次のコマンドを使います。通常の解決順ではChatGPT.appの `Contents/Resources/codex-cli/bin/codex`、旧版の `Contents/Resources/codex` の順に同梱CLIを探し、OpenAI APIキーは使用しません。2つ目の検証も物理マイクは取得せず、無音トラックでaccount、voices、ephemeral thread、SDP、WebRTC、process終了をreadbackします。

```bash
.build/debug/HoverPocket --require-codex-app-server-ready
.build/debug/HoverPocket --verify-codex-app-server-realtime
```

Small / Medium / Large / Extra Large と文字サイズごとの provider layout を確認する場合は次のコマンドを使います。

```bash
.build/debug/HoverPocket --verify-panel-layout
```

Clipboard のお気に入り保護と旧履歴 JSON 互換を確認する場合は次のコマンドを使います。

```bash
.build/debug/HoverPocket --verify-clipboard
```

Timerの既定値、時間計算、start / pause / resume / stop、pin / unpin、保存先隔離、4段階の横並び幅、コンパクト表示のレイアウト値を確認する場合は次のコマンドを使います。

```bash
.build/debug/HoverPocket --verify-timer
```

天気APIへの実接続、世界都市検索、47都道府県からの旧設定移行、地域設定の保存、オフラインキャッシュ、地点別タイムゾーン、温度単位、7日予報、SwiftUI描画を確認する場合は次のコマンドを使います。

```bash
.build/debug/HoverPocket --verify-weather --render-weather-preview
```

`build_and_run.sh` は `dist/HoverPocket.app` を生成し、利用できる `Apple Development` 署名があれば app bundle を署名します。配布用 ZIP では Developer ID Application 署名と hardened runtime を使います。

## 天気の地域とデータ取得

- 初期値は東京都（`13`）です。既存の都道府県コード設定は、更新後も同じ代表地点へ自動移行します。
- Settingsでは「現在地を使用」、Open-Meteo Geocoding APIによる世界の都市・郵便番号検索、日本47都道府県の簡易選択を利用できます。検索地点はGeoNames由来の地点ID、名前、国・行政区、座標、タイムゾーンとともに保存します。
- 現在地はボタンを押した時だけCore Locationの許可を求め、取得した座標をOpen-Meteoへ送ります。常時追跡やバックグラウンド監視は行いません。
- Open-Meteo Forecast APIから、地点ごとの`timezone=auto`で当日と今後7日間の計8日分を取得します。温度単位は自動 / ℃ / ℉から選べ、APIキーや秘密情報は使いません。
- 直近の予報は地点と温度単位ごとに保存します。都市を移動した場合や温度単位を変えた場合に、別地点・別単位のキャッシュを誤表示しません。
- 取得データはOpen-Meteoへの帰属表示付きです。無料APIは非商用利用向けのため、商用配布へ切り替える場合は有料APIまたはセルフホストへの移行確認が必要です。
- Windows版には今回の天気UIをまだ追加していません。Windows側へ展開する際は同じ保存モデル、世界都市検索、自動タイムゾーン、温度単位、表示仕様を基準にします。

## Google Calendar の設定

Calendar プロバイダーは、Google の iOS OAuth client、custom URL scheme、PKCE を使うネイティブ認証フローを優先します。iOS OAuth client が未設定の場合だけ、既存の Desktop OAuth + loopback redirect + PKCE にフォールバックできます。Google の認証画面はどちらのフローでも OS 既定ブラウザで開きます。

Google token は Keychain に保存します。OAuth client secret や token 類はソース管理に含めません。配布版のユーザーは、Calendar パネルまたは Settings から Google のログイン画面を開き、Google アカウントで許可すれば使えます。

まず `.env.example` を参考に、ローカル用の `.env.local` を作成します。

```bash
BUNDLE_IDENTIFIER="local.codex.hover-pocket"
GOOGLE_SIGN_IN_CLIENT_ID="YOUR_IOS_OAUTH_CLIENT_ID.apps.googleusercontent.com"
GOOGLE_SIGN_IN_REVERSED_CLIENT_ID="com.googleusercontent.apps.YOUR_IOS_OAUTH_CLIENT_ID_PREFIX"
```

有効な `gcloud` project で OAuth client を作る場合は、補助スクリプトを使えます。

```bash
./script/open_google_oauth_console.sh
```

Google Auth Platform で application type を `iOS` にして client を作成し、bundle ID には `BUNDLE_IDENTIFIER` と同じ値を入れてください。発行された client ID と iOS URL scheme を `.env.local` に入れます。アプリの redirect URI は `GOOGLE_SIGN_IN_REVERSED_CLIENT_ID:/oauth2redirect/google` の形式で使います。

既存の Desktop OAuth を開発用フォールバックとして使う場合だけ、次の値も設定します。iOS OAuth client が設定されている場合、このフォールバックは明示的に有効化しない限り app bundle へ埋め込みません。

```bash
GOOGLE_OAUTH_ENABLE_LEGACY_FALLBACK="1"
GOOGLE_CLIENT_ID="YOUR_DESKTOP_OAUTH_CLIENT_ID.apps.googleusercontent.com"
GOOGLE_CLIENT_SECRET="YOUR_DESKTOP_OAUTH_CLIENT_SECRET"
```

設定後は次の順で確認します。

```bash
./script/check_google_calendar_setup.sh
./script/build_and_run.sh --verify
./script/verify_google_calendar.sh
```

## ZIP アプリと公開リリース

ローカル配布確認用の ZIP は次のコマンドで作成できます。

```bash
./script/package_zip.sh
```

成果物は `dist/releases/` に出力されます。Developer ID Application 証明書が見つかる場合は hardened runtime 付きで署名し、Sparkle 用の `appcast.xml` も生成します。一般配布に使う ZIP は、必ず Apple notarization と staple まで通します。

最初に Apple ID / Team ID / app-specific password を Keychain profile として保存します。

```bash
xcrun notarytool store-credentials hover-pocket --apple-id <apple-id> --team-id <team-id>
```

保存後、次のコマンドで ZIP 作成、notarytool 送信、staple、再 ZIP、SHA256 / appcast 再生成、`spctl` 検証まで実行します。

```bash
NOTARYTOOL_PROFILE=hover-pocket ./script/notarize_release.sh
```

CI などで App Store Connect API key を使う場合は、`NOTARYTOOL_KEY`、`NOTARYTOOL_KEY_ID`、必要に応じて `NOTARYTOOL_ISSUER` を環境変数で渡します。秘密情報は `.env` や Git 管理ファイルへ書き込まないでください。

GitHub Releases へ ZIP、SHA256、appcast をアップロードする場合は次のコマンドを使います。

```bash
NOTARYTOOL_PROFILE=hover-pocket ./script/publish_github_release.sh
```

`publish_github_release.sh` は既定で `script/notarize_release.sh` を実行し、notarized / stapled 済みの ZIP だけを公開します。既に作成済みの成果物だけを確認する dry run は次のように実行します。notarized でない ZIP はここで拒否されます。

```bash
PUBLISH_DRY_RUN=1 ./script/publish_github_release.sh
```

内部検証用に notarization 要求を外す場合だけ、次のように実行できます。

```bash
PUBLISH_DRY_RUN=1 PUBLISH_REQUIRE_NOTARIZED=0 ./script/publish_github_release.sh
```

通常の一般配布では `PUBLISH_REQUIRE_NOTARIZED=0` は使わないでください。

配布用worktreeにも、既存の審査済みGoogle設定を環境変数またはGit管理外の`.env.local`で渡してください。`GOOGLE_SIGN_IN_CLIENT_ID`と対応するURL schemeが必要です。`package_zip.sh`と公開前のZIP検証は、Google設定、署名済みの位置情報entitlement、位置情報の利用目的を確認し、欠落時には公開を止めます。確認値や秘密情報をログへ出力しないでください。

### 公開成果物のOS別readback

公開後は、macOSの`macos-latest`とversioned release、Windowsの最新`win-v...` releaseを同じ`latest`扱いにせず、次のコマンドで別々に検証します。

```bash
python3 script/verify_release_readback.py --windows-signing-gate beta
```

この検証は公開URLから成果物を再取得し、macOS appcast、versioned ZIP、手動インストールZIP、GitHub SHA-256、公開鍵によるSparkle Ed25519署名、Windows feed、manifest、全公開assetの実測SHA-256、Velopack packageのSHA-1を照合します。Windows成果物を合計約270MB再取得するため、公開後または週次監視で使います。

Windows正式版の受入時は、共通readbackに加えてWindows runner上でSetup、Portable版アプリ、Velopack full package内アプリの実Authenticode署名、タイムスタンプ、3成果物の署名証明書一致、repository variableへ固定した正規証明書SHA-256との一致を確認します。manifest内の文字列だけでは正式版の署名証拠にしません。

```bash
python3 script/verify_release_readback.py --windows-signing-gate formal
```

Windows 0.2.xの未署名公開ベータは`beta` gateには合格しますが、`formal` gateには合格しません。週次の公開readbackは`beta`で監視し、正式版候補はworkflowを`formal`で手動実行します。PRでは外部ネットワークに依存しない署名ベクトル・metadata試験とPowerShell構文検証だけを実行します。

### install・rollback遷移の実機CI

`Verify Release Install and Rollback Transitions` workflowは手動実行専用です。明示した旧版と新版をGitHubの使い捨てmacOS / Windows runnerへ取得し、次の順序を検証します。

1. 旧版を一時install先へ導入
2. 新版へupgrade
3. 旧版packageへrollback
4. 新版へ再upgrade
5. uninstall
6. 新版をreinstall
7. install先と分離したuser data sentinelが保持されることをreadback

macOSは一時Applications領域で署名・公証・Gatekeeper・Sparkle署名済みbundleの置換を検証します。WindowsはVelopack Setupの`--silent --installto`と`Update.exe apply --package`を使い、一時install rootだけを変更します。OSごとに`execute_macos_release_code`または`execute_windows_release_code`を明示した場合だけ公開release codeを実行します。未署名Windows betaは追加で`allow_unsigned_beta`を明示する必要があります。正式署名Windows版の遷移は、Setupだけでなくfull package内アプリまでを独立した正式署名readback snapshotへ固定できるまで失敗側に閉じます。

両OSとも開始時にtag、draft / prerelease状態、全assetの名前・size・GitHub SHA-256・download URLを固定し、合格証跡を書く直前に公開releaseを再取得して完全一致を確認します。途中でrelease assetが差し替わった場合は遷移自体が成功しても合格にしません。

このCIは使い捨てrunner上のpackage lifecycle gateです。日常利用中の端末でのSparkle / Velopack UI、自動更新、実データmigration、sleep-wakeは別のrelease-candidate実機gateとして残します。

## 自動アップデート

自動アップデートは Sparkle 2 を使います。ローカル開発ビルドでは、未公開の更新フィードを見に行かないよう `SPARKLE_FEED_URL` を明示した場合だけ Settings の `Check for Updates` が有効になります。

ユーザーが Settings、メニューバー、パネル上部から手動でアップデート確認を実行した場合、Sparkle の更新ダイアログと進行状況ウィンドウは前面に表示されます。起動後の自動プローブでは作業を邪魔しないよう前面化しません。

配布 ZIP を作る `./script/package_zip.sh` と `./script/notarize_release.sh` では、既定で次の appcast を見に行く設定をアプリに入れます。

```text
https://github.com/shotaro311/hover-pocket/releases/download/macos-latest/appcast.xml
```

Sparkle の公開鍵は `SUPublicEDKey` として `Info.plist` に入ります。秘密鍵は macOS Keychain の `hover-pocket` アカウントに保存され、Git には含めません。

公開時は versioned GitHub Release に `HoverPocket-<version>-<build>.zip`、`.sha256`、`HoverPocket-macOS-app.zip`、`appcast.xml` をアップロードし、`macos-latest` release に手動インストール ZIP と appcast を同期します。remote appcast の `sparkle:version`、ZIP の SHA256、Sparkle EdDSA signature、展開後 app の `codesign` / `stapler validate` / `spctl` を確認します。

## 表示先ディスプレイ

表示先は設定画面から選べます。

- `Main`: macOS のメインディスプレイを常に使います。
- `Sub`: サブディスプレイがあれば使い、なければメインディスプレイへ戻します。
- `All`: 各ディスプレイの上部に起点を表示します。

実ノッチが検出できる画面では、ノッチに接続したレイアウトを使います。ノッチがない画面では、画面上部中央の控えめなミニバーとして表示します。ミニバーの縦ヒット領域は上端 8pt で、近づくと 5pt 下へ広がる表示だけを残しています。

## 実装メモ

SwiftUI の `MenuBarExtra` はクリック操作が中心で、標準の右上メニューバー領域に寄っています。このアプリでは、AppKit の `NSPanel` と SwiftUI の hover handler を組み合わせ、画面上部中央のノッチ周辺にトリガーを置いています。

現在の構成は、hover shell と provider-hosted content に分かれています。新しい機能は `PocketProvider` として追加し、`ProviderRegistry` に登録して `PluginHostView` から表示する方針です。

```text
Sources/HoverPocket/
  App/         アプリ delegate と起動処理
  Windowing/   NSPanel 作成、ノッチ位置計算、hover close、animation timing
  State/       パネル表示状態、provider 選択、settings、store
  Models/      provider ID、action、permission、calendar、weather、clipboard、sticky note model
  Providers/   PocketProvider protocol と ProviderRegistry
  Views/       pill、panel shell、provider UI、settings
  Services/    OAuth、Calendar API、weather API、system controls、updater
  Support/     再利用 shape と小さな helper
```

`Windowing` は AppKit window、画面/ノッチ計測、open/close animation を担当します。各 provider は `NSPanel`、`NSApp`、画面座標を直接触らない方針です。

## ノッチサイズのメモ

macOS の画面レイアウト値は物理ピクセルではなく point です。現在の内蔵 Retina ディスプレイでは、ノッチ周辺の計測値は次の通りでした。

```text
safeAreaInsets.top = 32pt
backingScaleFactor = 2.0
1px = 0.5pt
```

厳密な 1px 補正は `safeAreaInsets.top + 0.5pt` ですが、このアプリでは `33pt` が見た目として自然でした。つまり、現在は `safeAreaInsets.top + 1pt`、2x Retina では物理 +2px の補正を使っています。

この値は見た目合わせの補正であり、すべての Mac で使える普遍的なノッチルールではありません。将来的に複数モデルへ対応する場合は、`NSScreen.safeAreaInsets.top`、`backingScaleFactor`、`auxiliaryTopLeftArea`、`auxiliaryTopRightArea` から計算する方針です。

現在の実機では、`auxiliaryTopLeftArea` と `auxiliaryTopRightArea` から次のノッチ幅を取得しています。

```text
notch x = 663pt ... 848pt
notch width = 185pt
left handle width = 54pt
pill frame = x: 609pt, width: 239pt
```

これにより、左側のハンドル右端がノッチ左端に揃い、黒いベースがノッチ裏まで続く見た目になります。Settings でノッチ横 handle area を非表示にした場合、または handle icon を `なし` にした場合は、ノッチ横の黒い背景も描画しません。preview center はノッチ中心を維持します。

## License

MIT License です。詳細は [LICENSE](LICENSE) を確認してください。

このライセンスはソースコードに対する利用許諾です。`ホバーポケット` / `HoverPocket` の名称、ロゴ、ブランド表示の商標的な利用許諾とは別です。

## License

MIT License です。詳細は [LICENSE](LICENSE) を確認してください。

このライセンスはソースコードに対する利用許諾です。アプリ名、ロゴ、ブランド表示の商標的な利用許諾とは別です。

## 注意

- `.env.local`、OAuth 設定値、token 類は Git に含めないでください。
- Clipboard 履歴は機密テキストも拾える可能性があります。今後、除外ルール、保存期間設定、private mode を追加する余地があります。
- Google OAuth consent screen が Testing の場合、登録済み test user だけがログインできます。一般公開には Google OAuth app verification が必要になる可能性があります。
- Apple Foundation Models provider は SDK / OS が未対応の場合、deterministic fallback で候補生成します。モデル本体の実行確認は対応 OS で別途必要です。
- Developer ID 署名、notarization、Sparkle 更新は整備済みです。自動起動、正式 installer、quarantine 付きダウンロード後の初回起動 UX は今後の確認対象です。
