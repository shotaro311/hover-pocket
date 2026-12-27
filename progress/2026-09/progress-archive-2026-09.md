# 2026-09 の進捗（progress.md から移した項目）

[今の状態と次の作業](../progress.md)に戻る。

## 2026-09-22 Windows版の644相当対応を開始

- インストール済みMac build 644のソースを基準にWindowsの既存基盤を統合し、天気・地点設定・特大パネル/文字を実装。Windows Releaseクロスビルド（警告0/エラー0）、天気コア18項目、画面16組合せが通過。
- ミラーとマイクチェックは対象外。S311-winの専用タスクでVoice・Pocket Tools v2・付箋リマインダーと実機確認を続行する。Windowsネイティブ受入・配布は未完了。[詳細](../2026-09/2026-09-22_hover-pocket-windows-macos644-parity.md)。

## 2026-09-23 GitHub Codex Autofix を廃止

- ユーザー指定で定期PR自動修正の仕組みを廃止。GitHub Actions `Codex PR Router` を無効化してから削除し、main `baca5f6` へ反映。専用ラベル7件を削除し、PR #39 からも消えたことを確認した。
- Mac の Codex Automation 2件と Windows の Automation 1件、両OSの専用プラグイン・repo 設定を撤去。Wiki手順の削除は Obsidian Vault `9a66bb1` で同期済み。Windows の保存済みプロジェクト表示だけは削除手段がなく残る。
- 詳細: `progress/2026-09/2026-09-23_github-codex-autofix-retirement.md`。

## 2026-09-11 付箋リマインダーを本番644へ配信

- 作成時の日時指定、タイマー同様の通知、音声作成、本番更新の依頼を受領。設計合意を受けて実装。保存・通知・Voice・共有契約・実Codex作成・実パネルでの日時設定を検証。Apple公証・公開物93 checks・macOS署名readbackを通過し、このMacもSparkleで643→644へ更新。保存データ6ファイル、ChatGPTログインと音声設定の維持を確認。実マイク発話と他Macは未検証。[詳細](../2026-09/2026-09-11_hover-pocket-sticky-reminders.md)。

## 2026-09-10 音声の再接続・操作を修正し、本番643へ更新

- Codex更新時に古い互換性判定を再検査し、開始取消と直後の再試行を保護した。今回の過去障害コードは未保存だが、更新による停止は再現し、現在の実サービス接続は通過。
- 開始・終了は波形、ミュートはマイクへ分離。閉じたノッチの左マイクでミュート切替、右波形で終了できる。ミュート時の波形はグレーの点だけにし、マイクのデザインを保持。
- Luna / maxの2担当が実装。親の最終ビルド・音声操作42・Codex・保存復元・AI20・契約・実画面確認がPASS。署名Release643でも主要検証と実サービス接続が通過。
- Apple公証Accepted、3 OS契約CI、公開物93 checksとmacOS署名・公証readbackがPASS。このMacもSparkleで642→643へ更新・再起動し、公開binary一致、保存データ6ファイル、ログインと音声設定の保持を確認。Windows8資産は不変。[変更・配信と根拠](../2026-09/2026-09-10_hover-pocket-voice-controls.md)。

## 2026-09-10 音声開始エラーを診断

- 本番642と新しいCodex 0.153.4を確認。schemaと認証なしのローカル接続検査は通過。Codex更新後の古い接続判定が有力な原因だが、今回の内部エラーコードが保存されておらず未確定。
- 会話中の左マイクは音声接続の終了、右スピーカーは接続を保持したミュート。会話threadは終了操作で削除しない。
- 製品コード・設定変更、再起動・音声再接続は未実施。[診断と根拠](../2026-09/2026-09-10_hover-pocket-voice-diagnosis.md)。

## 2026-09-08 機能ライブラリとAI文章処理を本番642へ配信

