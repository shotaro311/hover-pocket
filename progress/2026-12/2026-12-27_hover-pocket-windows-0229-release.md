# 2026-12-27 Windows 0.2.29 配信

実施: Claude（Opus 5.6）。ユーザーの「取り込んで配信」で、[PR #63](https://github.com/shotaro311/hover-pocket/pull/63) を取り込み、[Windows 0.2.29 公開ベータ](https://github.com/shotaro311/hover-pocket/releases/tag/win-v0.2.29) を公開した。続けて、ユーザーの「公開できたら、このPCのアプリも更新して」で、この端末の本番のアプリも0.2.29へ更新した。macOSは変えていない。

## 内容

- AI Usageの不具合の直し、AI名のリンク、OpenAI APIのクレジット残高、PC Monitorのドライブの空き容量・PC全体の消費電力の目安・メインGPUの印。[作業記録](2026-12-27_hover-pocket-windows-usage-links-pc-status.md)
- 設定の窓を閉じたあとに届いた返事で落ちる競合の修正（PR #60、未取り込み）は入っていない。

## 版の更新とCI

- 版を0.2.29に上げ、`windows/README.md` に0.2.29の段落を足した [1ef9436](https://github.com/shotaro311/hover-pocket/commit/1ef943671f231edab65f736d377e68d251c72ac6) をmainへpushした。
- [Verify Windows](https://github.com/shotaro311/hover-pocket/actions/runs/52083287972) は1回目で全部の手順（`--verify ui` を含む）が合格した。

## 配布物

- 新しいworktree（`C:\Users\shotaro\handoff-claude\hp-release-0229`、`1ef9436`）で `publish_release.ps1`（beta）を実行した（78秒）。手順は0.2.28と同じで、FFmpegは照合済みのアーカイブ3つを写し、Google OAuthの値はインストール済みのDLLから同じプロセスの環境変数で渡した。ログと文字の出力ファイルに値が含まれないこと、新しいDLLの値がインストール済みと同じことを、値を出さずに確かめた。
- manifestは `embedded-and-verified` / `unsigned`、版は `0.2.29`、DLLの版は `0.2.29+1ef94367…`。チェックサム7件と、フィードのSHA-256・SHA-1・大きさが一致した。
- 完全版の中身を、インストール済み0.2.28（573ファイル）と比べた。なくなったファイルは0で、増えたのはVelopackの2つ（`HoverPocket.Shell_ExecutionStub.exe`、`Squirrel.exe`）だけ。UIの46ファイルはソースと一致した。
- 公開する版のアプリそのもので、マウスとキーボードを動かさない `--verify` を流し、capabilities、updater、pc-monitor、settings、controls、ai-usage（394項目）、voice、ui-model、broker が合格した。`--verify ui` はこのPCでは流さず、CIで確かめた。voiceの検査が `%TEMP%` に残したフォルダー1つは、ごみ箱へ移した。

## 公開前の確認

- Claudeの別の担当2人が、読み取りだけで、リリースノートとコードの照合と、0.2.28から更新したときの影響を調べた。止めるべき問題はなし。リリースノートの指摘（NVIDIA GPUがないPCでの表示、合計に含まないもの、アプリがないときの行き先、OpenAIの期限が出る条件、公式の方法ではないこと、使わないときの外し方）は、公開の前に直した。
- 次の版で直すもの（どれもまれな状態か、軽いもの）。ユーザーの判断で今は直さず、使って気づいた点と一緒に次の版でまとめて直す:
  - OpenAI APIは、使わない人にも最初から表示され、「未サインイン」に数えられる。残高の欄をすべて隠していた人にも出る。
  - OpenAIの読み取りがGemini・Colab・Museの前に入るので、platform.openai.com につながらない環境では、この3つの更新が最大25秒遅れる。
  - Geminiにサインインしていない人は、更新のための遷移が失敗すると「未サインイン」ではなく「接続できませんでした」になる。
  - どれか1台のドライブの問い合わせが戻らないと、空き容量がアプリの再起動まで更新されない。
  - NVIDIA GPUの一部だけが読めないPCでは、30秒ごとにドライバーの部品を読み込み直す。

## 公開

- 下書きのリリースで、8ファイルの大きさと、GitHubが計算したSHA-256が手元と一致することを確かめ、CIの合格のあと `--latest=false` で公開した（2026-12-27 17:53 JST）。タグ `win-v0.2.29` は `1ef9436` を指す。
- `script/verify_release_readback.py --windows-tag win-v0.2.29 --windows-signing-gate beta --json` は99項目合格。`--windows-tag auto` は `win-v0.2.29` を選ぶ。GitHubのLatestは `v0.2.22-798` のまま。macOSの `appcast.xml` は公開前後で同じ。
- 公開後のCI: [リンク更新後のVerify Windows](https://github.com/shotaro311/hover-pocket/actions/runs/52084196947) と公開物の読み直しは合格。[Verify Release Install and Rollback Transitions](https://github.com/shotaro311/hover-pocket/actions/runs/52084168951) はスクリプトの構文の検査だけが動いて合格し、実際のインストール・更新・切り戻しの検査はスキップされた。[Verify Pocket Contracts](https://github.com/shotaro311/hover-pocket/actions/runs/52084168929) はWindowsとUbuntuが合格、macOSはこの記録の時点で実行機の順番待ち。

| 配布ファイル | SHA-256 |
| --- | --- |
| HoverPocketWin-win-Setup.exe | `fef0559a2a9b7a892875d7c6b252894605e1be0e04b8309a526decbd6054f611` |
| HoverPocketWin-0.2.29-full.nupkg | `1ccc33670935ca482d361f86b6442e6220e4e6cb3098b1af42c09cdd37082d7b` |
| HoverPocketWin-win-Portable.zip | `79556feba38a45843cffd06317d704ee95275b5a7543532e7195290a993edecc` |

## ダウンロード先

- 公式ページの日英のリンクとREADMEのリンクを0.2.29に替えた [89156e4](https://github.com/shotaro311/hover-pocket/commit/89156e4) をmainへpushし、[GitHub Pagesの配信](https://github.com/shotaro311/hover-pocket/actions/runs/52084196976) が成功した。公式の2ドメインのCloudflare Worker `hoverpocket-site` には、コミットした中身（LF）を送った（変わったのは `index.html` だけ。version `10749a65-5546-43d7-9f10-43e2cc55abc2`）。
- [公式サイト](https://hoverpocket.s-original.com/)、[別ドメイン](https://hoverpocket.shotaromatsumoto.com/)、[GitHub Pages](https://shotaro311.github.io/hover-pocket/) の3か所で、トップページはコミットした中身と同じハッシュになり、リンクは0.2.29を指す。プライバシーポリシーとサイト所有権確認のファイルは更新前と同じ。Setup.exeとPortable ZIPのリンクは配布物へ転送される（302）。

## この端末への反映と復旧方法

- 録画中でなく、動作中のタイマーもないことを確かめ、利用データ（WebView2のプロファイル4つを除く315ファイル）、素材ライブラリ（データベースの整合性の検査はok）、インストール済みの0.2.28一式を、メインのチェックアウトの `artifacts/release-0.2.29-20261227/`（Git管理外、約0.9GB）へ退避した。
- 公開先から取り直した完全版は、フィードの値と一致し、組み立てたものと同じバイトだった。0.2.28のときと同じスクリプトで `Update.exe apply` を起動し、0.2.28（PID 37224）だけを終了した。約10秒で0.2.29（PID 75524）が起動し、応答している（17:54 JST）。
- 照合の結果:
  - `sq.version`、DLL、Windowsのアプリの一覧の版は、どれも0.2.29。インストール先の573ファイルは、完全版と全部一致した（完全版だけにあるのは、いつもの2つ）。
  - 診断ログは `process.start` から約1.3秒で `shell.ready` になり、例外はない。Velopackのログの警告は、旧PIDを待てないもの（アクセス拒否。いつもと同じ）と、自分自身を止めないというものだけ。
  - 利用データを更新の直前と直後で比べた。設定（44項目）、サインイン情報、付箋、タイマー、天気、素材ライブラリ（150件、9テーブル、`quick_check` ok）は変わっていない。変わったのは、Codexの音声機能のログ、モデルの一覧のキャッシュ、ロックと一時ファイルだけ。
  - インストール先のアプリで `--verify capabilities` と `--verify pc-monitor` が合格し、前後で利用データは変わっていない。
- 戻す場合は、最新のデータを別に保存してから、`%LOCALAPPDATA%\HoverPocketWin\Update.exe apply --waitPid <動いているアプリのPID> --package <退避フォルダー>\rollback-0.2.28\HoverPocketWin-0.2.28-full.nupkg` を起動してアプリを終了する。旧版への切り戻し自体は試していない。

## 未確認・残り

- 本番のアプリでのOpenAI APIのサインイン（設定の「AI」→「AI使用状況」で本人が行う。確認用のサインインは引き継がれない）。
- 本番のパネルの見た目と、AI名の実際のクリック。`--verify ui` は、CIが同じコミットから組んだもので合格している。
- [作業記録](2026-12-27_hover-pocket-windows-usage-links-pc-status.md)の「未確認・残り」にあるもの（OpenAIのログインの期限切れ後の更新、Geminiの再発、消費電力とコンセントの実測の照合など）。
