# 2026-12-21 Windows 0.2.28 配信

実施: Claude（Opus 5.5）。ユーザーの「配信して」で、[PR #61](https://github.com/shotaro311/hover-pocket/pull/61) と [PR #62](https://github.com/shotaro311/hover-pocket/pull/62) の修正を入れた [Windows 0.2.28 公開ベータ](https://github.com/shotaro311/hover-pocket/releases/tag/win-v0.2.28) を公開した。配信の作業はスクリプトの実行と照合なので、ほかのAIには頼まずClaudeが行った。macOSは変えていない。この端末の本番のアプリは更新していない（0.2.27のまま）。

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

## この端末

- この端末の本番のアプリは0.2.27のまま。更新はユーザーの指示を待つ。アプリの起動時の確認は、新しい版を見つけて知らせるだけで、ダウンロードと適用はユーザーが確かめてから行う（`UpdaterService`）。
- 0.2.28へ更新すると、最初の確認（音声がオンなら起動の約1秒後）で、`RouteChecks` に溜まった71フォルダーのうち作られてから1時間を過ぎたものが、ごみ箱を通さずに消える。ごみ箱を通したいときは、更新の前に[作業記録](2026-12-21_hover-pocket-windows-routechecks-cleanup.md)のコマンドを流す。

## 未確認

- 公開した配布物そのものでの画面操作の検証。`--verify ui` は、CIが同じコミットから組んだもので合格している。
- 本番のアプリで、実際のメディアの窓に枠が出ないこと。許可が拒否された場合と、Windows 10での動き。
- 0.2.27から0.2.28への更新（この端末ではまだ行っていない）。