- 署名・公証・3 OS契約CI、公開成果物と更新feedの独立readbackを通過。
- このMacもアプリ内のSparkleで641→642へ更新・再起動。公開binary一致、AI文章処理ライブラリ表示、保存データ6ファイル・ChatGPTログインの保持を確認。Windows8資産は不変。
- [配信・更新記録](../2026-09/2026-09-08_hover-pocket-ai-release.md)。

## 2026-09-08 生成ツールからのAI文章処理をローカル実装

- 生成HTMLがAIへ文章を送り、結果を表示できる。10個目の同梱ライブラリとして追加し、導入権限と毎回の全文確認を必須にした。
- 単体20件、実Codex、実生成ツールでの入力から結果表示、実画面の取消・模擬受信が通過。既存パッケージ・WebKit・ライブラリ・契約も通過。
- 公開・本番置換・Windows対応は未実施。[詳細と根拠](../2026-09/2026-09-08_hover-pocket-ai-text.md)。

## 2026-09-08 機能ライブラリ基盤をローカル実装

- 9個の同梱ライブラリを管理し、Codexへ有効な機能を渡す。利用中ツール・復元履歴を保護し、生成・導入・起動・バックアップ復元で利用可否を検査する。
- 新規49項目、既存platform78、package/lifecycle/backup、共有契約・Voice・WebKit検証がPASS。実Astraによる2種類の組合せ生成、生成ツールのタイマー＋付箋の承認・取消・readback、隔離した実設定画面のon/off/onを確認。
- Codex接続は本体専用のライブラリとして集約。当段階では生成ツールからのAI呼出しは未提供（上記の追加実装で対応）。公開・本番置換・Windows対応は未実施。
- 詳細: [実装と検証](../2026-09/2026-09-08_hover-pocket-libraries.md) / [設計](../../docs/plan/20260908_POCKET_LIBRARY_ARCHITECTURE.md)。

## 2026-09-08 生成ツール向け共通機能の候補調査

- 公式製品情報と現行生成APIから、ファイル受け渡し、文章/URLの取り込み・出力、日時通知を優先候補に選定。需要規模は未測定で、設計・実装の採用は未承認。
- 既存機能の生成ツールへの接続と、実入力から結果までの受入を重視。未対応説明だけのツールを完成扱いしない。
- 詳細: [候補・調査根拠](../../docs/plan/20260908_POCKET_TOOL_CAPABILITY_CANDIDATES.md) / [調査ログ](../2026-09/2026-09-08_hover-pocket-capability-research.md)。

## 2026-09-08 音声ボタンの表示変更

- 独立した波形を削除し、会話中は緑の波形ボタン、ミュート中は赤い斜線付きマイクへ変更。
- ローカル641でビルド・音声37・panel112・Voice Foundationと実UIのアニメーション・ミュート・再開・終了を確認。追加依頼によりRelease641の署名・Apple公証・3 OS契約CI・公開93 checks・macOS署名公証readbackを通して公開。このMacも640→641へ更新・再起動し、保存データ6ファイルとログインを保持。Windows8資産は不変。
- エラーはユーザーからネットワーク接続エラーだったと報告があり、追加診断は終了。
- 詳細: [変更・検証ログ](../2026-09/2026-09-08_hover-pocket-voice-button.md)。

## 2026-09-08 音声バーの下端はみ出しを修正

- 会話表示を固定33ptから画面ごとの上端領域内へ縮小。この画面は30ptの領域に29.5ptで配置し、下端に1物理ピクセルを残す。
- ビルド、音声37項目、panel112、Voice Foundation、縮小したSwiftUI表示・ミュートの確認がPASS。署名Release640でも検証し、Apple公証Accepted・3 OS契約CI・公開93 checks・macOS署名公証readbackがPASS。本番配信とこのMacの639→640更新・再起動まで完了。保存データ6ファイルとChatGPTログインを保持、Windows8資産も不変。
- 詳細: [修正・検証ログ](../2026-09/2026-09-08_hover-pocket-voice-height.md)。

