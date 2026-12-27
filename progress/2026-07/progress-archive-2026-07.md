# 2026-07 の進捗（progress.md から移した項目）

[今の状態と次の作業](../progress.md)に戻る。

## 2026-07-29 Windows 0.2.4 Release Candidate

- panel instant close、Controls preview停止競合修正、0.2.4版上げ、README / Webサイト導線更新をsource commit `7a51fd7`へ確定した。
- Debug / Release buildはwarnings 0 / errors 0。両構成の全13 verifier、Windows UI JavaScript 12ファイル、self-contained publish実体のrelease-config / shell / ui / calendar-liveに合格した。
- Windows専用channel `win`の8 assetを生成し、ProductVersion `0.2.4+7a51fd7...`、Google OAuth metadata一致、NUPKG / feed 0.2.4、checksum 7件一致、0.2.x方針どおりAuthenticode未署名を確認した。
- 外部書き込みは未実施。`win-v0.2.4`はsource commit `7a51fd7`をtargetに`--latest=false`で公開し、macOS Latest `v0.1.0-150`とappcast SHA-256 `0618463f...`の不変を公開後に確認する。詳細: `progress/2026-07/2026-07-29_hover-pocket-windows-0.2.4-release-candidate.md`。

## 2026-07-29 Windows Instant Panel Close

- パネルを閉じる終盤に細長い黒いバーが横へ滑る問題は、commit `b9dcdc4`で追加されたWebView2静止画モーフィングが原因だった。全幅の静止画を220msかけてcollapsed `72x12`へ`Stretch.Fill`で圧縮し、進捗78%まで不透明のまま表示するため、内容がバー状へ潰れていた。
- 開く時とパネルサイズ変更時の静止画モーフィングは維持し、閉じる時だけanimation generationとsnapshot refreshを停止して、opacity 0、hide、collapsed配置を同一ターンで行うようにした。使われなくなったclose easing / crossfade分岐も削除した。
- 即時closeで露出したControlsライブプレビューの停止競合をクラッシュダンプで特定した。capture停止より先にlinked tokenをcancelするとframe processorが同期再起動を繰り返して`0xC00000FD`になるため、captureを先に停止し、cancel済みsessionでは再起動しないようにした。
- `--verify shell`へ「close要求開始直後にWPF/nativeの中間表示が残らない」検査を追加し、Debug / Releaseとも25 cycleで`instant_close=true`、open animation `31 / 29` frames、最大frame gap `17.5 / 18.1ms`を確認した。両構成のbuildはwarnings 0 / errors 0、全13 verifierとWindows UI JavaScript 12ファイルのsyntax checkがexit 0。0.2.4へ版上げし、updater dry-runは0.2.3から0.2.4を検出した。詳細: `progress/2026-07/2026-07-29_hover-pocket-windows-instant-close.md`。

## 2026-07-29 Windows Start Menu Shortcut Repair

- ユーザーのスタートメニューに `HoverPocket.lnk` と `HoverPocket.Shell.lnk` の2件があり、前者はインストール済み0.2.3、後者は2026-07-09作成のDebug 0.2.1を指していた。
- 古い `HoverPocket.Shell.lnk` のtarget、working directory、iconを、インストール済みの `C:\Users\shotaro\AppData\Local\HoverPocketWin\current\HoverPocket.Shell.exe`へ揃えた。
- WScript.Shellで両ショートカットを独立readbackし、target存在、ProductVersion `0.2.3+7bfbee4ed54ed989b1ad470fd4420b0d8efeda13`、working directory、iconの一致を確認した。
- Git管理外の古い `windows\src\HoverPocket.Shell\bin\Debug`（76ファイル、34,244,026 bytes）を対象範囲確認後にWindowsのゴミ箱へ移し、対象不存在と親 `bin` の保持をreadbackした。インストール済み0.2.3とその実行中プロセスは保持した。詳細: `progress/2026-07/2026-07-29_hover-pocket-windows-start-menu-shortcut.md`。

## 2026-07-29 Mac Timer Compact Cards

- 実装前にローカル`main`の3コミットを`origin/main`へpushし、local / originが`bf954b028767db6d8b1559f8ee378ca095d4eff5`、ahead / behind `0 / 0`で一致することを確認した。
- Timer / Pomodoroの横並び入力カードは、外側padding、内部spacing、Pomodoroのwork / rest間隔、startボタンを詰めて縦幅を縮めた。
- 実行中セクションの大きな外枠を外し、進捗リング、タイトル、残り時間、pin、pause / resume、stopを1行へ収めた高さ`44pt`の横長カードへ変更した。複数タイマーと終了アラートは`5pt`間隔で縦に並ぶ。
- 時間入力、調整バー、sound、start、pause / resume / stop、pin / unpin、アラーム停止の動作は維持した。`--verify-timer`へcompact layout値の回帰検証を追加した。詳細: `progress/2026-07/2026-07-29_hover-pocket-timer-compact-cards.md`。
- `swift build`、`--verify-timer`のside-by-side / compact、`--verify-panel-layout` 112ケース、`--verify-clipboard`、`./script/build_and_run.sh --verify`が成功した。

## 2026-07-29 Mac Browser Media Playback Rate DOM Readback

- Controlsの再生速度操作を、対象ブラウザタブの`HTMLMediaElement.playbackRate`へ直接設定し、同じvideo要素から読み戻した値だけを成功表示する方式へ変更した。UIと専用verifierは同じ`MediaRemoteService` / browser fallback経路を使う。
- DiaがJavaScript実行結果を引用符付き文字列で返すのに直接`Double`変換していたため、DOM読取成功後に数値化だけ失敗していた。JSON文字列としてdecodeしてから数値化するよう修正した。あわせて、小数1桁への整形で`1.25`が`1.2`へ丸められる問題を解消した。
- UIの先行値更新、未確認shortcut期待値、6秒間の再生速度override、ブラウザ対象への未確認MediaRemote fallbackを撤去した。DOM readback不能時は表示を変更せず失敗扱いにする。
- Apple Development署名とAutomation entitlementを含む製品bundleで、実DOM値`1.0 → 1.25`、`browser_dom` readback、`1.0`への復元、`media_verify=ok`を確認した。verifier終了後も別経路のDOM readbackで`1.0`を確認した。`swift build`、bundle生成、`codesign --verify --deep --strict`、`git diff --check`が成功した。
- DOM操作は、DiaではAppleScript JavaScript有効の起動条件、Chrome / SafariではApple EventsからのJavaScript実行が許可されている場合に利用できる。既存ブラウザ設定、Windows版、公開release / feed、他providerは変更していない。詳細: `progress/2026-07/2026-07-29_hover-pocket-media-playback-rate.md`。

## 2026-07-29 Mac Clipboard / Timer / Extra Large Integration

- Clipboardを「すべて / お気に入り」の2タブへ整理し、両タブでテキストと画像を50:50のsplit viewにした。各項目のコピー、星、個別削除、外部ドラッグ、全体プレビュー、favorite保護clearは維持した。
- Timer入力カードを横並びにし、実行中セクションをtimer color、大きな残り時間、進捗リングで強調した。既存の調整バー、start、pause / resume / stop、pin / unpin、アラーム停止は維持した。
- パネルと文字を4段階へ拡張し、Extra Largeパネル`760x546`、文字`+3pt`を追加した。旧3段階の寸法とraw valueは維持した。
- READMEとrequirementsを同期した。requirementsではmacOSのExtra Largeを追加し、Windows版の現行3段階は変更しないことを明記した。
- 統合検証は`swift build`、`--verify-timer`、`git diff --check`が成功した。Timer verifierは本番保存先を作らず、start / pause / resume / stop、pin / unpin、4段階の横並び幅を確認した。詳細: `progress/2026-07/2026-07-29_hover-pocket-clipboard-timer-extra-large.md`。

## 2026-07-29 Mac Extra Large Panel and Text Sizes

- パネルサイズと文字サイズを`Small / Medium / Large / Extra Large`の4段階へ拡張した。Extra Largeパネルは`760x546`、Extra Large文字は基準フォント`+3pt`。
- 既存3段階の寸法と保存値は維持した。上部サイズ切り替え、Settings、AppSettings永続化、日英表示、Calendar/Weatherメトリクスを4段階へ対応させた。
- `swift build`、panel layout 112ケース、旧raw value・寸法・UserDefaults再読込、calculator、clipboard、`git diff --check`が成功した。実画面の目視readbackとWindows版は未実施。詳細: `progress/2026-07/2026-07-29_hover-pocket-extra-large-sizes.md`。

## 2026-07-29 Mac Calendar Save Button Placement

- Calendarの新規予定・予定編集フォームで、下端にあった保存ボタンをフォーム上部ヘッダーへ移動した。スクロールせずに保存操作へ到達できる。
- 保存処理、保存中表示、入力不能時の無効化、`Command + Return`ショートカットは維持した。編集時の削除ボタンは誤操作を避けるためフォーム下部に残した。
- `swift build`、`./script/build_and_run.sh --verify`、`--verify-panel-layout` 63ケース、`git diff --check`が成功した。Computer Useではホバー専用ウィンドウのフォームをアクセシビリティ経由で開けなかったため、実画面の目視readbackは未確認。詳細: `progress/2026-07/2026-07-29_hover-pocket-calendar-save-button.md`。

