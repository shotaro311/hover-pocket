# 2026-12-21 Windows 0.2.28 配信

実施: Claude（Opus 5.5）。ユーザーの「配信して」で、[PR #61](https://github.com/shotaro311/hover-pocket/pull/61) と [PR #62](https://github.com/shotaro311/hover-pocket/pull/62) の修正を入れた [Windows 0.2.28 公開ベータ](https://github.com/shotaro311/hover-pocket/releases/tag/win-v0.2.28) を公開した。配信の作業はスクリプトの実行と照合なので、ほかのAIには頼まずClaudeが行った。macOSは変えていない。ユーザーの「更新して」で、この端末の本番のアプリも0.2.28へ更新した（下の「この端末への反映と復旧方法」）。

## 内容

- コントロールのメディアのプレビュー中に、再生しているアプリの窓へWindowsの撮影中の枠が出ないようにした（PR #62）。[作業記録](2026-12-21_hover-pocket-windows-preview-border.md)
- 音声会話とチャットの前に走る確認が、`%APPDATA%\HoverPocket\CodexVoice\RouteChecks` に使い捨てのCodexホームを残していたのを片付ける（PR #61）。[作業記録](2026-12-21_hover-pocket-windows-routechecks-cleanup.md)
- 設定の窓を閉じたあとに届いた返事で落ちる競合の修正（PR #60、別のセッションで作業中で、まだ取り込んでいない）は入っていない。

## 版の更新とCI

- 版を0.2.28に上げ、`windows/README.md` に0.2.28の段落を足した [176defa](https://github.com/shotaro311/hover-pocket/commit/176defad665061739638f0cc9d45e08dbb15259b) をmainへpushした。
- [Verify Windows](https://github.com/shotaro311/hover-pocket/actions/runs/50817838191) の1回目は「Verify settings」で落ちた。設定の窓を閉じたあとに届いた返事が、片付いたWebView2に触る例外（`ObjectDisposedException`、`SettingsWindow.cs:113`）で、PR #60が直そうとしている以前からの競合。版上げのコミットは版番号とREADMEしか変えていないので、失敗したjobを1回だけ流し直し、2回目は全部の手順（`--verify settings`、voice、`--verify ui` を含む）が合格した。

## 配布物

- 新しいworktree（`C:\Users\shotaro\handoff-claude\hp-release-0228`、`176defa`）で `publish_release.ps1`（beta）を実行した（99秒）。FFmpegは、メインのチェックアウトにある照合済みのアーカイブ3つを写した。
- Google OAuthの値は、インストール済み0.2.27のDLLのメタデータから読み取りだけで取り出し、同じプロセスの環境変数で渡した。ログと文字の出力ファイルに値が含まれないこと、新しいパッケージのDLLの値がインストール済みと同じことを、値を出さずに確かめた。
- manifestは `embedded-and-verified` / `unsigned`、版は `0.2.28`、DLLの版は `0.2.28+176defad6650…`。チェックサム7件と、フィードのSHA-256・SHA-1・大きさが一致した。ログに警告やエラーの行はない。
- 完全版のパッケージの中身を、インストール済み0.2.27（573ファイル）と比べた。なくなったファイルは0。増えたのは、インストール時にVelopackが置き換える2つ（`HoverPocket.Shell_ExecutionStub.exe`、`Squirrel.exe`）だけ。MediaToolsの14ファイルが入っている。UIの46ファイルはソースと一致した。
- 公開する版のアプリそのもの（publishの出力）で、マウスとキーボードを動かさない `--verify` を流し、capabilities、updater、settings、controls（明るさの変更とメディアの切り替えは飛ばす既定のまま）、voice（この端末のCodexで本物の確認を2回流し、後始末まで合格）が合格した。`--verify ui` は [AGENTS.md](../../AGENTS.md) の決まりどおりこのPCでは流さず、mainのCI（上）の合格で確かめた。検査の前後で、本番の `RouteChecks` は71フォルダーのまま変わらず、検査のプロセスも残っていない。voiceの検査が `%TEMP%\HoverPocket-VoiceNative-<GUID>` を1つ残した（PR #61の作業記録にある、手を付けていない別件）ので、それだけをごみ箱へ移した。以前の作業で残った31個はそのまま。

## 公開

- 下書きのリリースを作り、8ファイルの大きさと、GitHubが計算したSHA-256が手元と一致することを確かめ、CIの合格を待ってから `--latest=false` で公開した（2026-12-21 23:19 JST）。タグ `win-v0.2.28` は `176defa` を指す。
- `script/verify_release_readback.py --windows-tag win-v0.2.28 --windows-signing-gate beta --json` は99項目合格（Windows 0.2.28・未署名の全配布物を取り直してハッシュを照合、macOS 0.2.22（798）は不変）。`--windows-tag auto` は `win-v0.2.28` を選ぶ。GitHubのLatestは `v0.2.22-798` のまま。macOSの `macos-latest/appcast.xml` のSHA-256は公開前後で一致した。公開URLから取り直した `releases.win.json` と `SHA256SUMS-win.txt` は手元と一致した。
- リリースノートには、Windowsの設定の名前を「スクリーンショットの境界線」と書いた。Windowsの日本語のリソース（`Windows.UI.SettingsAppThreshold.ja-JP.pri`）で確かめた名前で、それまでPR #62の作業記録と `windows/README.md` に書いていた「スクリーンショットの枠」は誤りだったので、この記録と一緒に直した。

| 配布ファイル | SHA-256 |
| --- | --- |
| HoverPocketWin-win-Setup.exe | `5a08a07951ea3132e1a2b6417e6228a683858c276bfd750d93aab477eeae7f28` |
| HoverPocketWin-0.2.28-full.nupkg | `a1da50d749baab44e13aca51ce4d12a8a008cdffe2147378ab772c1e10ff573f` |
| HoverPocketWin-win-Portable.zip | `04be0d46e2f6db5837e00fe6cd45fc6580a81fe35aad60fcf39d8984c2319b15` |

## ダウンロード先

- 公式ページの日英のリンクと、READMEのリンクを0.2.28に替えた [36c9415](https://github.com/shotaro311/hover-pocket/commit/36c941599d9fa7691d5df118546e127b0e6e364b) をmainへpushした。[GitHub Pagesの配信](https://github.com/shotaro311/hover-pocket/actions/runs/50820946580) が成功した。
- 公式の2ドメインはCloudflare Worker `hoverpocket-site`。コミットした中身（LF）を取り出して `wrangler deploy` し、送ったのは変わった `index.html` の1ファイルだけ（version `7e6c5a2e-379d-4af1-888f-f293126dc2ed`）。
- [公式サイト](https://hoverpocket.s-original.com/)、[別ドメイン](https://hoverpocket.shotaromatsumoto.com/)、[GitHub Pages](https://shotaro311.github.io/hover-pocket/) の3か所で、トップページはコミットした中身と同じハッシュになり、2つのリンクが0.2.28を指す。プライバシーポリシーとサイト所有権確認のファイルは、3か所とも更新前と同じ。Setup.exeとPortable ZIPのリンクは配布物へ転送される（302）。

## この端末への反映と復旧方法

- ユーザーの「更新して」で、この端末の本番のアプリを0.2.27から0.2.28へ更新した（2026-12-21 23:54 JST）。録画中でないこと（ffmpegのプロセスがないこと）を確かめてから行った。アプリの起動時の確認は新しい版を知らせるだけなので（ダウンロードと適用はユーザーが確かめてから。`UpdaterService`）、0.2.27のときと同じ手順で適用した。
- 更新の前に、利用データ（`%APPDATA%\HoverPocket` のうちWebView2のプロファイル4つを除く分。サインイン情報のファイルと、`RouteChecks` の71フォルダーを含む）、素材ライブラリ（データベースはSQLiteのバックアップ機能で写し、整合性の検査はok）、インストール済みの0.2.27一式を、メインのチェックアウトの `artifacts/release-0.2.28-20261221/`（Git管理外、780.5MB）へ退避した。ファイル数はどれも元と一致した。戻すときに使う0.2.27の完全版は、0.2.27へ更新したときに公開先から取ったものを写し、0.2.27のフィードの大きさ・SHA-256・SHA-1と照合した。
- 公開先から取り直した0.2.28の完全版は、フィードの値と一致し、配信のときに作ったものとバイト単位で同じだった。0.2.27のときのスクリプト（版の表記だけ替えた）で `Update.exe apply --silent --waitPid 66028 --package ...` を起動してから、0.2.27（PID 66028）だけを終了した。Update.exe と、それが再起動するアプリには、作業用のシェルにだけある環境変数を外し、通常のログオンと同じ環境変数を渡した。
- Velopackのログでは、旧PIDを待てない警告（アクセス拒否。0.2.24と0.2.27のときと同じ）のあと続行し、`--veloapp-obsolete 0.2.27` と `--veloapp-updated 0.2.28` を経て「Package version 0.2.28 applied successfully」になった。約10秒で0.2.28（PID 19908）が起動し、応答している。
- 照合の結果:
  - `sq.version`、DLL（`0.2.28+176defa…`）、Windowsのアプリの一覧に出る版（`DisplayVersion`）は、どれも0.2.28。
  - インストール先の573ファイルは、完全版の `lib/app` と全部一致した。完全版にあってインストール先にないのは、Velopackが置き換える `HoverPocket.Shell_ExecutionStub.exe` と `Squirrel.exe` の2つ（いつもどおり）。
  - アプリの診断ログは `process.start` から約2秒で `shell.ready` になり、例外はない。起動時の枠なしの撮影の問い合わせ（`controls.preview.borderless`）は `Allowed` だった。旧アプリの子プロセス（Codex 2つとWebView2）は残っていない。
  - 利用データを更新の直前と直後で比べた。設定（44項目）、サインイン情報、付箋、タイマー、天気、素材ライブラリ（素材137件、9テーブル、`quick_check` ok）は変わっていない。消えたのは `RouteChecks` の71フォルダー（5,017ファイル）で、起動直後の最初の確認が、ごみ箱を通さずに消した（`RouteChecks` の最後の書き込みは起動の4秒後の23:54:25）。いま `RouteChecks` は空で、その確認自身のフォルダーも、`%TEMP%` の確認用のフォルダーも残っていない。消えたフォルダーの写しは、退避フォルダーの `Roaming-HoverPocket\CodexVoice\RouteChecks` にある。ほかに変わったのは、Codexの音声機能のログ、モデルの一覧のキャッシュ、一時フォルダー（起動のたびに作り直すもの）だけ。
  - インストール先のアプリで `--verify capabilities` と `--verify pc-monitor` が合格した（capabilitiesの結果は配信のときの検査と同じ。PC MonitorはCPU 124 W、GPU 2枚の電力を読めた）。この確認の前後で利用データは変わっていない。
- 戻す場合は、最新のデータを別に保存してから、`%LOCALAPPDATA%\HoverPocketWin\Update.exe apply --waitPid <動いているアプリのPID> --package <退避フォルダー>\rollback-0.2.27\HoverPocketWin-0.2.27-full.nupkg` を起動してアプリを終了する。データは必要なときだけ、退避フォルダーの `Roaming-HoverPocket` と `Local-AssetLibrary` から戻す。旧版への切り戻し自体は試していない。

## 未確認

- 公開した配布物そのものでの画面操作の検証。`--verify ui` は、CIが同じコミットから組んだもので合格している。
- 本番のアプリで、実際のメディアの窓に枠が出ないこと（この端末の起動時の許可の問い合わせは `Allowed`）。許可が拒否された場合と、Windows 10での動き。