## 2026-09-08 音声波形・会話表示・音声終了・Today Focus削除

- マイク横と画面上端へ状態連動の波形を実装。ミュート中は静止と斜線。ノッチ左右と、ノッチなし用108ptバーを分けて配置する。
- Today FocusをProvider、Calendar、設定詳細、起動経路から削除。自作ツールと既存データ、契約fixtureは保持する。
- Codexの`voice_session_end`から現在のセッションを終了できる。別セッション、旧要求、不正引数で会話を終了しない。
- ローカルbuild639で新規27項目、音声統計JS、Voice Foundation、Codex、App OS49、platform78、panel112、package/lifecycle/backup、共有契約72+46・Voice42がPASS。100回開閉・切り替えのsoakもPASS。
- 実SwiftUIの3か所の波形、ミュート斜線、停止表示をComputer Useで確認。入力音声はfixtureであり、実マイクでの発話は未検証。
- 追加の本番反映依頼により、Release639の署名・Apple公証Accepted、source tag57ed31b、3 OS契約CI、公開93 checks・macOS署名公証readbackを確認して配信。このMacも638→639へ更新・再起動済み。保存データ6ファイル、ChatGPTログイン、確認設定を保持し、Windows8資産も不変。
- 詳細: [実装・配信ログ](../2026-09/2026-09-08_hover-pocket-voice-activity.md)。

## 2026-09-07 音声だけの確認設定・天気・macOS 638を本番反映

- 通常操作と削除・取消の確認を個別設定し、オンでも音声で承認・取消できるようにした。追加ツールにも同じ設定を適用。設定地域の天気を音声から取得できる。
- 署名Release638で音声確認23・天気8・App OS50と既存主要検証、実モデルの天気取得・Maple接続、実生成2種・100回のpanel soakがPASS。物理マイクでの会話・声の聞き比べは未検証。
- Apple公証Accepted、source tag275f9ff、GitHub契約CI success。macOS638とfeedを公開し、両OS公開物93 checksとmacOS署名公証readbackがPASS。Windows8資産は不変。
- このMacも634から638へ更新・再起動済み。保存データ6ファイルとChatGPTログインを保持。通常確認OFF・削除確認ONを実UIで確認し、設定値は変更していない。
- 詳細: [実装・配信ログ](../2026-09/2026-09-07_hover-pocket-voice-only-weather-release.md)。

## 2026-09-07 Codex App OSのmacOSローカル実装・自動検証完了

- 既存音声を維持し、画面同期、背景生成、音声確認後の導入・記録・workflow・削除・復元、標準機能保護、声の選択、実preview検証を接続した。
- 最終build637で新規43項目、platform78、personal-tools42、HTML20、panel128と既存主要検証がPASS。実Astra生成2種のpreviewを再検証し、実ChatGPTモデルの共通tool実行と選択音声でのWebRTC接続も確認した。
- 実パネルの最小サイズ・最大文字を観測。物理マイクでの連続対話・画面同期・音声承認と声の聞き比べ、native入力の実クリック受入は未完了。公開・既存アプリの置換・Windows実装は行っていない。
- 詳細: [実装・検証ログ](../2026-09/2026-09-07_hover-pocket-codex-app-os-implementation.md)。[設計](../../docs/plan/20260907_CODEX_APP_OS_ARCHITECTURE.md) / [接続契約](../../docs/plan/20260907_CODEX_APP_OS_CONTRACT.md)。

## 2026-09-07 ノッチ伸縮案を見送り

- ユーザー判断で試作635/636を不採用とし、ソースと要件を変更前の`8beddb7`へ復元。既存の設定整理・自作ツール機能は保持。本番634は変更なし。
- 試作差分と検証記録を退避し、確認用アプリを終了。試作バイナリは一時退避先へ移動。
- readback: 対象ソース・要件のHEAD一致、試作ソースのビルド対象外への移動、試作PIDの終了を確認。記録: `progress/evidence/2026-09-07-notch-prototype-withdrawn/`。

