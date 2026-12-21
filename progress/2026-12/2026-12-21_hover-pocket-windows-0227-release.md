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

## 残り

- この端末の本番のアプリ（0.2.26）はまだ更新していない。アプリは起動時に更新を確かめ、見つかればダウンロードの前と適用の前に確認を出す。
- 本番のアプリでの撮影（Captureからフォルダーへの保存、保存できないときのトレイの通知）は未確認。
- 設定の窓を閉じたあとに返事が届いて落ちる、以前からの競合（CIで1回だけ出た）は直していない。
