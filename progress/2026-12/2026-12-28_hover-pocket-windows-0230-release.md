# 2026-12-28 Windows 0.2.30 配信

実施: Claude（Opus 5.6）。ユーザーの「#60も入れて配信」で、[PR #60](https://github.com/shotaro311/hover-pocket/pull/60) を取り込み、[Windows 0.2.30 公開ベータ](https://github.com/shotaro311/hover-pocket/releases/tag/win-v0.2.30) を公開した。続けて、ユーザーの「更新する」で、この端末の本番のアプリも0.2.30へ更新した。macOSは配信していない。

## 内容

- 設定の窓を閉じた直後に、遅れて届いた返事でアプリが終了することがある不具合の修正（PR #60）。[作業記録](2026-12-21_hover-pocket-windows-settings-late-reply.md)
- 計算リソースの監査のうち、Windowsのアプリに関わる3件（PR #67・#68・#69）。[作業記録](2026-12-27_hover-pocket-compute-wins.md)
- 0.2.29の配信記録にある「次の版で直すもの」の5件は入っていない（ユーザーが使って気づいた点と一緒に直す予定のため）。

## PR #60の取り込み

- 最新のコミット（`2c3aa9b`）のCI、Gemini 4 Neonのレビュー2回、GitHub上のCodexの自動レビューは、12月21日に済んでいる。
- 取り込む前に、差分を読み直し、その時点のmain（`28c8ae5`）と合わせてReleaseでビルドした（警告0）。`--verify settings` は2回とも合格し、PR #60で足した3つの確認も通った。`ui-model` と `capture-destination` も合格。
- スカッシュで取り込んだ（`8a7da64`）。取り込んだあとのmainは、このとき試した中身と一致した。

## 版の更新とCI