## 2026-09-07 設定整理・個人用ツール・macOS 634本番配信完了

- 設定を7カテゴリに整理し、切替で入力途中の依頼を保持。標準機能を維持し、自作ツールに記録を残すアンインストールと完全削除を追加。実設定UIで削除・復元・データ保持を確認。
- 新規platform78、既存主要機能、実設定UIでの削除・復元、Google Calendarの実読取を検証。最終署名・Apple公証・本番公開、公開feed/ZIPの93項目と独立したmacOS署名・公証readbackがPASS。
- source tagは`71f96d5`。公開ZIP3種は同一、Windows0.2.8の8資産は不変。インストール済み633は自動置換していない。
- 詳細: `progress/2026-09/2026-09-07_hover-pocket-tools-release-634.md`。

## 2026-09-07 個人用ツールの本番UI適合・macOSローカル受入完了

- 実パネルの共通ダークテーマ、文字サイズ追従、一覧優先と入力画面の切り替え、固定高さ・二重スクロールの解消、設定からパネルを開く経路を実装した。
- 実生成した水やり・作業開始・標準読書メモで、最小パネル・最大文字サイズ、入力/保存/検索、会話更新、履歴復元、再起動後の記録、実際のタイマー開始と付箋保存を確認。データと移行前バックアップを別経路でreadbackした。
- 実行前確認に進めなかったタイマー引数の不一致を修正。v2の省略値をHostで補完し、導入前の検証も実行側の仕様へ揃えた。
- Developer ID署名Release build633で新規65、隔離WebKit16、実生成UI9+移行、実生成Host操作、既存主要機能、パネル開閉100回と100切り替えがPASS。共有v1契約72/v2契約46/Voice静的42、署名と配布設定もPASS。
- macOSのローカル実装・受入まで完了。公証・公開・既存インストール置換・Windows実装は未実施。build632の単体HTML画像を実パネル受入とした旧報告の範囲を訂正した。
- 詳細: `progress/2026-09/2026-09-07_hover-pocket-tools-production.md`。実パネル画像と検証根拠: `progress/evidence/2026-09-07-pocket-tools-production/`。

## 2026-09-06 個人用ツール基盤・macOSローカル検証完了

- 設定のPocket Appsから、Astraへ依頼して標準レコード画面/独自HTMLを生成、試用、導入、会話で編集、履歴から復元できる基盤を実装した。開発側High、アプリの既定Mediumで変更済み選択を保持する。
- 実Astra Mediumで本管理、水やり、タイマー+付箋の3ツールと、水やりへの置き場所追加を生成。実WebKitと標準SwiftUIの入力・編集・検索・削除、導入・再起動・復元後のデータ保持を確認した。
- Developer ID署名のRelease build632で、新規61、WebKit16、実生成UI9とschema移行、既存package/lifecycle/generation/backup/Broker/Personal Tools/Voice Foundation、署名・配布設定がPASS。共有v1契約72、v2契約46、Voice静的42もPASS。
- ローカル実装と検証まで完了。公証・公開・既存インストールの置換・Windows実装は未実施。v2をWindowsが使用可能とは扱わない。
- 設計: `docs/plan/20260906_POCKET_TOOLS_PLATFORM.md`。記録: `progress/2026-09/2026-09-06_hover-pocket-tools-platform.md`。証拠: `progress/evidence/2026-09-06-pocket-tools-platform/`。

## 2026-09-06 macOS 631の本番配信完了