## 2026-07-28 Mac Global Weather Locations

- Calendar天気の地点設定を、現在地、世界の都市・郵便番号検索、日本47都道府県の簡易選択へ拡張した。既存の都道府県コードは同じ代表地点へ自動移行する。
- Open-Meteo Geocoding API、地点別`timezone=auto`、高精度座標、自動 / ℃ / ℉、地点・単位別キャッシュを追加した。Core Locationは「現在地を使用」を押した時だけ単発取得する。
- `swift build`、63 panel layout、calculator、clipboard、bundle起動、位置情報説明文、codesignが成功した。実Settingsのアクセシビリティreadbackで福岡、現在地、都市・郵便番号検索、都道府県、温度単位を確認した。
- weather verifierは東京とロンドンの実API取得を一度通過した。最終再実行時はOpen-Meteoの無料Forecast / Statusホストだけが接続タイムアウトし、Geocoding / 公式サイト / customer APIホストは到達できたため、外部側の一時障害として記録した。保存済み予報フォールバックは維持している。
- 現在地の実座標取得は位置情報許可を自動承認せず未実施。Windows版と公開配信は未変更。詳細: `progress/2026-07/2026-07-28_hover-pocket-global-weather-locations.md`。

## 2026-07-28 Mac Build 150 Release

- Calendarの日本47都道府県天気、当日＋7日予報、週間行の整列、上段予定詳細・編集スクロール、天候別SF Symbolsモーションを含む機能commit `96d11ce`までの5 commitを`origin/main`へpushし、local / origin SHA一致を確認した。
- macOS build `150`をDeveloper ID Application署名とhardened runtimeで作成した。Apple公証submission `e0430c08-b7da-457f-ab3f-94afd8011358`は`Accepted`。staple、`codesign`、`stapler validate`、Gatekeeper、ZIP展開後の再検証に合格した。
- GitHub Release [`v0.1.0-150`](https://github.com/shotaro311/hover-pocket/releases/tag/v0.1.0-150)をGitHub Latestとして公開し、macOS専用`macos-latest`の手動インストールZIPとappcastをbuild 150へ同期した。tagは機能commit `96d11ce`を指す。
- 匿名公開URLから再取得したZIPのSHA-256 `507fe20a598794588f845d29170c904f4db82f4b1f301924b0ddb08caf2364e0`はローカルと一致した。versioned / stable appcastは同一SHA、`sparkle:version=150`、同じversioned ZIP URL、88文字のEdDSA署名を返した。
- 公開ZIPの展開後アプリは`0.1.0 (150)`、macOS専用feed URL、Developer ID、公証staple、Gatekeeper、実API weather verifierへ合格した。Windows `win-v0.2.3`は8 asset・target commit `7bfbee4`のまま不変。

## 2026-07-28 Mac Calendar Weather

- Calendarの下段全幅を天気エリアへ変更し、上段とは区切り線で分離した。下段左側に当日の天気、右側に拡大した今後7日間の曜日・天気・最高/最低・降水確率を配置し、Small / Medium / Largeで`58 / 67 / 122pt`へ適応する。
- Calendar表示時に本日のSF Symbolから週間7個へ70ms間隔で続く一回限りの出現モーションを追加した。本日のアイコンはmacOS 15以上で、晴れをRotate、晴れ時々曇りを雲固定・太陽のみRotate、曇り・霧をBreathe、雨をVariable Color、雪をWiggle、雷をPulseで約5秒だけ動かす。macOS 14はPulse / Variable Colorへ戻り、Reduce Motion有効時は即時表示する。
- 週間7列を上揃えにし、SF Symbolを固定高さの枠へ収めた。晴れ・曇り・雨などアイコン固有の寸法が違っても、曜日・アイコン・気温・降水確率のY位置が揃う。
- 高さが短くなった上段右側は予定詳細・予定編集を縦スクロール化し、長い予定一覧や編集フォームが天気エリアへ重ならないようにした。
- Settingsへ日本47都道府県の表示地域pickerを追加した。保存値は都道府県コード（JIS X 0401）、初期値は東京都`13`、予報地点は都道府県庁所在地付近。Macの位置情報、APIキー、秘密情報は使わない。
- Open-Meteoから`Asia/Tokyo`の当日＋7日を取得し、地域単位のローカルキャッシュ、保存済み予報の警告付きオフライン表示、キャッシュなし時の再試行、画面内の帰属リンクを実装した。無料APIの非商用条件と商用化時の移行要件をREADME / requirementsへ記録した。
- `swift build`、実APIを使う`--verify-weather --render-weather-preview`、地域設定save/readback、オフラインcache readback、天候別6プリセット・macOS 14フォールバック・5秒設定、週間行の固定配置、`--verify-panel-layout` 63ケース、`./script/build_and_run.sh --verify`、bundle内weather verifier、codesign、`git diff --check`が成功した。`swift test`はPackageにtest targetがないため`no tests found`で、専用verifierを検証経路とした。生成appは期待pathの1 processで起動した。
- SwiftUI component画像`dist/verification/calendar-weather-preview.png`と、起動したLargeパネルの画面合成画像`dist/verification/calendar-panel-layout.png`で、月グリッド・予定3件・区切り線・下段天気の表示欠けや重なりがないことを確認した。Windows版は未変更でparity残件。詳細: `progress/2026-07/2026-07-28_hover-pocket-calendar-weather.md`。
- 実アプリの120fps録画`dist/verification/calendar-weather-motion.mov`で、本日→週間の順序、8個の最終表示維持、常時ループなしをフレーム確認した。
- 実アプリの8.9秒録画`dist/verification/calendar-weather-modern-motion.mov`で、本日の「晴れ時々くもり」は雲が固定されたまま太陽の光線だけが回転し、約5秒後に停止することを確認した。停止後の7.5秒・8.0秒・8.5秒フレームは画像ハッシュが完全一致した。

## 2026-07-26 Windows 0.2.3 Public Beta Release

- exact main `7bfbee4`をtargetに、GitHub Release `win-v0.2.3`を`draft=false`、`prerelease=false`、`latest=false`で公開した。8 assetのGitHub API size / digest、匿名公開URL、feed 0.2.3、unsigned manifest、checksum 7件を別経路でreadbackし、全件一致した。
- Debug / Release buildはwarnings 0 / errors 0。全12 JS、Release重要verifier、`release-config`はexit 0。OAuth metadataはprocess内注入で`present-and-matched`、channelは`win`、ProductVersionはexact mainを含む。
- 実機baselineのアプリ0.2.2 / ARP 0.2.1から、公開nupkgを実install rootのVelopack 1.2.0経路で検出・download・apply / restartした。更新後はcurrent / root / process / locatorが0.2.3、ARP両viewが0.2.3、InstallLocationと静的valueは保持、一時test keyは0。
- 更新後のself-healは両viewとも`AlreadyCurrent`でno-op。Velopack applyが`InstallDate` / `EstimatedSize`だけをinstall metadataとして更新した。インストール済み0.2.3のControls / 実WebView2 UI verifierはexit 0、2回目の更新確認はup-to-date。
- `--verify calendar-live`は既存credentialでCalendar 6件 / event 91件をread-only取得してexit 0。予定の作成・更新・削除は行っていない。
- GitHub LatestはmacOS `v0.1.0-131`、appcastはSparkle 131 / SHA-256 `b66fe0cc0d65cef699992cf7998a35831c5d340cc59c9ce2474f599fe8e56655`で公開前から不変。詳細: `progress/2026-07/2026-07-26_hover-pocket-windows-0.2.3-release.md`。

## 2026-07-26 Windows 0.2.3 ARP DisplayVersion Repair Candidate

- 0.2.2実update後にARP `DisplayVersion`だけ0.2.1へ残った事象へ、通常再起動processでのself-healを追加した。`VelopackLocator.Current`が示す実インストールrootと既存`HoverPocketWin` keyの`InstallLocation`が一致する場合だけ、Registry64/Registry32の`DisplayVersion`を現在versionへ更新する。
- portable、非インストール、keyなし、path mismatch、例外、verify、second-instance probeではproduction ARPを変更しない。UpdaterVerifierの一時test keyでstale 0.2.2→0.2.3、path mismatch no-op、他value維持、cleanupをDebug / Releaseともに確認した。
- Debug / Release buildはwarnings 0 / errors 0。Debug主要12 verifier、Release重要6 verifier、全12 JSの`node --check`、`git diff --check`はすべてexit 0。
- OAuth値をprocess内だけで注入して0.2.3 candidateを生成した。`release-config`は0.2.3・Release・OAuth metadata一致・channel `win`でexit 0、nupkg / Portable内部version、feed、unsigned manifest、checksum 7件も一致した。GitHub Release作成・asset uploadは行っていない。
- インストール済み0.2.2とARP 0.2.1は上書きせず保持した。残るgateは0.2.3公開後の実update apply/restartと、ARP `DisplayVersion`および他value維持のreadback。詳細: `progress/2026-07/2026-07-26_hover-pocket-windows-0.2.3-arp-fix.md`。

## 2026-07-26 Windows 0.2.2 Release Candidate Verification

- `origin/codex/windows-0.2.2-release`をtrackingするローカルbranchへ、cleanな状態からswitchした。開始時のlocal / origin / GitHub SHAは`4873e19`で一致し、Windowsローカル`main`とrecovery branchは動かしていない。
- Release候補の実アカウントread-only gateとして`--verify calendar-live`を追加し、予定内容を出さずCalendar / event件数だけを返すようにした。commit `df4c652`を同branchへ通常pushし、origin SHA一致をreadbackした。
- Debug / Release buildは最終的にwarnings 0 / errors 0。Debugの指定12 verifierとReleaseの重要6 verifier、全12 JSの`node --check`、`git diff --check`はすべてexit 0。最初のDebug buildだけは正本Debugプロセスのfile lockで失敗し、該当プロセスだけを終了して再実行後に成功した。
- process内だけでOAuth設定を注入して`publish_release.ps1`を実行し、0.2.2のSetup / Portable / nupkg / Windows feed / manifest / checksumを生成した。`release-config`は0.2.2・Release・OAuth metadata一致・channel `win`でexit 0、feed / manifest readbackとchecksum 7件も一致した。成果物は0.2.x方針どおり未署名で、GitHub Release作成・asset uploadは行っていない。
- Portable Release候補を別processで2回起動し、既存Credential Manager資格情報によるCalendar refresh / readがともにexit 0。Calendar 6件、event 91件で一致し、予定の作成・更新・削除は行っていない。インストール済み0.2.1は実行ファイル2件・uninstall entry 1件・version 0.2.1のまま保持した。
- 残件は、requirementsの現行配布署名必須記述とREADME / manifestの0.2.x未署名方針の不一致、公開後にのみ可能な0.2.1→0.2.2 update apply / restart、端末ポリシーに拒否されたTemp展開物の後片付け。詳細: `progress/2026-07/2026-07-26_hover-pocket-windows-0.2.2-release-candidate.md`。

## 2026-07-24 Mac Build 131 Release

- commit `83a7e23`（ホバー入口の自動復旧＋パネル開始位置のずれ修正）を `origin/main` へpushし、macOS build `131` を配信した。tag `v0.1.0-131` は `83a7e23` を指す。
- Apple公証 submission `ae7f4e7e-aed6-41e2-9d60-22af75c644aa` は `Accepted`。Developer ID署名、staple、Gatekeeper評価に合格したZIPをGitHub Release `v0.1.0-131` とmacOS専用 `macos-latest` へ公開し、GitHub Latestもbuild `131` へ更新した。
- 公開URLから再取得したZIPのSHA-256は `97c4819fa5c9a442e72334b12530ad2be02c24218397fc96aff01fb4561dd79c` でローカル成果物と一致した。`macos-latest` の手動インストール用 `HoverPocket-macOS-app.zip` も同一ハッシュだった。
- 展開後の `CFBundleVersion=131`、`CFBundleShortVersionString=0.1.0`、`SUFeedURL=https://github.com/shotaro311/hover-pocket/releases/download/macos-latest/appcast.xml`、`codesign --verify --deep --strict`、`stapler validate`、`spctl --assess` を確認した。
- macOS専用appcastは `sparkle:version=131` とversioned ZIP URLを返した。**初回取得はCDNキャッシュで127を返したため、`Cache-Control: no-cache` とクエリ付きで再取得して確認した。** 配信直後のfeed確認では同じ注意が必要。
- rollback手順: `gh release edit v0.1.0-127 --latest` でLatestを戻し、`v0.1.0-127` のassetから `appcast.xml` と `HoverPocket-macOS-app.zip` を `macos-latest` へ `gh release upload macos-latest ... --clobber` で再アップロードする。これでSparkleクライアントは127へ戻る。

## 2026-07-24 Mac Panel Open Animation Anchor Fix

- 妻のM2 Mac（配布版build 127）で、パネル開閉アニメーションが上部中央からではなく右上部から左へスライドして見える報告に対応した。原因機構は `NSHostingController` の既定 `sizingOptions` で、`HoverPanelShell` の固定frameがウィンドウのmin/maxサイズとして確定し、開始フレーム `collapsedPreview`（72x12）が左上を起点に全幅へ引き伸ばされる。
- プレビュー／アクセス両ウィンドウの `NSHostingController` に `sizingOptions = []` を設定した。寸法制約の明示クリアはプローブで単独無効と分かったため採用していない。
- 未確認事項: **開発機（macOS 26、ノッチなし、miniBar経路）では build 127 の時点で既に症状が再現しない。** 実アプリreadbackで127・修正版とも開始70x12・中心オフセット0だった。確認できたのは「単体プローブで既定設定が中心を304pt右へずらす＝症状を再現する」ことと「修正版に回帰がない」ことのみ。妻のM2 Macでの実機確認が必要。
- `swift build`、`--verify-panel-layout`（63ケース）、`--verify-calculator`、`--verify-clipboard`、`git diff --check` が成功。
- 詳細: `progress/2026-07/2026-07-24_hover-panel-open-anchor.md`

## 2026-07-17 Mac Hover Entry Self-Recovery

- build 127 を3日以上連続稼働した状態で、プロセスと上端のアクセスウィンドウは存在するがホバーしてもプレビューが開かない事象を確認した。アプリ再起動後は同じ公開バイナリで復旧したため、永続設定やOAuth改修ではなく、長時間稼働・スリープ・画面遷移後の入力状態不整合として対策した。
- SwiftUIの `.onHover` に加え、アクセスウィンドウと現在のマウス座標を0.12秒間隔で照合するAppKitフォールバックを追加した。通常のホバー通知が失われてもプレビューを開ける。
- 2秒間隔でアクセスウィンドウの存在、表示状態、スタイル、位置を検査し、不整合時は入口だけを自動再生成する。スリープ復帰、ログインセッション再開、ディスプレイ構成変更時は画面情報が安定するまで即時・0.45秒後・1.4秒後の3段階で再構築する。
- `swift build`、`--verify-panel-layout`（63ケース）、`--verify-calculator`、`--verify-clipboard`、`./script/build_and_run.sh --verify`、`git diff --check`が成功した。通常の `.onHover` を無効化した診断起動でも、カーソルを上端へ移すと680x488のプレビューがオンスクリーンになり、退避後に閉じることをCoreGraphics readbackで確認した。通常起動でも同じ開閉を確認した。
- 公開版build 127、GitHub Release、appcastは変更していない。修正はローカル開発ビルドで検証済みで、正式配布には次buildの署名・公証・release/appcast更新が必要。
- 詳細: `progress/2026-07/2026-07-17_hover-panel-recovery.md`

## 2026-07-15 Google OAuth Review Remediation

- Google OAuth reviewerの追加要求に対応し、公式サイトとプライバシーポリシーの正本を `https://hoverpocket.s-original.com/` へ移した。Cloudflare Worker `hoverpocket-site` のcustom domainとして公開し、ローカルHTMLと公開GET本文のSHA-256一致を確認した。旧 `hoverpocket.shotaromatsumoto.com` は移行用aliasとして維持している。
- 公開ページから現行UIに存在しないAI lane表記を除去し、第三者AIサービス連携はないこと、GoogleユーザーデータをAI/MLモデルの作成・学習・改善へ使わないこと、実験的Apple Foundation Models処理は端末内のみであることを日英で明記した。
- `shotaro.matsu0311@gmail.com` でSearch ConsoleのURL-prefix property `https://hoverpocket.s-original.com/` の所有権をHTMLファイルで自動確認した。Google Auth Platformのhomepage、privacy policy、authorized domainを新URL / `s-original.com` へ更新し、検証センターが引き続き「ブランディングとデータアクセスは現在審査中」と表示することを確認した。
- 審査スレッドへ最終canonical URLの訂正を英語で返信した。送信message IDは `19f65d9ac9d51760`、thread IDは `19f658cbca0ca966`。Gmail connectorで対象アカウント、送信本文、新URL、`SENT`をreadbackした。
- 詳細: `progress/2026-07/2026-07-15_hover-menu-preview.md`

## 2026-07-21 Windows Clipboard Tabs / Calculator Sidebar / Brightness Drag Reliability

- Clipboardを既定の「すべて」と「お気に入り」の2タブへ整理し、両タブでテキスト/画像を中央50:50のsplit viewにした。外部ドラッグボタンを全項目の赤いゴミ箱へ置き換え、画像の解像度表示を時刻へ変更した。全体プレビューは画像をパネル内へcontainし、テキストを選択可能な全文スクロールにした。
- CalculatorはmacOS版と同じ左履歴サイドバーへ変更した。履歴がある時だけ表示し、上部ボタンで開閉、結果の再利用、式の復元、履歴全消去を維持する。実画面で`7+5=12`の履歴サイドバー表示と収まりを確認した。
- BrightnessはDDC/CIの約50ms API特性に対して連続送信が詰まらないよう、WebViewを110msのlatest-only、nativeを100msの最小間隔にした。書き込み失敗時は55ms待機で1回再試行し、それでも失敗した時だけ対象の物理モニターハンドルを開き直す。英語の失敗文を日本語化し、display一覧の横overflowも止めた。
- Debug buildはwarnings 0 / errors 0。`clipboard`、`calc`、`ui-model`、`controls`、`ui` verifierはexit 0。実機`Generic PnP Monitor`で85→77→69を169.3msで連続writeし最終値をreadback、85への復元にも成功した。通常起動は最新Debug TFMの1processをreadbackした。詳細: `progress/2026-07/2026-07-21_hover-pocket-windows-clipboard-calculator-brightness.md`。

## 2026-07-20 Windows Monitorian-style Brightness Control

- 実アプリで「明るさを検出しています。」が残るreadbackを受け、検出完了とControls初期snapshot作成、非表示中のprovider mountが競合して確定値を失う2経路を修正した。最新display結果を独立保持して通常・cached snapshotへ必ず合成し、検出中だけ900ms間隔・最大3回の軽量再確認を行う。UI上の一時状態は「非対応」ではなく「検出中…」と表示する。
- `controls_brightness_detection_race=ok`、`controls_brightness_cached_merge=ok`を追加し、WebView2 UI verifierも一時状態が4.5秒以内に解消しなければ失敗するよう強化した。Debug buildはwarnings 0 / errors 0、Controls実機変更・復元とUI verifierはexit 0。
- Monitorian公式実装を参照し、DDC/CIの物理モニターハンドル、対応方式、raw最小・最大値を検出後に保持する方式へ変更した。輝度変更ごとのdisplay再列挙、capability再取得、全画面readbackを廃止し、対象モニターへ直接書き込んでローカル状態を更新する。
- high-level brightness APIが使えないモニターではVCP luminance `0x10`へfallbackし、一時的なDDC通信エラーだけを1回再試行する。実機の`Generic PnP Monitor`が従来の非対応判定から39%の対応表示へ変わった。
- 応答しないDDC検出はUIから180msで切り離し、完了後にnative eventで表示を更新する。スライダーは60ms間隔のlatest-only送信とし、処理中に古い値を積まず、輝度変更時の音量・メディア再取得も廃止した。
- Debug buildはwarnings 0 / errors 0。実機`--verify controls --change-brightness`で初回応答188.6ms、cached read 0.0ms、直接write 61.1ms、39→40→39の実readbackと復元に成功した。`--verify ui`もexit 0。詳細: `progress/2026-07/2026-07-20_hover-pocket-windows-monitorian-brightness.md`。

## 2026-07-20 Windows Sticky Actions / Timer Layout / Controls Performance

- 付箋編集の右上操作をarchive / trash / saveのSVGアイコンへ変更し、淡色カード上で判別できる青・赤・緑の高コントラスト背景、境界線、focus表示を追加した。削除はbackspace記号からゴミ箱マークへ置き換えた。
- Timerは実行中とプリセットを全幅、通常TimerとPomodoroを必要幅に応じた左右カードとし、小幅では1列に戻るresponsive layoutへ変更した。時間バーの`input`でbridge更新とDOM全置換を繰り返さず、ドラッグ中は数値表示だけを更新し、操作完了時に保存する。空のプリセット欄はMac版と同様に非表示にした。
- ControlsはJavaScript側の5秒pollingを廃止してnative event + 10秒fallbackに一本化。750ms snapshot cacheと15秒brightness cacheを追加した。media eventは90msで合流し、artworkは曲情報が変わるまで再利用する。Windows Graphics Captureのsoftware JPEG / Base64変換は最新frame 1枚のみ、最大10fpsに制限した。timeline更新だけでmedia canvasを再生成しない。
- Debug buildはwarnings 0 / errors 0。`sticky`、`timer`、`controls`、`ui-model`、`ui`はすべてexit 0。UI verifierでControlsの同一DOM refresh、Timerの横overflowなし、duration input DOM維持を検査した。実機はmedia sessionなしのため、再生中live previewのCPU実測は未実施。詳細: `progress/2026-07/2026-07-20_hover-pocket-windows-sticky-timer-controls.md`。

## 2026-07-18 Windows Hover / Text Input / Clipboard Flicker / Calendar UI

- 最大化した通常ウィンドウを全画面表示と誤判定して上端ホバーを抑止していたため、`IsZoomed` を使って最大化を除外し、画面全体を覆うボーダーレス表示だけを抑止するようにした。実カーソルを `2560x1440` 主画面の上端中央へ移動したreadbackで、最大化中でもpanelが `940,9,1620,497` に開き、上端を離れると閉じることを確認した。
- panelはホバー中の非アクティブ表示を維持し、panel内をクリックした時とテキスト入力開始時だけ `WS_EX_NOACTIVATE` を外してkeyboard focusを受ける。編集終了・provider切替・panel closeではstyleを復元する。live Win32 probeで `MA_ACTIVATE=1`、入力中のno-activate解除、close後の復元をreadbackした。
- provider iconをstate更新ごとに全再生成していた経路を、同じ構成では同一DOM nodeを再利用する方式へ変更し、hover選択要求も直列・最新値へ集約した。既存Clipboard root / unchanged refresh維持と合わせ、clipboard icon上の微小移動でmouseenterと再生成が循環しないようにした。
- Windows CalendarをmacOS `GoogleCalendarPreviewView`と同じ左右2paneへ変更した。小サイズ248px、中・大282pxの月表示、42日grid、各日最大3色dot、縦divider、右側の日付・更新時刻・色bar付き予定行へ揃え、接続/setup/editor状態は維持した。
- 最終検証はDebug build warnings 0 / errors 0、`--verify shell` 25 cycle、`sticky`、`clipboard`、`calendar`、`ui-model`、`settings`、`ui`がすべてexit 0。通常起動はPID `41980`の1process、期待Debug path、`Responding=True`をreadbackした。詳細: `progress/2026-07/2026-07-18_hover-pocket-windows-hover-input-calendar.md`。

## 2026-07-18 Windows Google Calendar Login Diagnosis

- 実際に稼働していたのはインストール先ではなく、正本cloneのDebug `HoverPocket.Shell.exe` 0.2.1.0だった。実assemblyにGoogle OAuth client metadataはなく、`%APPDATA%\HoverPocket\oauth.json`とCredential ManagerのHoverPocket refresh tokenも存在しないため、ログイン不能の原因は`missing_configuration`で確定した。
- 現行コードと一時copyの`--verify calendar`は、承認済み2 scope、S256 PKCE、state、動的`127.0.0.1` loopback、Credential Manager、request builder、read-only guardを通過した。コード修正ではなく、承認済みprojectのWindows Desktop OAuth clientを次のWindows build / releaseへ安全に設定する必要がある。
- Windows上には利用可能なclient設定、gcloud session、GitHub Actions variable / secretがなく、Chromeの既存Cloud Console sessionも指定対象アカウントではなかった。アカウント切替、MFA/利用規約操作、同意、token取得、Calendar read/writeは行わず停止した。詳細: `progress/2026-07/2026-07-18_hover-pocket-windows-calendar-login-diagnosis.md`。
- 再確認でもOAuth設定は未配置だった。missing-configuration setup cardにはJSON配置先はあったが再起動案内がなかったため、配置後にHoverPocketを終了・再起動する手順を日英で追加し、`--verify calendar`へ配置先と再起動案内の検査を追加した。一時copyのbuild、calendar、ui verifierはすべてexit 0。設定不足のため実アカウントE2Eはblockedのまま。
- 指定対象アカウントでGoogle Cloud Consoleの`hoverpocket` projectをreadbackしたが、既存OAuth clientはmacOS用iOS client 1件だけでDesktop appは0件だった。新規client作成は禁止されているため、JSON取得・配置、アプリ再起動、同意、Calendar read / refresh / reconnectは実施せずblocked。client ID / secret / JSON / tokenは出力していない。
- ユーザー承認後、対象アカウントと`hoverpocket` projectを再確認し、Desktop app `HoverPocket Windows`を1件作成して成功ダイアログをreadbackした。作成後にChrome ExtensionのCloud Console操作が連続timeoutとなり、DownloadsにもJSONがないため、重複作成せずclient詳細画面での手動JSON download待ち。oauth.json配置、アプリ再起動、同意、Calendar E2E、審査status確認は未実施。
- 手動downloadされたDesktop OAuth JSONを構造検査して`%APPDATA%\HoverPocket\oauth.json`へatomic配置し、Downloads原本を保持した。指定対象アカウントだけで初回同意とCalendar readに成功し、Credential Manager保存、Debug本体再起動後のrefresh/read、切断によるcredential消失、再同意・再接続、再起動後readまでexit 0で確認した。Google Auth Platformは同じ対象アカウント・`hoverpocket` projectでbranding / data accessとも検証済み表示を維持し、再審査要求は表示されなかった。正式Windows artifactへの安全なclient設定注入は未実施。
- 現行作業ツリーをWindows Debugとして再ビルドし、warnings 0 / errors 0を確認した。旧`net10.0-windows`プロセスを終了し、生成直後の`net10.0-windows10.0.22621.0\HoverPocket.Shell.exe`へ切り替えた。再起動後は1プロセスのみ、期待path、`Responding=True`をreadbackした。

## 2026-07-17 Windows Hover Self-Recovery and OAuth Audit

- 既存の120ms pointer pollingを維持し、約2秒ごとのaccess surface / panel health checkを追加した。HWND、WPF/native visibility、`WS_EX_NOACTIVATE` / `WS_EX_TOOLWINDOW` / `WS_EX_TOPMOST`、期待frameを検査し、修復可能な異常は同じwindowへ再適用、無効HWNDだけを再生成する。panel再生成時は既存`PanelBridgeController`とprovider stateを維持する。
- display / DPI change、Power Resume、session unlock / console connect / remote connectで、pollingとhealth timerを再始動し、即時・450ms・1.4秒後の3段階recoveryを実行する。Disposeではtimer、予約task、SystemEvents、HWND hooks、WebView bridge attachmentを解除する。
- 一時copyで`dotnet build`、`--verify shell`、`--verify display`、`--verify calendar`がexit 0。shell verifierはpolling-only open、hidden / 位置ずれ / style欠落の修復、window再生成、3段階scheduler、25回open/closeを通過した。実カーソルreadback中にcloseとhealth checkの競合を検出して修正し、最終GUI再試行は全画面抑止またはタイミングの影響でopenを再現できなかったため、最終の実GUI open/closeは未確定として残す。
- Windows OAuthコードは承認scope 2件、S256 PKCE、state、動的`127.0.0.1` loopback、offline refresh token、Credential Manager、再接続判定に対応済み。現在インストール済み0.2.1と公開`win-v0.2.1`の実assemblyにはOAuth metadataがなく、ローカル`oauth.json`と本番Credential Manager資格情報もないため、現行配布物のログインは未対応。実アカウントE2Eは外部操作を避けて未実施。詳細: `progress/2026-07/2026-07-17_hover-pocket-windows-recovery-oauth-audit.md`。

## 2026-07-13 Mac Build 127 Release

- メディア操作の応答性改善、前後トラック操作、ScreenCaptureKit 30fpsライブプレビュー、取得不能時のサムネイルフォールバックを含むcommit `01fb33d`を`origin/main`へpushし、macOS build `127`を配信した。
- Apple公証submission `453cc3ff-3033-4d43-b544-8d457c5d8508`は`Accepted`。Developer ID署名、staple、Gatekeeper評価に合格したZIPをGitHub Release `v0.1.0-127`とmacOS専用`macos-latest`へ公開し、GitHub Latestもbuild `127`へ更新した。
- 公開URLから再取得したZIPのSHA-256は`6dda40d9b9d2012b80f2e25398131b2fa1c265a43cc3f982ada58cb3f515056c`でローカル成果物と一致した。展開後の`CFBundleVersion=127`、`CFBundleShortVersionString=0.1.0`、`SUFeedURL=https://github.com/shotaro311/hover-pocket/releases/download/macos-latest/appcast.xml`、`codesign`、`stapler validate`、`spctl`を確認した。
- macOS専用appcastとGitHub Latest経由のlegacy appcastは、どちらも`version=127`とversioned ZIP URLを返した。tag `v0.1.0-127`はcommit `01fb33d`を指し、最終の`HEAD...origin/main`は`0/0`だった。

## 2026-07-13 Mac Media Live Preview

- Controls のメディア画像を、0.75秒ごとの `SCScreenshotManager` 静止画取得から、ScreenCaptureKit `SCStream` の392×220・30fps連続キャプチャへ置き換えた。
- `CMSampleBuffer` の IOSurface を小さな `NSViewRepresentable` / CALayer bridge へ直接渡し、NSImage変換を廃止した。描画待ちフレームは最新1枚へ集約し、UI負荷時に古いフレームが溜まらないようにした。
- アートワーク／プレースホルダーを常にライブ層の背面へ置き、画面収録未許可、window IDなし、対象window解決失敗、stream開始失敗、初回2秒以内のframe未到達、stream停止時はライブ層を透明化して自動フォールバックする。
- 画面収録権限は従来どおりpreflightのみで、Controlsの受動表示から許可ダイアログを再要求しない。ライブcaptureはControls表示中だけ起動し、view破棄時に停止する。
- 署名済みアプリのGUIでYouTubeプレビュー表示を確認。`--verify-media --toggle-playback --verify-live-preview` は0.7秒で完全frame 22枚、`media_live_preview_mode=live`、`media_toggle_verified=true`、`media_verify=ok`。`--verify-live-preview-fallback` は `fallback_no_window`、`media_live_preview_fallback=true`、`media_verify=ok`。

## 2026-07-13 Mac Media Control Responsiveness and Track Navigation

- Controls の常駐 mediaremote-adapter loop が受け付ける stdin コマンド経路を利用し、再生/停止とシークのたびに別の perl プロセスを起動していた遅延・取りこぼしを解消した。常駐 stream が使えない場合は既存 one-shot / MediaRemote fallback を維持する。
- 再生/停止は pipe への書き込み完了ではなく、media stream から期待した実状態が返った時点で成功確定する。通知が欠けた場合は 1.5 秒後に readback して楽観表示と pending 状態を復旧する。
- メディア操作列に前のトラック、次のトラックのボタンを追加した。既存の冒頭へ戻るボタンは `arrow.counterclockwise` に変更し、前のトラックとのアイコン重複を避けた。
- 各メディアボタンのクリック領域を 32pt、主ボタンを 34pt へ拡大し、透明部分を含む矩形全体を hit-test 対象にした。
- 検証は `swift build`、`git diff --check`、`./script/build_and_run.sh --verify`、`--verify-panel-layout` が成功。`--verify-media --toggle-playback` は `media_toggle_transport=adapter_stream`、`media_toggle_verified=true`、`media_verify=ok` を返し、再生状態を元へ復元した。

## 2026-07-12 Google OAuth Verification Submitted

- Uploaded the final OAuth review recording to YouTube as unlisted: `https://youtu.be/swDXmcJxJrE` (`HoverPocket Google OAuth Verification Demo`). YouTube readback confirmed the 1:04 video, unlisted selection, and completed copyright/community-guidelines checks with no issues detected. Anonymous HTTP readback returned `200` and the expected video title.
- Confirmed Search Console still reports `shotaro.matsu0311@gmail.com` as a verified owner of the exact URL-prefix property `https://shotaro311.github.io/`. Updated the Google Auth Platform homepage to the actual app page `https://shotaro311.github.io/hover-pocket/`; homepage and privacy-policy URLs both returned HTTP `200`.
- Google Auth's automated branding check continued to report the GitHub Pages homepage as unregistered despite the Search Console ownership readback. Continued through the `detected issue is incorrect` manual-review path and added the ownership evidence to the submission details.
- Saved the combined justification for `calendar.events` and `calendar.calendarlist.readonly`, the YouTube demo URL, and the supplemental ownership/project information. Submitted the verification questionnaire with HoverPocket classified as public, external, production-ready software rather than personal, internal, test/staging, or a WordPress SMTP plugin.
- Final Google Cloud readback: Verification Center displays `Branding and data access are currently under review` for project `hoverpocket`.
- Created active automation `hoverpocket-oauth` (`HoverPocket OAuth審査メール監視`) to check `shotaro.matsu0311@gmail.com` twice daily at 09:00 and 18:00 JST. It reports only new OAuth-review mail, excludes the ordinary Google-account access security notification, and does not send, archive, delete, label, or mark messages read.
- Initial Gmail readback found only the ordinary `HoverPocket` Google-account access security notification from 2026-07-12 12:32; no verification-submission or reviewer-response mail was present yet.

## 2026-07-12 Google OAuth Review Video Final Edit

- Reviewed `/Users/shotaro/Downloads/画面収録 2026-07-12 12.31.26.mov` for the Google OAuth verification demo. The original is 83.51s, 3024x1964, H.264, and has no audio stream.
- Rebuilt the final from the two video materials currently remaining in Downloads. The original opening now remains from 0:00, only the Japanese OAuth consent section is replaced by the English consent section from `/Users/shotaro/Downloads/画面収録 2026-07-12 12.46.52.mov`, and the original Calendar create/delete flow resumes afterward.
- Created `/Users/shotaro/Downloads/HoverPocket-Google-OAuth-verification-final.mov` with no blur or mosaic processing, as requested.
- Verification passed: full decode produced no warnings; `ffprobe` reports 63.90s, 3024x1928, H.264, yuv420p, 30fps, no audio. Full contact-sheet and targeted-frame review confirmed the restored opening, English consent and both scopes, both replacement boundaries, Calendar operations, completed event deletion, and an ending before the unrelated article card.
- Submission caveat: the source does not show clicking the final OAuth `Continue` button. It transitions from selected English scopes into HoverPocket's connected state, so Google may request a retake under the end-to-end OAuth grant-flow requirement.

## 2026-07-10 Windows Clipboard Flicker Fix

- Clipboard表示のちらつきは、同じproviderのstate更新でもprovider DOMを全削除し、Clipboard rootを再生成して登場animationを再発火していたことが原因だった。
- provider id / languageが同じ場合はmountを維持し、登場animationをprovider切替時だけcontainerへ適用した。Clipboardはcached stateを即時表示し、同じstate signatureのrefreshではDOMを置換しない。scroll位置維持、refresh合流、選択済みproviderのno-opも追加した。
- Debug `--verify ui` 10回連続、Release `--verify ui` 5回連続、Clipboard verifier、Release shell 25 cycleがすべてexit code 0。最終Release shellは20 frames / 最大gap 20.1ms。`0.2.1`ローカル配布物を再生成したが未署名・未公開。詳細: `progress/2026-07/2026-07-10_hover-pocket-windows-clipboard-flicker.md`。

## 2026-07-10 Windows Controls, Settings, and Smooth Motion

- Windows 版から Mirror / Microphone を除外し、macOS 版は変更しない方針を requirements に反映した。
- Windows Controls provider を追加した。Core Audio の音量・ミュート、WMI / DDC/CI の輝度、Windows system media session の Now Playing・再生/停止・シーク・再生速度に対応し、各APIの遅延・非対応はタイムアウト付きで個別に fallbackする。
- Settings に表示先、provider復元方式、固定provider、上端ハンドル B / C / None、ハンドル横幅、全画面抑止、Sticky grid、表示先リセット、データフォルダー導線を追加した。実ハンドルは文字ではなくmacOS相当のchevron / pocket glyphを描画する。
- パネル開閉・リサイズを描画タイミング同期、WebView snapshot morph / crossfade、反転可能な animationへ変更し、通常時のWebView2 GPUを有効化した。Debugの最終closeは18 frames / 最大gap 23.6ms、Releaseは18 frames / 最大gap 26.1ms。open/close 25 cycle、WebView2 Controls 3領域の実描画・収まり、Debug全verifier、Releaseのsettings/controls/ui/shellがすべてexit code 0。
- `publish_release.ps1` で `0.2.1` のSetup / Portable / Velopack feedをローカル生成した。未署名で、GitHub公開は未実施。詳細: `progress/2026-07/2026-07-10_hover-pocket-windows-controls-motion.md`。

## 2026-07-06 Windows Build 124 Clipboard and Calculator Parity

- Added Windows Clipboard parity for macOS build 124: `Text` / `Images` / `Favorites` tabs, star favorite toggles for text and image items, favorite-preserving clear, explicit favorite deletion from the Favorites tab, saved image file deletion on explicit image removal, and full-panel text/image preview. Card click now opens preview; copy stays on the copy icon/button. Existing `%APPDATA%\HoverPocket\clipboard\history.json` entries without `favorite` fields load as `favorite=false`.
- Added Windows Calculator JIS keyboard parity and Mac calculator follow-up parity: `;` maps to `+`, `:` maps to `×`, plain `8` remains numeric, continuous expressions are evaluated on final equals with precedence (`6+5+9/2+3-5=` -> `13.5`), pending expressions are visible, and a history clear action is available. History result click still inputs only the result value, while restore returns to the captured calculation state.
- Removed the AI command lane from the normal Windows panel UI and set Windows panel metrics so visible panel height no longer includes the deferred AI lane.
- Verification passed: `node --check` for `windows\ui\providers\clipboard\clipboard.js`, `windows\ui\providers\calculator\calculator.js`, and `windows\ui\js\app.js`; `dotnet build windows\HoverPocket.Windows.sln --nologo -p:NuGetAudit=false`; `dotnet run --no-build --project windows\src\HoverPocket.Shell\HoverPocket.Shell.csproj -- --verify calc`; `--verify clipboard`; `--verify ui-model`; `--verify updater`; and `git diff --check`. Details: `progress/2026-07/2026-07-06_windows-build124-parity.md`.
- No Windows release was created. Windows feed/updater code was not changed; `--verify updater` remains green. Hands-on WebView2 Clipboard/Calculator UI confirmation is still pending.

## 2026-07-06 Mac Calculator JIS Keyboard Shortcuts

- Added Japanese keyboard-friendly Calculator operator input. On JIS keyboards, the unshifted `;` key now inputs `+`, and the unshifted `:` key now inputs `×`, so addition and multiplication no longer require Shift for those physical keys.
- The mapping is applied in the SwiftUI key handler, keyCode fallback, Calculator expression parser, and `--verify-calculator` sequence parser. Existing `+`, `*`, `×`, numpad operators, Enter, Escape, and Backspace behavior remains intact.
- Verification passed: `swift build`, `.build/debug/HoverPocket --verify-calculator`, `--calculator-sequence '5;6:2='` producing `17`, `.build/debug/HoverPocket --verify-clipboard`, `.build/debug/HoverPocket --verify-panel-layout`, and `git diff --check`.
- Released build `124` as notarized/stapled macOS ZIP including the Clipboard favorites/full-preview work and JIS Calculator keyboard fix. `notarytool` submission `f8bac523-7bf7-4612-ad77-e2d9f9506bf6` returned `Accepted`; GitHub Release `v0.1.0-124` is GitHub Latest and `macos-latest` assets now point to build `124`. Remote readback confirmed stable and legacy appcasts both report `sparkle:version=124`, stable ZIP SHA256 `cd951f79b2e10826022f9231f105b48c1d98cb523f6b5fe36b8f955cede5ef89`, extracted app `CFBundleVersion=124`, macOS feed URL, and `codesign` / `stapler validate` / `spctl`.

## 2026-07-06 Mac Clipboard Favorites and Full Preview

- Updated macOS Clipboard from a fixed text/image split into `Text` / `Images` / `Favorites` tabs. Text and image cards now have star buttons; favorite items remain visible in their original tabs and are collected in the Favorites tab.
- Changed Clipboard clear behavior so it removes only non-favorite history. Favorite text/image items survive clear; favorite-tab trash buttons delete those favorite items explicitly, including image files.
- Added full-panel preview for text and images. Clicking a text or image card opens an expanded preview inside the panel; clicking again or the close icon dismisses it. Long text previews are scrollable.
- Added `--verify-clipboard` with temp-storage coverage for favorite preservation, favorite image deletion, non-favorite image cleanup, and legacy JSON decode defaults.
- Verification passed: `swift build`, `.build/debug/HoverPocket --verify-clipboard`, `.build/debug/HoverPocket --verify-panel-layout`, `.build/debug/HoverPocket --verify-calculator`, `git diff --check`, and `./script/build_and_run.sh --verify`. Clipboard verifier readback: favorite text/image after clear `1/1`, regular image removed `true`, legacy decode default favorite `true`.

## 2026-07-06 Mac Calculator Responsive Panel Layout

- Fixed Calculator layout breakage when switching panel size. The Calculator now derives sidebar width, display height, keypad height, spacing, and font sizes from the available provider area, so Small / Medium / Large keep the history sidebar, expression display, and keypad inside the panel.
- Added `--verify-panel-layout`, which mounts all built-in providers across Small / Medium / Large and panel text size Small / Medium / Large. The verifier also checks Calculator with history visible against the available content height.
- Verification passed: `swift build`, `.build/debug/HoverPocket --verify-panel-layout`, `.build/debug/HoverPocket --verify-calculator`, `--calculator-sequence '6+5+9/2+3-5='`, `git diff --check`, and `./script/build_and_run.sh --verify`. Layout readback: 63 provider cases, Calculator `small=310.0/317.0`, `medium=359.0/375.0`, `large=428.0/433.0`, all `fits:true`.
- Released build `122` as notarized/stapled macOS ZIP. `notarytool` submission `84ea8472-6967-44a0-aa01-ddcf277c4836` returned `Accepted`; GitHub Release `v0.1.0-122` is GitHub Latest and `macos-latest` assets now point to build `122`. Remote readback confirmed stable and legacy appcasts both report `sparkle:version=122`, stable ZIP SHA256 `2ed3b4ae8865414a54d2ae3a84d1352c7e0303ec7cf2d7c99564ca1982b40c6b`, extracted app `CFBundleVersion=122`, macOS feed URL, and `codesign` / `stapler validate` / `spctl`. LINE-share ZIP copied to `~/Downloads/HoverPocket-macOS-app-122.zip`.

## 2026-07-06 Mac Calculator Continuous Expressions and Clear History

- Added a Calculator history clear action exposed from the left history sidebar header.
- Reworked macOS Calculator operation input so chained expressions stay visible until equals and are evaluated together with standard precedence. Example: `6+5+9/2+3-5=` now produces `13.5`, and the history row keeps `6 + 5 + 9 ÷ 2 + 3 − 5`.
- Verification passed: `swift build`, `.build/debug/HoverPocket --verify-calculator`, targeted calculator sequences for continuous expressions, decimal precedence, backspace editing, divide-by-zero, `git diff --check`, and `./script/build_and_run.sh --verify`. Details: `progress/2026-07/2026-07-06_hover-menu-preview.md`.

## 2026-07-06 Mac Calculator Sidebar and AI Lane Removal

- Updated macOS Calculator so pending operations are visible in the display area (`5 +`, `5 + 6`, and completed expressions), history results click into the input as a single number, and each history row's restore icon inserts the expression itself such as `5 + 6`.
- Moved Calculator history from an inline strip to a left sidebar with a top-left sidebar toggle. Added numpad keycode handling including keypad Enter for equals.
- Removed the AI command lane from the visible macOS panel and restored panel total height to the provider area only. The AI implementation files remain in the repo for later planning, but the app no longer instantiates or renders the lane.
- Verification passed: `swift build`, `.build/debug/HoverPocket --verify-calculator`, `--calculator-sequence '5+6='`, `--calculator-sequence '12+3=+4='`, `git diff --check`, and `./script/build_and_run.sh --verify`. Details: `progress/2026-07/2026-07-06_hover-menu-preview.md`.
- Released build `119` as notarized/stapled macOS ZIP. `notarytool` submission `2983802e-460f-490b-93c8-d0dcab3df943` returned `Accepted`; GitHub Release `v0.1.0-119` is GitHub Latest and `macos-latest` assets now point to build `119`. Remote readback confirmed stable and legacy appcasts both report `sparkle:version=119`, stable ZIP SHA256 `afc547f8b8def559a638483e79e6a8232df48ad18a48c21003aa1a509720b8b4`, extracted app `CFBundleVersion=119`, macOS feed URL, and `codesign` / `stapler validate` / `spctl`. LINE-share ZIP copied to `~/Downloads/HoverPocket-macOS-app-119.zip`.

## 2026-07-06 Mac Sparkle Update Popup Foregrounding

- Updated macOS Sparkle integration so manual update checks from Settings, the menu bar, or the provider header activate HoverPocket and bring Sparkle update/status windows to the front.
- The foregrounding window is bounded to user-initiated checks only; the launch-time update probe still updates the in-panel badge/status without stealing focus.
- Verification passed: `swift build`, `git diff --check`, and `./script/build_and_run.sh --verify`. Details: `progress/2026-07/2026-07-06_hover-menu-preview.md`.
- Released build `117` as notarized/stapled macOS ZIP. `notarytool` submission `715e3a67-4c6f-4bb7-94b5-5970fd6af407` returned `Accepted`; GitHub Release `v0.1.0-117` is GitHub Latest and `macos-latest` assets now point to build `117`. Remote readback confirmed stable and legacy appcasts both report `sparkle:version=117`, stable ZIP SHA256 `b3031f5cfac919a7eff91e3e7023fd96911725353a8a5e4aee9c1d89e6928dae`, extracted app `CFBundleVersion=117`, macOS feed URL, and `codesign` / `stapler validate` / `spctl`.

## 2026-07-06 OAuth Public Verification Console Execution

- Enabled GitHub Pages for `site/` through `.github/workflows/pages.yml`, manually dispatched the workflow after Pages creation, and verified public readback for `https://shotaro311.github.io/hover-pocket/`, `privacy.html`, and `googlea0eda7d7223f8019.html`.
- Completed Search Console ownership verification for both `https://shotaro311.github.io/hover-pocket/` and the root `https://shotaro311.github.io/`. Created the auxiliary public repo `shotaro311/shotaro311.github.io` so the root verification file can remain available.
- Kept the existing Google Cloud project `hoverpocket`: project is active, `shotaro.matsu0311@gmail.com` is a project owner, and no separate Google Cloud project is needed for this app.
- Updated Google Auth Platform: Branding has `HoverPocket`, support/contact email, privacy URL, authorized domain `shotaro311.github.io`, and root homepage URL `https://shotaro311.github.io/` because the original `/hover-pocket/` homepage failed Google's branding ownership check. Audience is External / In production. Data Access is saved with `calendar.calendarlist.readonly` and `calendar.events` only.
- Reached `Prepare for verification`. Final submit remains blocked by Google's required YouTube demo video field; the scope reason text is prepared but cannot be saved in the form until a YouTube video URL is supplied. Details: `progress/2026-07/2026-07-06_hover-menu-preview.md`.

## 2026-07-06 Mac Calculator History and macOS Feed Split

- Updated macOS release packaging so distribution builds embed the macOS-only Sparkle feed `https://github.com/shotaro311/hover-pocket/releases/download/macos-latest/appcast.xml`. `publish_github_release.sh` now marks versioned macOS releases as GitHub Latest for old builds that still read `latest/download/appcast.xml`, and also syncs `HoverPocket-macOS-app.zip` / `appcast.xml` to the stable `macos-latest` release.
- Fixed notch-origin panel expansion by centering the final preview frame on the detected notch center instead of always using screen midpoint. This keeps the collapsed and expanded panel center aligned on notched MacBooks.
- Added Calculator history on macOS: result history rows, result click-to-input, and per-row restore to the captured calculation state. Keyboard handling now reads shifted characters such as `+`, `*`, `%`, and symbolic `×` / `÷`.
- Verification passed: `swift build`, `bash -n` for release scripts, `.build/debug/HoverPocket --verify-calculator` plus chain / percent / divide-by-zero sequences, `git diff --check`, and `./script/build_and_run.sh --verify`. Non-notarized dry-run packaging generated build `111` artifacts with the new `SUFeedURL`.
- Released build `112` as notarized/stapled macOS ZIP. `notarytool` submission `70397200-f50b-4dfb-a0b1-2a51821f7904` returned `Accepted`; versioned release `v0.1.0-112` and stable macOS feed release `macos-latest` are published. Remote readback confirmed `macos-latest/appcast.xml` and legacy `latest/download/appcast.xml` both report `sparkle:version=112`, the stable ZIP SHA256 is `b13fda6a78544fb27c5cb03f1ad67ccd060bfb3028bcd08643d8fca49df86eb2`, extracted app `CFBundleVersion=112`, `SUFeedURL=https://github.com/shotaro311/hover-pocket/releases/download/macos-latest/appcast.xml`, and `codesign` / `stapler validate` / `spctl` all pass.

## 2026-07-06 Windows Calculator History and Feed Separation

- Implemented Windows Calculator keyboard normalization for normal keys, shifted operator input, and numpad-equivalent tokens on both the WebView key handler and C# engine boundary.
- Added Calculator history to the Windows bridge/UI. History is stored chronologically in the C# engine; clicking a history result puts that value into the current input, and the restore button restores display plus accumulator, pending operation, entering-new-value flag, last operation, and last operand.
- Explicitly pinned Windows updates to Velopack channel `win` / `releases.win.json`, added updater verifier metadata checks, and updated Windows release packaging docs/script output so Windows releases use `win-v...` tags with `--latest=false` and read back Windows feed separately from the macOS `macos-latest` appcast.
- Verification completed: `dotnet build windows\HoverPocket.Windows.sln --nologo -p:NuGetAudit=false`, `dotnet run --project windows\src\HoverPocket.Shell\HoverPocket.Shell.csproj -- --verify calc`, `--verify ui-model`, `--verify updater`, `node --check windows/ui/providers/calculator/calculator.js`, Windows feed readback for `win-v0.2.1/releases.win.json`, macOS appcast readback for `macos-latest/appcast.xml`, and `git diff --check`. Details: `progress/2026-07/2026-07-06_windows-calc-history-feed.md`.
- Windows-side commit `e4dcaf3` was pushed to `origin/main` after rebasing on the macOS build `112` log. Final Windows status was clean.

## 2026-07-06 Cross-platform Agent Read Gate

- Added root `AGENTS.md` so Codex and other repo-aware AI agents have a mandatory entrypoint before implementation. It points agents to `progress/progress.md`, `docs/requirement/requirements.md`, and the OS-specific README/script files.
- Added `docs/requirement/requirements.md` section `1.4 Mac / Windows 横断ワークフロー` to keep the existing docs structure instead of introducing a separate `product.md`. It defines OS ownership, shared-spec flow, release feed separation, and readback completion gates.

## 2026-07-06 W14 OAuth Public Pages and User Steps

- Added GitHub Pages-ready static pages under `site/`: `index.html` for the app homepage and `privacy.html` for the Japanese/English privacy policy. The policy reflects the current Windows behavior: Google refresh tokens in Windows Credential Manager, local app data under `%APPDATA%\HoverPocket`, Clipboard Private mode and Clear, Sticky Notes delete/archive distinction, AI lane minimal audit metadata with 90-day pruning, and GitHub Releases as the update source.
- Added `docs/report/20260706-oauth-scope-justification.md` using W13's final scopes: `calendar.events` plus `calendar.calendarlist.readonly`. Legacy `calendar.readonly` is documented only as an accepted existing-token compatibility case, not as a new Cloud Console scope.
- Added `docs/plan/20260706-google-cloud-console-steps.md` with user-run steps for GitHub Pages, Search Console ownership verification, Google Auth Platform Branding/Audience/Data Access, and Prepare for verification. Recommended Pages path is GitHub Actions deploying `site/` because branch publishing supports only `/` or `/docs`. Details: `progress/2026-07/2026-07-06_oauth-docs-w14.md`.

## 2026-07-06 W13 Windows OAuth Review Prep

- Changed Windows Google OAuth configuration loading to prefer build-time embedded `AssemblyMetadata`, then `%APPDATA%\HoverPocket\oauth.json`, then the existing missing-configuration state. `publish_release.ps1` now passes `HOVERPOCKET_GOOGLE_CLIENT_ID` / `HOVERPOCKET_GOOGLE_CLIENT_SECRET` to `dotnet publish` as MSBuild properties without printing values, and `.gitignore` excludes build outputs and local secret JSON.
- Google official Calendar API docs confirm `calendar.events` alone cannot call CalendarList.list. Requested scopes are minimized from `calendar.events` + `calendar.readonly` to `calendar.events` + `calendar.calendarlist.readonly`; legacy stored credentials with `calendar.readonly` remain accepted because Google still authorizes CalendarList.list with that broader scope.
- Verification: `dotnet build windows\HoverPocket.Windows.sln --nologo -p:NuGetAudit=false`, `--verify calendar`, `--verify ui-model`, dummy embedded-property `--verify calendar`, final normal rebuild, and `git diff --check` all completed with exit code 0 and build warnings 0. WebView2 `--verify ui` remains architect desktop-session follow-up. Details: `progress/2026-07/2026-07-06_windows-oauth-w13.md`.

## 2026-07-06 W12 Windows Security Review Fixes

- Fixed security review F-1/F-2/F-3 for the Windows build. DevTools and default WebView2 context menus now enable only in Debug builds or with explicit `--devtools`; Release without the flag disables both. Panel and Settings WebView2 now block navigation outside their virtual hosts and route external `http(s)` URLs to the OS default browser while suppressing all `NewWindowRequested` popups.
- Minimized AI lane audit JSONL to `timestamp` / `action` / `actionType` / `result` / `eventId` / `calendarId`, removed action id, field keys, title, location, notes, command text, and free-form failure reason text, and added 90-day write-time pruning for old daily audit files.
- Verification: `dotnet build windows\HoverPocket.Windows.sln --nologo -p:NuGetAudit=false`, `dotnet build windows\HoverPocket.Windows.sln --nologo -c Release -p:NuGetAudit=false`, `--verify ailane`, `ui-model`, `settings`, `shell`, Release `--verify settings`, and `git diff --check` completed with exit code 0 and build warnings 0. `--verify ui` remains architect desktop-session follow-up because this sandbox cannot launch the WebView2 renderer. Details: `progress/2026-07/2026-07-06_windows-security-w12.md`.

## 2026-07-06 W11 Velopack Windows Updates

- Implemented Windows Phase 2 W11 Velopack updater and release packaging: `VelopackApp.Build().Run()` now runs from `Program.Main` except verify/probe paths, updater checks GitHub Releases `shotaro311/hover-pocket`, tray and Settings `Check for Updates` are wired, startup auto-check defaults on and is non-blocking, and `--verify updater` covers local-folder no-update/update-available dry-runs.
- Added `windows/script/publish_release.ps1` for `dotnet publish` self-contained `win-x64` plus `vpk pack`, generated `HoverPocketWin-*` assets, and printed a `gh release upload` command example without uploading. README documents unsigned Phase 2 SmartScreen warnings and keeps signing credentials out of Git/log/progress/README.
- Verification: `dotnet build` completed with warnings 0/errors 0; `--verify updater`, `ui-model`, `settings`, `ailane`, `sticky`, `calc`, `timer`, `display`, `clipboard`, `calendar`, and exe-based `shell` all completed with exit code 0; JS syntax checks completed with exit code 0; publish dry-run generated the Windows Velopack assets under `dist/windows/releases/0.2.0/`. Real GitHub update apply/restart and WebView2 runtime checks remain architect/user follow-up. Details: `progress/2026-07/2026-07-06_windows-phase2-w11.md`.

## 2026-07-06 W9 Clipboard Provider

- Implemented Windows Phase 2 Clipboard provider: `AddClipboardFormatListener` / `WM_CLIPBOARDUPDATE` monitoring while provider visibility is ON, text 30 / image 20 history limits, PNG normalization, SHA-256 image deduplication, `%APPDATA%\HoverPocket\clipboard\history.json` + PNG persistence, corrupt JSON fallback, private mode, click-to-copy, clear all, and C# `DoDragDrop` external drag payloads.
- Added Clipboard WebView UI under `windows/ui/providers/clipboard/` with text/image history lists, private mode status/button, clear action, copy-on-click, and mouse-down drag handles. Settings now exposes Clipboard private mode plus the ja/en confidentiality note.
- Shared files were limited to provider registration, bridge registration, `--verify clipboard`, panel hide notification for external drag, Settings/app/i18n wiring, and ui-model coverage.
- Verification: `node --check` for `app.js` / `settings.js` / `clipboard.js`, `dotnet build windows\HoverPocket.Windows.sln --nologo -p:NuGetAudit=false`, `--verify clipboard`, `--verify ui-model`, and `git diff --check` completed with exit code 0. Initial plain build hit an existing `HoverPocket.Shell` file lock, then succeeded after the required wait; plain NuGet audit emitted `NU1900` while `api.nuget.org` was unreachable.
- WebView2 hands-on Clipboard UI, long-running real clipboard listener, and external app drop remain architect desktop-session confirmation. Details: `progress/2026-07/2026-07-06_windows-phase2-w9.md`.

## 2026-07-06 W10 Google Calendar Provider

- Implemented Windows Phase 2 Google Calendar provider: Desktop-app OAuth with loopback redirect + PKCE S256, external `%APPDATA%\HoverPocket\oauth.json` client configuration, refresh-token storage in Windows Credential Manager, in-memory access tokens only, Calendar API v3 REST calendar/event read and CRUD, 42-cell month grid UI, read-only calendar guards, and AI lane calendar read/create connection through the existing approval flow.
- Scope choice is `calendar.events` plus `calendar.readonly`: event CRUD requires `calendar.events`, while calendar list/read-only metadata requires `calendar.readonly`; this keeps the Windows provider narrower than full calendar account access.
- Credential storage choice is Win32 `CredWrite` / `CredRead` / `CredDelete` generic credentials instead of `PasswordVault`, because the task requires Windows Credential Manager verification and direct cleanup of verification entries.
- Verification: `dotnet build windows\HoverPocket.Windows.sln --nologo -p:NuGetAudit=false`, `--verify calendar`, `--verify ailane`, `--verify ui-model`, JS syntax checks, and `git diff --check` completed with exit code 0. The previous default-output file lock cleared and the standard build now passes with warnings 0 / errors 0.
- Real Google account E2E is waiting for architect/user after placing `%APPDATA%\HoverPocket\oauth.json`. Details: `progress/2026-07/2026-07-06_windows-phase2-w10.md`.

## 2026-07-06 W8 Hover Open/Close Stability

- Fixed the hover controller path so an already-visible panel no longer re-opens or re-anchors from cursor polling, and display resync preserves the display chosen when the panel opened.
- Unified close detection around the active access-surface/panel physical rectangles inflated by +4 DIPs converted per monitor scale, with optional `HOVERPOCKET_HOVER_TRACE` file tracing.
- Extended `--verify shell` with simulated pointer checks for stable panel `Left/Top` while moving inside the panel and close after simulated pointer leaves the active hover region.
- Verification: `dotnet build windows\HoverPocket.Windows.sln --nologo --no-restore`, expanded `--verify shell`, and existing `--verify display` / `ui-model` / `calc` / `timer` / `sticky` / `settings` / `ailane` all completed with exit code 0. `--verify shell` reported `stable_position=true` and `outside_close=true`. Real mouse feel remains user-confirmation pending. Details: `progress/2026-07/2026-07-06_windows-bugfix-w8.md`.

## 2026-07-06 W6 Sticky Trash Drop Bugfix

- Fixed Sticky Notes bottom trash drop archiving. The cause was re-rendering the board/trash DOM during Chromium/WebView2 HTML5 drag, which could replace the active drop target before `drop` fired.
- Separated internal panel drag from external drag: note body/card drag now handles reorder and trash archive inside the panel, while external app drag remains on the dedicated top-right export handle through C# `DoDragDrop`.
- Added `sticky.archiveDropped` and `StickyNotesStore.ArchiveDroppedNote()` so `--verify sticky` covers the trash-drop archive state transition plus undo.
- Verification: `node --check windows/ui/providers/sticky/sticky.js`, `dotnet build windows\HoverPocket.Windows.sln --nologo`, `--verify sticky`, `--verify ui-model`, and `git diff --check` completed with exit code 0. WebView2 hands-on drag/drop remains user/architect desktop-session confirmation.

## 2026-07-05 W5 Integration Turn

- Resolved the Windows Phase 1 integration blockers from W5: Calculator/Timer bridge handlers are now registered from `PanelBridgeController.Attach()`, Timer alerts now select the Timer provider, open the panel automatically, and statically highlight the access mini-bar.
- Fixed the self-evident AI lane verifier regression where `14時` was parsed as `4時`.
- `dotnet build windows\HoverPocket.Windows.sln --nologo` completed with exit code 0, warning 0, error 0.
- Final verify exit codes: `shell=0`, `display=0`, `ui-model=0`, `calc=0`, `timer=0`, `sticky=0`, `settings=0`, `ailane=0`.
- WebView2 runtime checks (`--verify ui`, Settings actual window launch) remain architect desktop-session verification items.

## 2026-07-05 W7 Settings + AI command lane

- Implemented Windows Phase 1 W7 Settings and AI command lane frame: Settings window, HKCU Run key service, settings verifier, deterministic AI stub, approval flow, audit JSONL, and AI lane UI.
- W7 JS syntax checks passed with exit code 0 for app.js, ailane.js, settings.js, and i18n.js.
- dotnet build and --verify settings / --verify ailane / --verify ui-model stopped before runtime because W5 Calculator has 3 compile errors. See progress/2026-07/2026-07-05_windows-phase1-w7.md.
- Follow-up: exposed Sticky Notes Undo toast in Settings using the Sticky store as source of truth. Grid size remains provider-local because W6 already exposes S/M/L there. dotnet build and --verify settings / sticky / ui-model / ailane are now exit code 0.

# Project Progress: ホバーポケット

