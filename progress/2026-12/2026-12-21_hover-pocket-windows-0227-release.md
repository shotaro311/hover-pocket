# 2026-12-21 Windows 0.2.27 配信

実施: Claude（Opus 5.5）。ユーザーの「取り込んで」で [PR #59](https://github.com/shotaro311/hover-pocket/pull/59) をmainへ取り込み、「配信して」で [Windows 0.2.27 公開ベータ](https://github.com/shotaro311/hover-pocket/releases/tag/win-v0.2.27) を公開した。配信の作業はスクリプトの実行と照合なので、ほかのAIには頼まずClaudeが行った。macOSは変えていない。

## 内容

- PC Monitor（CPUとメモリの使用率、CPUの電力、NVIDIA GPUの使用率・電力・VRAM、CPUとGPUの電力の合計）、Capture（素材ライブラリを出していなくても撮れる。保存先は設定で素材ライブラリかフォルダー）、日本の地点の天気（気象庁の予報とアメダスの観測）、付箋の空いた場所のダブルクリック。詳細は [作業記録](2026-12-21_hover-pocket-windows-monitor-capture-weather-sticky.md)。

## 取り込みと版の更新

- PR #59 は、CIが合格した先頭 `ad43b5e` から変わっていないことを条件に、スカッシュで取り込んだ（[143458d](https://github.com/shotaro311/hover-pocket/commit/143458d767702103df16d352f7515d63bddb3860)）。`143458d` のファイルの木は `ad43b5e` と一致した。mainへのpushで Verify Windows と Verify Pocket Contracts が成功した。
- 版を0.2.27に上げ、`windows/README.md` に0.2.27の段落を足した [4c4077b](https://github.com/shotaro311/hover-pocket/commit/4c4077b1d62f1a961027d34a9de73b94ab160d7b) をmainへpushした。[Verify Windows](https://github.com/shotaro311/hover-pocket/actions/runs/50757636334) が成功した。Verify Pocket Contracts は対象のパスではないため走らない。

## 配布物

- 新しいworktree（`C:\Users\shotaro\handoff-claude\hp-release-0227`、`4c4077b`）で `publish_release.ps1`（beta）を実行した。FFmpegは、メインのチェックアウトにある照合済みのアーカイブ3つを写し、スクリプトがSHA-256を照合した。
- Google OAuthの値は、インストール済み0.2.26のDLLのメタデータから読み取りだけで取り出し、同じプロセスの環境変数で渡した。ログと文字の出力ファイルに値が含まれないこと、新しいパッケージのDLLの値がインストール済みと同じことを、値を出さずに確かめた。
- manifestは `embedded-and-verified` / `unsigned`、版は `0.2.27`、DLLの版は `0.2.27+4c4077b1d62f…`。チェックサム7件と、フィードのSHA-256・SHA-1が一致した。ビルドの警告は0。
- 完全版のパッケージの中身を、インストール済み0.2.26（567ファイル）と比べた。なくなったファイルは0。増えたのは新しいUIの6ファイル（`capture.js`・`capture.css`・`pc-monitor.js`・`pc-monitor.css`・`capture-settings.js`・`sticky.verify.js`）と、インストール時にVelopackが置き換える2つ（`HoverPocket.Shell_ExecutionStub.exe`、`Squirrel.exe`）。MediaToolsの14ファイルが入っている。UIの46ファイルはソースと一致した。
- 公開する版のアプリそのもの（publishの出力）で `--verify` を流し、capabilities、pc-monitor（この端末でCPU 59 W、GPU 2枚の値）、capture-destination、weather（267項目）、updater、settings、sticky、ui（144秒、1回で全部合格）が合格した。

## 公開

- 下書きのリリースを作り、8ファイルの大きさと、GitHubが計算したSHA-256が手元と一致することを確かめてから、`--latest=false` で公開した（2026-12-21 17:19 JST）。タグ `win-v0.2.27` は `4c4077b` を指す。
- `script/verify_release_readback.py --windows-tag win-v0.2.27 --windows-signing-gate beta --json` は99項目合格（Windows 0.2.27・未署名、macOS 0.2.22（798）は不変）。`--windows-tag auto` は `win-v0.2.27` を選ぶ。GitHubのLatestは `v0.2.22-798` のまま。macOSの `macos-latest/appcast.xml` のSHA-256は公開前後で一致した。公開URLから取り直した `releases.win.json` と `SHA256SUMS-win.txt` は手元と一致した。

| 配布ファイル | SHA-256 |
| --- | --- |
| HoverPocketWin-win-Setup.exe | `f02ba33bb62c6f6eacfdcd8383a6cedf376554bb7cf3a7ba6c780cff54c89234` |
| HoverPocketWin-0.2.27-full.nupkg | `c1f99fa69ddf420027454b6338d54e8282c1779dd7d4005903b68df1a09de97d` |
| HoverPocketWin-win-Portable.zip | `6a63b1bb3d62d43a3f0c81cc44d075db6b93d7b1d948260324eb9d537cdc3c6d` |

## ダウンロード先

- 公式ページの日英のリンクと、READMEのリンク（0.2.24のままだった）を0.2.27に替えた [5ac9dd1](https://github.com/shotaro311/hover-pocket/commit/5ac9dd184ab53b7438580274293558804a430da7) をmainへpushした。[GitHub Pagesの配信](https://github.com/shotaro311/hover-pocket/actions/runs/50759322260) が成功した。
- 公式の2ドメインはCloudflare Worker `hoverpocket-site`（`wrangler.jsonc`）。このWindowsのworktreeは改行をCRLFにして取り出すため、コミットした中身（LF）を取り出して `wrangler deploy` した。送ったのは変わった `index.html` の1ファイルだけ（version `553d49d2-efcb-461d-bf6a-77bce5328ef9`）。
- [公式サイト](https://hoverpocket.s-original.com/)、[別ドメイン](https://hoverpocket.shotaromatsumoto.com/)、[GitHub Pages](https://shotaro311.github.io/hover-pocket/) の3か所で、トップページの2つのリンクが0.2.27になり、トップページはコミットした中身と同じハッシュになった。プライバシーポリシーとサイト所有権確認のファイルは、3か所とも更新前と同じハッシュ。

## この端末への反映と復旧方法

- ユーザーの「更新して」で、この端末の本番のアプリを0.2.26から0.2.27へ更新した（2026-12-21 17:42 JST）。録画中でないこと（ffmpegのプロセスがないこと）を確かめてから行った。
- 更新の前に、利用データ（`%APPDATA%\HoverPocket` のうちWebView2のプロファイル4つを除く分。サインイン情報のファイルを含む）、素材ライブラリ（データベースはSQLiteのバックアップ機能で写し、整合性の検査はok）、インストール済みの0.2.26一式を、メインのチェックアウトの `artifacts/release-0.2.27-20261221/`（Git管理外、771.3MB）へ退避した。ファイル数はどれも元と一致した。戻すときに使う0.2.26の完全版も公開先から取り、フィードの大きさ・SHA-256・SHA-1と照合した。
- 公開先から取り直した0.2.27の完全版は、フィードの値と一致し、配信のときに作ったものとバイト単位で同じだった。`Update.exe apply --silent --waitPid 19000 --package ...` を起動してから、0.2.26（PID 19000）だけを終了した。Update.exe と、それが再起動するアプリには、作業用のシェルにだけある環境変数を外し、通常のログオンと同じ環境変数を渡した。
- Velopackのログでは、旧PIDを待てない警告（アクセス拒否。0.2.24のときと同じ）のあと続行し、`--veloapp-obsolete 0.2.26` と `--veloapp-updated 0.2.27` を経て「Package version 0.2.27 applied successfully」になった。約10秒で0.2.27（PID 42628）が起動し、応答している。
- 照合の結果:
  - `sq.version`、DLL（`0.2.27+4c4077b…`）、Windowsのアプリの一覧に出る版（`DisplayVersion`）は、どれも0.2.27。
  - インストール先の573ファイルは、完全版の `lib/app` と全部一致した。完全版にあってインストール先と一致しないのは、Velopackが置き換える `HoverPocket.Shell_ExecutionStub.exe` と `Squirrel.exe` の2つ（いつもどおり）。
  - アプリの診断ログは `process.start` から1.3秒で `shell.ready` になり、例外はない。旧アプリのWebView2の子プロセスは残っていない。
  - 利用データを更新の直前と直後で比べた。設定（44項目）、サインイン情報、付箋、タイマー、天気、素材ライブラリ（素材134件、9テーブル、`quick_check` ok）は変わっていない。変わったのは、クリップボードの履歴（更新の前と後に1件ずつ新しいコピーが入り、上限で古い2件が押し出された）と、Codexの音声機能のログと一時フォルダー（起動のたびに作り直すもの）だけ。
  - インストール先のアプリで `--verify capabilities` と `--verify pc-monitor` が合格した（CPU 203 W、GPU 2枚の電力を読めた）。この確認の前後で利用データは変わっていない。
- 戻す場合は、最新のデータを別に保存してから、`%LOCALAPPDATA%\HoverPocketWin\Update.exe apply --waitPid <動いているアプリのPID> --package <退避フォルダー>\rollback-0.2.26\HoverPocketWin-0.2.26-full.nupkg` を起動してアプリを終了する。データは必要なときだけ、退避フォルダーの `Roaming-HoverPocket` と `Local-AssetLibrary` から戻す。旧版への切り戻し自体は試していない。

## 残り

- 本番のアプリでは、ツールの並びの最後にPC MonitorとCaptureが出ること、Captureのスクリーンショットが素材ライブラリへ保存されること（134件から135件、915×88のPNG、18:09）を確かめた。確認で撮った画像はライブラリに残している。録画、フォルダーへの保存、保存できないときのトレイの通知は未確認。録画の確認は、ユーザーの中断で途中でやめた。
- 設定の窓を閉じたあとに返事が届いて落ちる、以前からの競合（CIで1回だけ出た）は直していない。