- 音声による既存機能の確認・編集をbuild 631として署名・公証・本番公開した。remote source tagは`742158a`。
- 配布ZIP内の新機能42 assertionsと既存主要検証、公開ZIPの署名・公証・Google/現在地設定、両OS配信readback 93 checksがPASS。Windows配信assetは不変。
- インストール済み版は630。実マイクでの全新操作と実Google書き込みは未検証。
- 詳細: `progress/2026-09/2026-09-06_hover-pocket-macos-release-631.md`。証拠: `progress/evidence/2026-09-06-macos-release-631/`。

## 2026-09-05 macOSの詳細音声操作

- タイマー・付箋・予定・メディア・コピー内容の操作を実装した。Calendar許可ありで24 tool。生成プラットフォームとToday Focusの変更は保留。
- Debug、新規41検証、既存Voice / Capability / Broker / Timer / Panel / isolation、共有契約72件がPASS。最終Release、署名付きpreviewの42検証、実Calendar readもPASS。本番630は未変更。
- 詳細: `progress/2026-09/2026-09-05_hover-pocket-personal-operations.md`。

## 2026-09-05 個人用ツールの意図と操作拡張計画

- 既存機能の詳細操作とクリップボード接続の計画をユーザーが採用。ソース実装は未着手。
- 個人用ツールの生成・導入は本番で無効。固定Today Focusの完成を生成プラットフォームの完成として扱わない。
- 計画と根拠: `docs/plan/20260905_AI_NATIVE_USER_TOOLS.md`。詳細: `progress/2026-09/2026-09-05_hover-pocket-personal-tools-audit.md`。

## 2026-09-05 Googleログインと天気の現在地修正・630本番配信完了

- Googleは7月16日の審査承認メールを確認済み。629の配布設定漏れを復元し、再ログインなしでGoogleカレンダーの取得・UI接続済みを確認した。
- locationdログで署名のlocation entitlement欠落を確認・修正した。実機で許可ダイアログ、現在地反映、20秒timeout後の再試行が成功した。
- 630を署名・公証・本番公開。公開ZIP / appcast / Sparkle署名 / Google設定 / location entitlementを別downloadで検証し、インストール済みappもSparkle経由で629→630へ更新・再起動済み。
- Debug / Release、現在地8シナリオ、配布設定5テスト、Panel128 / Voice / Weather APIはPASS。同じ修正を既存AI-native final-integration worktreeへ反映した。
- 詳細: `progress/2026-09/2026-09-05_hover-pocket-google-weather-fix.md`。証拠: `progress/evidence/2026-09-05_macos-release-630.json`。

## 2026-09-05 macOS 629の本番配信完了

- 追加確認: `/Applications/HoverPocket.app`の旧版168からアプリ内Sparkleで629へ更新・再起動済み。署名・公証と、設定の「アップデートはありません」を確認した。

- ユーザーの明示依頼により、公証済みbuild 629をmacOS本番フィードへ配信する。元の開発worktreeを保全し、`codex/macos-release-629`へ配信時点のソースを保存した。
- 配布ZIPの署名・公証・Gatekeeper・Sparkle Ed25519と、配布binaryの主要8検証がPASS。公開URLからZIPとappcastを再取得し、629への更新、hash一致、署名・公証・Gatekeeper・Sparkle署名を確認した。
- 詳細: `progress/2026-09/2026-09-05_hover-pocket-macos-release-629.md`。

## 2026-09-04 Voice設定とパネル非表示時の継続