- 版を0.2.30に上げ、`windows/README.md` に0.2.30の段落を足した [6ef4b42](https://github.com/shotaro311/hover-pocket/commit/6ef4b425c588c990a3ef58cfda3a7ecbf15f769e) をmainへpushした。
- [Verify Windows](https://github.com/shotaro311/hover-pocket/actions/runs/52127473919) は1回目で全部の手順（`--verify settings` と `--verify ui` を含む）が合格した。1つ前のPR #60のコミットのCIも合格。

## 配布物

- 新しいworktree（`C:\Users\shotaro\handoff-claude\hp-release-0230`、`6ef4b42`）で `publish_release.ps1`（beta）を実行した（27秒）。手順は0.2.29と同じ。Google OAuthの値はログと文字の出力に含まれず、新しいDLLの値はインストール済みのものと同じ（値は出していない）。
- manifestは `embedded-and-verified` / `unsigned`、版は `0.2.30`、DLLの版は `0.2.30+6ef4b425…`。チェックサム7件と、フィードのSHA-256・SHA-1・大きさが一致した。
- 完全版の中身を0.2.29の完全版と比べた。増減したファイルは0。変わったのは、アプリの本体と部品（`HoverPocket.Shell`・`HoverPocket.Assets`・`HoverPocket.CodexSandboxSetup.Contracts`）、版の情報、ペアリング補助（ソースは同じで、組み直しによる差）だけ。UIの46ファイルはソースと一致した。
- 公開する版のアプリそのもので、マウスとキーボードを動かさない `--verify` を流し、capabilities、updater、pc-monitor、settings、ui-model、capture-destination、broker、controls、voice、ai-usage（394項目） が合格した。`--verify ui` はこのPCでは流さず、CIで確かめた。
- 実際の画面での収録の検証は、版を上げる前の同じ収録のコードで、12月27日に合格している。

## 公開

- 下書きのリリースで、8ファイルのGitHubが計算したSHA-256が手元と一致することを確かめ、CIの合格のあと `--latest=false` で公開した（2026-12-28 00:12 JST）。タグ `win-v0.2.30` は `6ef4b42` を指す。
- `script/verify_release_readback.py --windows-tag win-v0.2.30 --windows-signing-gate beta --json` は99項目合格。`--windows-tag auto` は `win-v0.2.30` を選ぶ。GitHubのLatestは `v0.2.22-798` のまま。macOSの `appcast.xml` は公開前後で同じ。
- 下の3ファイルは、公開先からサインインなしで取り直し、手元と同じSHA-256になることも確かめた。
- リリースノートは、PR #60・#67・#68・#69の説明と照らし合わせて自分で確かめた。ほかのAIには見せていない。

| 配布ファイル | SHA-256 |
| --- | --- |
| HoverPocketWin-win-Setup.exe | `22e69301ed16cb3e8c057bf707af70a29b17a1b42586ef6c75a1c8d3687fb06d` |
| HoverPocketWin-0.2.30-full.nupkg | `58c0abcccbddc94ce609f1a166712b697bbb5c6419707c38dbe9dfb96e4f0afe` |
| HoverPocketWin-win-Portable.zip | `b5c449be75b8e1b15f259c2e65dc1e4e3fa5b7e4d3bde0e9bc6cd049c57bbea7` |

## ダウンロード先

- 公式ページの日英のリンクとREADMEのリンクを0.2.30に替えた [c624526](https://github.com/shotaro311/hover-pocket/commit/c624526c94ed99d32a88c531f3ba00f88e088186) をmainへpushし、[GitHub Pagesの配信](https://github.com/shotaro311/hover-pocket/actions/runs/52128526868) が成功した。公式の2ドメインのCloudflare Worker `hoverpocket-site` には、コミットした中身（LF）を送った（変わったのは `index.html` だけ。version `82570fe4-d153-4126-be27-7f83e0c71944`）。
- [公式サイト](https://hoverpocket.s-original.com/)、[別ドメイン](https://hoverpocket.shotaromatsumoto.com/)、[GitHub Pages](https://shotaro311.github.io/hover-pocket/) の3か所で、3つのページはどれもコミットした中身と同じハッシュになり、リンクは0.2.30を指す。Setup.exeとPortable ZIPのリンクは配布物へ転送される（302）。

## この端末への反映と復旧方法

- ユーザーの「更新する」で、この端末の本番のアプリも0.2.29から0.2.30へ更新した（2026-12-28 01:15 JST）。
- 収録中のファイルと動作中のタイマーがないことを確かめ、利用データ（WebView2のプロファイル4つを除く319ファイル）、素材ライブラリ（データベースの整合性の検査はok）、インストール済みの0.2.29一式を、メインのチェックアウトの `artifacts/release-0.2.30-20261228/`（Git管理外、約1.3GB）へ退避した。
- 公開先から取り直した完全版は、フィードの値と一致し、組み立てたものと同じバイトだった。0.2.29のときと同じスクリプトで `Update.exe apply` を起動し、0.2.29（PID 75524）だけを終了した。約5秒で0.2.30（PID 26668）が起動し、応答している。
- 照合の結果:
  - `sq.version`、DLL、Windowsのアプリの一覧の版は、どれも0.2.30。インストール先の573ファイルは、完全版と全部一致した（完全版だけにあるのは、いつもの2つ）。
  - 診断ログは `process.start` から約1.3秒で `shell.ready` になり、例外はない。Velopackのログの警告は、いつもと同じもの（旧PIDを待てない、自分自身を止めない）だけ。
  - 利用データを更新の直前と直後で比べた。設定（44項目）、サインイン情報、付箋、タイマー、天気、素材ライブラリ（155件、9テーブル、`quick_check` ok）は変わっていない。変わったのは、Codexの音声機能のログ、モデルの一覧のキャッシュ、ロックと一時ファイルだけ。
  - インストール先のアプリで `--verify capabilities` と `--verify pc-monitor` が合格し、設定と素材ライブラリは変わっていない。
  - 待機中の60秒間、アプリの読み書きとほかのファイル操作はどれも0回だった（同期はオフ。0.2.29までは3秒ごとに約70回）。CPUは60秒で約47ミリ秒（1コアの約0.08%）で、計測の刻み（約16ミリ秒）が粗く、0.2.29との差は確かめられていない。
- 戻す場合は、最新のデータを別に保存してから、`%LOCALAPPDATA%\HoverPocketWin\Update.exe apply --waitPid <動いているアプリのPID> --package <退避フォルダー>\rollback-0.2.29\HoverPocketWin-0.2.29-full.nupkg` を起動してアプリを終了する。旧版への切り戻し自体は試していない。

## 未確認・残り

- 旧版への切り戻し。
- 本番のパネルの見た目と、設定の窓を閉じる操作（どちらも `--verify` とCIでは合格している）。
- 数分以上の長い収録でのメモリと、共有フォルダーを使った本番の同期での動き。
- macOS版の配信（#71・#73はmainに入っているが、未配信）。
