# 2026-12-21 Windows: Codexの道具の経路の確認が、起動のたびにフォルダーを残す不具合の修正（Windows 0.2.28で配信）

実施: Claude（Opus 5.5）。0.2.27へ更新したときの利用データの照合で見つかった件を、別のセッションから頼まれて直した。作業用のworktreeのブランチ `claude/win-voice-routechecks-cleanup`（`origin/main` の `112489d` から）。コミットは `46f3696`（修正）、`df04f26`（1回目のレビューを受けた修正）、`5d3cf20`（検証の後片付け）、`36c37f6`（2回目のレビューの提案）と、この記録。macOS版は変えていない。

## 原因

- Codexとの音声会話とチャットを始める前に、`CodexVoiceToolRouteProbe.VerifyAsync` が、HoverPocketの道具がそのままモデルへの要求に載るかを確かめる。手元のループバックに偽のモデルの窓口を立て、ログイン情報なしで `codex.exe app-server` を1回動かす。確認のたびに `%APPDATA%\HoverPocket\CodexVoice\RouteChecks\<GUID>` へ使い捨てのCodexホームを作るが、消す処理がなかった。macOS版の同じ確認は一時フォルダーを使い、終わると消している。
- この端末では設定で音声がオン（Codex）なので、アプリの起動から約1秒で音声の確認が走り、1つ増える（12-19 20:45と12-21 17:42の起動の診断記録と、フォルダーの作成時刻が1秒差で合う）。起動と合わないもの（12-19 06:06、12-20 23:55）は、チャットの接続のたびに走る確認か、音声の確認のやり直し。
- 溜まっていたもの（読み取りだけで確認）: 69フォルダー、4,875ファイル、194.5MB。1フォルダーは2.8〜2.9MBで、`config.toml`、SQLite（`state_5.sqlite-wal` が約2MB）、`skills\.system\` の写し、`tmp\arg0-windows\` の `.lock` と `.bat`、`.sandbox` のログ。`auth.json`、読み取り専用のファイル、再解析ポイントはない。

## 直した内容

- `CodexVoiceToolRouteProbe.cs`
  - 確認の入り口を `RunAsync` にまとめた。裏で古いホームの片付けを始め、確認は新しいホームで行う（同時に走る音声とチャットの確認が同じ状態を共有しないため、確認ごとに新しいホームを作るのは変えていない）。
  - 確認が終わったら、合格でも失敗でも、`codex.exe` を止めて終了を待つ `CodexAppServerClient` の破棄のあとでホームを消す。消すのは呼び出し元のスレッドの外で、確認のあとの処理もUIスレッドへ戻さない（チャットの接続がUIスレッドから始まっても、削除で画面を止めない）。消せないファイルがあれば少し待って最大5回（合計1秒）やり直し、それでも残れば次の片付けに回す。後始末の失敗は確認の結果を変えない。
  - 確認のあいだ、名前付きのミューテックス `Local\HoverPocket.CodexRouteCheck.<GUID>` を開いておく（取得はしない。開いていることだけが使用中の印）。
  - 片付けの対象は、`RouteChecks` 直下の、名前がGUIDの32桁で、再解析ポイントでなく、作られてから1時間を過ぎ、使用中の印がないフォルダーだけ。置き場のパスにジャンクションなどがあれば何もしない。時計が1時間以上進んでも、使用中のホームは印で守られる。1時間の基準は、印を持たない以前の版と強制終了の残りのために残した。
  - 以前の版が残した69フォルダーは、直した版の最初の確認で消える。ごみ箱は通さない。中身はログイン情報を含まない使い捨てのもの。
- `CodexRouteCheckCleanupVerifier.cs`（新規）と `App.xaml.cs`: `--verify voice` に後始末の確認を足した。一時フォルダーで、次を確かめる。
  - 合格・失敗・ファイルが開いたままの3通りの確認のあとにホームが残らない（開いたままのものは、閉じたあとの片付けで消える）。
  - 入り口（`RunAsync`）を通した確認が、自分のホームを消し、前もって置いた2日前のホームを片付ける。
  - 確認の途中で、時刻を2時間進めた片付けを走らせても、使用中のホームは残る。
  - 2日前の形のホームは片付き、5分前のホーム、GUIDでない名前のフォルダー、ファイル、ジャンクションのホーム（リンク先も）、ジャンクションになった置き場の先は残る。
  - `codex.exe` が見つかるPCでは、古いホームを置いてから本物の確認を2回流し、古いホームが片付いて、ホームが1つも残らない（CIの機械には `codex.exe` がないので飛ばす）。
- `windows/README.md` の「Local privacy notes」に、このホームの作り方と後始末を書いた。

## 検証

- 最後のコミット `36c37f6` の状態で:
  - ReleaseとDebug（警告をエラーとして扱う）のビルドは、警告0・エラー0。
  - `--verify voice` が合格: `PASS route-check cleanup: own home removed after passed, failed and still-locked probes; the probe entry sweeps abandoned homes; a home in use survives a clock jump; recent homes, other entries and junctions kept; installed Codex probe x2 (passed, passed) swept the old home and left 0 homes`。この端末のCodexで本物の確認を2回流し、2回とも合格した。
  - 確認が効いていることの確認（壊したビルド）: 入り口の片付けを消すと `the probe entry sweeps abandoned homes`、使い捨てのホームを通さないと `the probe entry removes its own home`、使用中の印を見ないと `a home in use survives a sweep after a clock jump`、再解析ポイントの判定を消すと `a linked home is left alone`、置き場のパスの検査を消すと `a linked root is not swept` で、どれも `--verify voice` が終了コード1になった。どれもCIでも流れる部分の確認。元に戻して作り直したビルドは合格。`5d3cf20` と `36c37f6` の両方で流し、結果は同じだった。最初の版でも、自分のホームを消す処理と片付けを外したビルドが失敗することを確かめた。
  - `script/verify_voice_foundation.py` と `git diff --check` が合格。
  - 本物の `%APPDATA%\HoverPocket\CodexVoice\RouteChecks` は、作業の前とあとで69フォルダーのまま、名前の差は0件（検証はすべて一時フォルダーを使い、本物の利用データには書いていない）。一時フォルダーの `HoverPocket-RouteChecks-*` は残っていない。本番のアプリ（0.2.27）は止めていない。
- 最初の版 `46f3696` の状態で、`.github/workflows/windows-verify.yml` と同じ確認を手元で流し、全部合格した（Pairing、Confinementの構文とSelfTest、プロビジョニングが閉じて失敗する2通り、サンドボックスの補助の契約と終了コード21、Weather.Core、`verify_asset_sync.ps1`、`node --check` 10件と2つの契約スクリプト、`--verify` の capabilities・broker・pocket-surface・timer・pc-monitor・capture-destination・ui-model・settings・ailane・voice・updater、Debugの voice-e2e-isolation、音声E2Eの構文、署名の契約）。そのあとの変更は確認の処理と検証の2ファイルだけなので、通しでは流し直さず、上のビルドと `--verify voice` などだけを流した（CIで流れるもののうち、この2つのファイルを使うのは `--verify voice` と `script/verify_voice_foundation.py` だけであることを検索で確かめた）。
- CIでは、本物の `codex.exe` を2回動かす部分は飛ぶと判断した。`CodexExecutableResolver` はPATHと決まった場所だけを探す。CIの固定版のCodex 0.145.0 は `RUNNER_TEMP` に置かれ、`HOVERPOCKET_CODEX_BIN` で渡されるだけでPATHには入らない。PR #61 のCIの記録で、後始末の確認の行が `installed Codex: skipped (codex.exe not found)` で終わることを確かめた。
- 途中の失敗:
  - 1回目の通しの確認で `--verify voice` だけが失敗した。壊したビルドのために書き換えたソースを `Copy-Item` で戻したとき、更新日時も古いまま戻り、MSBuildが作り直さなかった。片付けを外したDLLのまま流れていた。更新日時を今にして作り直し、通しで流し直して合格した。以後の戻しは `git checkout` で行った。
  - ジャンクションの確認を足した直後、`--verify voice` は合格するのに、一時フォルダーが毎回残った（空の `junctions` フォルダー）。ジャンクションのリンクを残したまま一時フォルダー全体を再帰削除すると、このアプリ（.NET 10）では消し切れなかった（PowerShellの .NET 11 では同じ形でも消えた）。リンクを finally で先に消すように直し、3回続けて流して残らないことと、壊したビルドで失敗したときも残らないことを確かめた。開発中に残った空のフォルダー6つはごみ箱へ移した。
- 飛ばしたもの: 固定版のCodex 0.145.0 をnpmから落とす確認（管理者でないサンドボックスの確認と `--verify-vendor-closure`）と、MSIのビルド（WiXのSDKがNuGetのキャッシュにない）。どちらもダウンロードが要り、今回の変更とは関係しない。GitHubのCIでは流れる。
- `--verify ui`（本物のマウスとキーボードを動かす）:
  - 最初の版で3回流した。1回目は素材の一覧の確認（`AssetInteractionVerifier.cs` の165行目、本物のクリックのあとカードが選ばれるのを待つところ）で時間切れ。流しているあいだ、前面の窓がClaudeのアプリとHoverPocketのあいだで何度も入れ替わっていた。2回目は、1回目のスクリーンショットが記録のフォルダーに残っていて同じ名前で作れず、早くに止まった（手元の流し方の誤り）。3回目は新しいフォルダーで流し、合格した（`PASS ui verify`。ほかの検証の起動はなし）。`--verify ui` の通常の流れは、今回変えた確認の処理を呼ばない（呼ぶのは本物のログイン情報を使う別の検証モードだけ）。
  - そのあと、ユーザーから「修正のたびに操作のテストが何回も走ってPCが操作できなくなるので、要らないならやめてほしい」との指示があった（依頼元のセッション経由）。このPCでは `--verify ui` を流さない。最後のコミットの `--verify ui` は、PR #61 のGitHubのCI（Verify Windows の「Verify rendered WebView UI」）で合格した。
  - `HOVERPOCKET_*_VERIFY_ONLY` で一部だけ流すUIの検証（音声ライブラリ、チャット欄など）も流していない。これらはCIになく、機能を変えたときだけユーザーの了承を得て流す決まりになった。今回変えた確認の処理は、`--verify voice` が本物のCodexで確かめている。

## 別社AIのレビュー

- 1回目（Gemini 4 Neon、xhigh、読み取りだけ）: 重大0、要修正4、提案4。
  - 要修正1（入り口の配線が検証されていない）、要修正2（使用中かを時計だけで判断）、要修正4（ジャンクションの保護が検証されていない）は直した。
  - 要修正3（片付けの投げっぱなし）は、検証の競合だけ直した。同じプロセスの中で片付けが重なっても、ホームごとの失敗を捕まえて次の確認がやり直すので、変えていない。
  - 提案1（ウイルス対策の一瞬のロック）は、検証のやり直しと空のフォルダーで取り入れた。提案3（UIスレッドでの削除）は、削除を呼び出し元のスレッドの外で行う形で取り入れた。提案2（`CodexAppServerClient` の既存の隙間）と提案4（読み取り専用のファイル）は今回の範囲の外として変えていない。
- 2回目（同じ条件）: 重大0、要修正0、提案3。1回目の8件は、要修正1・2・4と提案1・3が解消、要修正3は一部解消、提案2・4は未解消で、対応しなかった判断はどれも妥当との評価。
  - 提案1（確認の入り口と使い捨てのホームの await に `ConfigureAwait(false)` を付け、削除のあとの印の解放をUIスレッドへ戻さない）、提案2（使用中の印の検証が失敗しても、止めておいた確認を finally で終わらせる）、提案3（ジャンクションを作れなかったときの失敗の行に、終了コードと `cmd.exe` の出力を出す。片付けのやり直しの判定を1回で済ませる）を、すべて `36c37f6` で取り入れた。この小さな変更はNeonに3回目の確認を頼んでおらず、上の検証（ビルド、`--verify voice`、壊したビルド5通り）で確かめた。

## 既存のフォルダーの片付け

- 69フォルダーは消していない。直した版を入れると、最初の確認（音声がオンなら起動の約1秒後）で、作られてから1時間を過ぎたGUIDの名前のフォルダーとして消える。ごみ箱は通さない。
- ごみ箱を通して片付けたいときは、直した版へ更新する前に、PowerShellで次を流す（`RouteChecks` 直下の、GUIDの名前で1時間より前に作られたフォルダーだけを、ごみ箱へ移す。隣の本物のCodexのプロファイルには触れない）。試験用のフォルダーで、PowerShell 7とWindows PowerShell 5.1の両方で、古いGUIDのフォルダーだけがごみ箱へ移り、新しいものとほかの名前のフォルダーが残ることを確かめた（試験用の空に近いフォルダー2つがごみ箱に入っている）。

```powershell
Add-Type -AssemblyName Microsoft.VisualBasic
$root = Join-Path $env:APPDATA 'HoverPocket\CodexVoice\RouteChecks'
Get-ChildItem -LiteralPath $root -Directory | Where-Object { $_.Name -match '^[0-9a-f]{32}$' -and $_.CreationTime -lt (Get-Date).AddHours(-1) } | ForEach-Object { [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteDirectory($_.FullName, 'OnlyErrorDialogs', 'SendToRecycleBin') }
```

## PRと取り込み

- ユーザーの「プッシュしてPR」で、ブランチをプッシュして [PR #61](https://github.com/shotaro311/hover-pocket/pull/61) を作った。プッシュしたブランチの先頭（`2f2ead6`）が手元と同じことと、PRの本文が下書きと同じことを読み直して確かめた。作業中に `origin/main` へ入ったAGENTS.mdの決まり（`bf3a549` まで）は、その前に `872fce6` で取り込んだ。
- PRのCI（Verify Windows、`2f2ead6`、6分48秒）は合格した。`--verify voice` の後始末の確認、音声E2Eの分離の確認、`--verify ui`（Verify rendered WebView UI）を含む。GitHubのCodexの自動レビューは、`2f2ead6` で指摘0件だった。
- ユーザーの「取り込む」で、PR #61 をスカッシュで取り込んだ（`4a075fb`）。mainの中身がPRの最新のコミットと同じことを確かめた。

## 残り

- ユーザーの「配信して」で、Windows 0.2.28として配信した（[配信記録](2026-12-21_hover-pocket-windows-0228-release.md)）。「更新して」でこの端末を0.2.28へ更新すると、起動直後の最初の確認で、溜まっていた71フォルダー（5,017ファイル）がごみ箱を通さずに消え、`RouteChecks` は空になった。確認自身のフォルダーも残っていない。消えたフォルダーの写しは、更新の前の退避（メインのチェックアウトの `artifacts/release-0.2.28-20261221/`、Git管理外）にある。
- PR #60（設定の窓の競合の修正、まだ取り込んでいない）は、`progress/progress.md` の先頭がこの取り込みと重なる。両方の項目を残せば解ける。
- 気づいた別件（手を付けていない）:
  - `VoiceNativeVerifier`（`--verify voice` の一部）が `%TEMP%\HoverPocket-VoiceNative-<GUID>` を作ったまま消さない。
  - `--verify ui`・`shell`・`display` の二重起動を防ぐ仕組みは、どのworktreeのビルドでも同じ名前を使う。先に検証が動いていると、あとから起動した方は何もせずに終了コード0で終わり、先の検証には「パネルを出す」要求が届く。
  - `CodexAppServerClient` の既存の隙間（Neonの提案2: ジョブへの割り当てに失敗したときの終了待ち、親だけ先に終わったときの子の止め方、`Kill(entireProcessTree)` の `AggregateException`）。