- Voice Lane設定に`voiceContinueWhenPanelHidden`（既定OFF）と`voiceActionConfirmationEnabled`（既定ON）を追加し、AppSettingsのUserDefaults永続化、Settingsの日本語 / 英語Toggle、Voice OFF時のdisabledを実装した。
- パネルcloseは既定でmic / remote audioをmuteする。継続設定ONでも、既にconnectedかつunmutedの場合だけUI detachとして音声を維持し、connectingまたはmutedから自動開始・自動unmuteしない。設定をOFFへ戻したときはhidden中でも即時muteし、再hoverでsession、transcript、cardを保持する。
- Codex WebRTCのmute stateをJS内で保持し、既存remote audioとmute後に到着したremote trackへも適用する。明示終了後の新規sessionではmic / remoteをunmutedへ初期化する。BYOK / Codexの操作確認は保存値を非同期伝播せず、各approval開始時にsettings closureを一度だけsnapshotする。
- 確認OFFは現行5種（Calendar create、Timer start、Sticky upsert、brightness、volume）のnative presenterだけを省略し、Broker prepare、permission、decideApproval、execute、readback、audit、Calendar別grant、Timer 3件 / 分制限を維持する。将来tool、破壊的操作、native authority、生成Appへ自動拡張しない。
- 接続中にパネルが隠れた場合はpermission leaseを失効し、開始が遅れて成功しても`disconnected / idle / muted`へ戻す。確認OFFの自動承認はBroker実行とreadbackが終わるまで1件のreservationを保持し、同時書き込み、実行途中cancel、cancel後のreservation解放を検証した。
- Swift debug / release warnings-as-errors、`--verify-voice-foundation`、Node VMを含むPython静的Verifier、Capability、Broker、Voice E2E isolation、Codex app-server Realtime、`git diff --check`がPASSした。独立レビューの最終結果はP0 / P1 / P2すべて0件で、通常の逐次tool chainやVoice hot pathに有意な性能低下はない。
- `0.1.0 (629)`をDeveloper ID署名・公証した。submission `3b9a9f55-4e61-4ff7-92bc-c6e9c471fa49`は`Accepted`。app本体とZIP再展開後のstrict codesign、stapler、Gatekeeper、ZIP SHA-256をreadbackし、SHA-256は`627ad8d7d833221757f860946f3aca5f54506b716e15f3a13e1c0ba7044a1f42`。通常bundleをPID `52719`で起動した。
- GitHub Release、公開macOS appcast、PR、branchは変更していない。実マイクでのhidden continuation、remote audio継続、確認OFFの実操作はbuild 629でユーザー確認待ち。

## 2026-09-04 Codex Voice開始失敗の修正

- 通常版で「音声接続を開始できませんでした」と表示される報告を調査した。Codex app-serverはChatGPT account、19 voices、ephemeral thread、SDP、WebRTC、teardownまで成功しており、開始失敗はmacOS WebViewの`getUserMedia`と詳細エラーがgeneric `voice_start_failed`へ上書きされる経路へ限定した。既定入力はUSB接続のDJI MIC MINIで、失敗時のCoreAudio HALログも確認した。
- マイク取得を最大4候補に限定し、既定device、constraints非対応時だけplain default、同一groupを除外した代替deviceの順で試すようにした。permission拒否、deviceなし、不明エラーは即時停止し、stop / detach / timeout後に遅れて成功または`NotReadableError`が返っても次の取得へ進まない。
- 明示したマイク操作に紐づくpermission leaseとoperation epochを追加し、詳細な安全エラーをUIまで保持した。ProviderやOpenAI APIへの自動fallback、無限retry、polling、通常Hover経路の追加I/Oは追加していない。
- Luna Maxが実装し、別エージェントが安全性・通常動作・性能を独立レビューした。初回レビューのrace、候補重複、lease範囲、terminal error再試行、テスト網羅性の指摘をすべて修正し、最終findingは0件となった。
- Debug / Release warnings-as-errors、Voice Foundation、静的42 contract、Node VMによるlate success / late `NotReadableError`、Codex app-server Realtime、`git diff --check`がPASSした。
- `0.1.0 (628)`をDeveloper ID署名・公証した。submission `c4a78c35-ae53-43bc-b990-e1a0cad84e9a`は`Accepted`。app本体とZIP再展開後のstrict codesign、stapler、Gatekeeperが成功し、ZIP SHA-256は`7d86d140e9b8781361a0a60bc40aee11b97841d16f7f2f580e462957ac0cc500`。通常bundleをPID `42572`で起動した。
- ユーザー実機確認で音声会話、Sticky Notes追加、明るさ変更、音量変更がすべて動作した。GitHub ReleaseとmacOS appcastの公開先は変更していない。
- 詳細: `progress/2026-09/2026-09-04_hover-pocket-voice-start-fix.md`。

## 2026-09-01 Voice Lane capability tools and single microphone control

- Voice LaneのCompact / Expandedで、開始・接続待ちキャンセル・会話終了・再ホバー後の既存session再開を同じ大きなマイクcontrolへ統合した。connecting / recovering中も同じcontrolで保留中の開始をキャンセルでき、再表示だけでは録音を再開しない。別Voice session終了buttonは置かない。
- macOSの共通`OpenAIRealtimeMacOSCapabilityRuntime`へ、Registry / CapabilityBroker経由の`sticky_note_upsert`、`controls_brightness_set`、`controls_volume_set`を追加した。Calendar権限ありでは6 tool、権限なしではTimerと3つの新toolの4 toolだけを公開し、Provider Store直接参照は行わない。
- `controls.brightness.get@1`をprivate read capabilityとして追加し、明るさの相対変更は現在値をBroker readbackして0〜100のpercentage pointsで計算する。「10%下げて」は10ポイント減、`comfortable`は明るさ70% / 音量50%、`maximum`は100%、`minimum`は明るさ5% / 音量0%としてclampする。OS値の実行後readbackを必須にした。
- 付箋追加とControls変更は既存のBroker approval policyを通し、active writeのsingle-flight、idempotency、cancellation、safe errorを維持した。Timerの1分3件rate limitはTimer startだけへ限定し、付箋 / Controlsを不必要に止めない。
- macOSのVoice Foundation verifierでSticky readback、brightness `decrease value:10`、volume `preset maximum`、strict invalid arguments、idempotent replayを検証した。Codex app-server model verifierは4 tool面を公開し、Timerだけを実行する検証後にSticky Notesが空、Controls状態が不変、Calendar createが0件であることをreadbackする。
- macOS Debug / Release warnings-as-errors、`swift run HoverPocket --verify-capabilities`（21 handlers）、`--verify-broker`（22 descriptors / 21 handlers）、`--verify-voice-foundation`、`--verify-codex-app-server`、`python3 script/verify_voice_foundation.py`、`python3 script/verify_pocket_contracts.py`（72 fixtures）、`git diff --check`、`./script/build_and_run.sh --verify`がPASSした。通常bundleを再署名・起動し、strict codesign、単一process、bundle内の4つの新契約名をreadbackした。独立レビューは最終P0 / P1 / P2すべて0件。WindowsはCapability Registry / Handler / verifierを21 handlers・22 descriptorsへ更新したが、このMac環境に`dotnet`がないためWindows build / 実機Voiceは未確認。Windowsの既存Voice dynamic tool production gateは変更せず、Codex positive tool policy未承認のfail-closed契約を維持する。

## 2026-09-01 Voice Laneの再ホバー復帰

- ユーザーが通常版Codex Voiceで実際に音声会話できたことを確認した。一方、パネルを閉じて再ホバーすると、既存Realtime接続は`connected + muted`で保持されるのに、大きなマイクbuttonが新規開始専用のため無効になり、会話を再開できなかった。
- パネルを閉じた際は従来どおり即時mute / UI detachとし、再表示だけでは録音を自動再開しない。再ホバー後は大きなマイクbuttonを`音声会話を再開`として有効化し、明示操作で既存接続をunmuteする。切断済みの場合は従来どおり同じbuttonから新規接続する。
- UIは`一時停止中 · マイクを押して再開`と再開案内を表示する。決定論的検証でdetach後のmute、attach後もmute維持、resume後のunmute、`startCount == 1`維持をreadbackした。
- Debug / Release warnings-as-errors、Voice Foundation runtime、静的42 contract、Panel 128 cases、Capability 21 handlers / 22 descriptors、`git diff --check`、通常bundle build / launch / strict codesignがPASSした。独立レビューはP0 / P1 / P2すべて0件で、追加I/O、polling、probe、新規session起動はなく、過剰な安全実装やVoice hot path性能低下を認めなかった。
- macOS Voice sessionへ公開するCapability toolはCalendar権限に応じて6または4つである。Calendar作成、Timer開始、付箋追加、明るさ・音量変更はBrokerの既存承認ポリシーと実行後readbackを通る。Clipboard、Calculator、Timer pause / stop、任意のPocket App生成・導入はまだVoice toolとして公開していない。詳細: `progress/2026-09/2026-09-01_hover-pocket-normal-ui-voice.md`。

## 2026-09-01 Codex Voice開始導線の修正

- 通常版のVoice Laneが`切断・待機中`のまま応答しない報告を再現調査した。System Settingsのマイク権限は`HoverMenuPreview`がON、Codex app-serverのinstalled readinessと非物理RealtimeはChatGPT account / 19 voices / ephemeral thread / SDP / WebRTC / teardownまでPASSした。
- 表示していたcompatibility gate文言は実エラーではなく、Codex providerの開始前に常時出すplaceholderだった。Voiceは要件どおり自動listenせず、Panelのマイク操作でだけ開始するが、16pt相当のplain iconと誤ったplaceholderでは操作が伝わらなかった。
- 開始操作を36 x 36の円形buttonへ拡大し、待機statusを`開始前・マイクを押してください`、本文を`マイクを押すとCodexとの音声セッションを開始します`へ変更した。接続後に`mic.slash / 利用不可`と誤読されないよう、connection / muteに応じたsymbolとAccessibility文言も修正した。会話欄は開始前 / 接続中 / 接続済みで別文言を使い、開始後に開始案内を残さない。
- Debug warnings-as-errors、Voice Foundation runtime、静的42 contract、Panel 128 cases、`git diff --check`、通常bundle再build、strict codesign、bundle自身のCodex app-server RealtimeがPASSした。独立レビューの最終結果はP0 / P1 / P2すべて0件で、開始条件、layout、Accessibility、hot path性能に問題なし。修正版通常processを起動済み。物理マイク、可聴remote audio、user / assistant transcriptはユーザーの明示したマイク操作と発話を要するため未実施。詳細: `progress/2026-09/2026-09-01_hover-pocket-normal-ui-voice.md`。

## 2026-09-01 通常UIとVoice Laneのreadback

- Timer限定のbuild 619は物理Voice E2E隔離候補であり、通常版のProvider欠落ではなかった。build 619 processを停止し、既存performance receiptがattached状態を残したため物理E2E合格証拠には使わない。
- 通常bundle `local.codex.hover-pocket`を再build・署名・起動した。AccessibilityでMirror、Calendar、Sticky Notes、Calculator、Timer、Controls、Clipboard、Today Focus、Settingsと、下部固定のVoice Laneをreadbackした。実表示はCalendarへ切り替わり、Timer専用状態ではない。
- server closeとlocal stop応答のperformance証拠を分離した。attached local stopはstop RPC exactly 1回を要求し、server closeはattached=false / stop 0回を許容する。通常版ではE2E storeがnilのためhot pathへI/Oやpollingを追加しない。
- Debug / Release warnings-as-errors、Voice E2E performance / isolation、Voice Foundation、静的42件、Realtime renderer、Panel 128件、通常版build / strict codesignがPASSした。独立レビューはP0 / P1 / P2すべて0件で、過剰な安全実装や通常性能の悪化を認めなかった。
- Voice ProviderはCodex app-server、Voice Lane / AI-nativeはON、OpenAI API keyは不使用。実マイク、remote audio、transcript、Calendar account確認は未完了。詳細: `progress/2026-09/2026-09-01_hover-pocket-normal-ui-voice.md`。

