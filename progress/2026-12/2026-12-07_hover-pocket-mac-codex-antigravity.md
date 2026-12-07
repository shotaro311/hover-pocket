# 2026-12-07 macOS: Codexの読み取り失敗の修正とAntigravity欄の追加（macOS 0.2.20として配信）

## 目的

本番のmacOS 0.2.19の設定「AI」で、Codexが「読み取りエラー」になり「再試行」で「ChatGPTログインを完了できませんでした。」と出る、Antigravityの使用量が表示されない、という2点をユーザーが直してほしいと依頼した。実装はCodex（gpt-6.2-astra / high）、レビューはGemini 4 Neon（xhigh、agy）というユーザーの指定。調査・設計・検収はClaude。

## 原因

- Codex: ChatGPTアプリ（26.1120.50957）で同梱のCodexが `Contents/Resources/codex` から `Contents/Resources/codex-cli/bin/codex` へ移り、HoverPocketの第1候補が無くなった。次の候補 `/opt/homebrew/bin/codex` はnodeのスクリプトで、Finderから起動したアプリのPATH（`/usr/bin:/bin:/usr/sbin:/sbin`）ではnodeが見つからず、app-serverが初期化の前に終了していた。同じ環境変数で再現した。アカウントはサインイン済みで、新しいパスの実行ファイルでは `account/read` と `account/rateLimits/read` が成功する。
- 「ChatGPTログインを完了できませんでした。」: 認証は `~/.codex/auth.json` へのリンクを使う設計で、アプリ内のログインは使えない。それなのに、使用状況が読めないと設定画面が「ChatGPTでログイン」を出していた。
- Antigravity: macOS版には欄が未実装。加えて、このMacのGemini Peer（9月の版）は `GET /history/api/usage` に404を返していた。

## 変えたこと（HoverPocket、macOSだけ）

- Codexの候補の先頭に新しい同梱パスを足し（旧パスは残す）、子プロセスへ渡すPATHに `/opt/homebrew/bin`、`/usr/local/bin`、`~/.local/bin` を末尾へ補う。
- 設定のCodexの行: サインイン済みで読めないときは「再確認」。アプリ内ログインが使えないときはCodexアプリでのログインを案内。アカウント確認の失敗は「再確認」、ログインの失敗だけ「再試行」。読み取り中・確認中は「再確認」を押せない。CLIを起動できないときは「Codex CLIを起動できませんでした。」。
- 7つ目のサービス「Antigravity」（サブスクの利用枠の末尾）。Windows版と同じ契約でGemini Peer（`127.0.0.1:17848`）から5時間枠・1週間枠を読む。新しい値はそのまま、古いときと更新ボタンで読み直しを頼む。Peer停止、接続不可、タイムアウト、記録なし、読み直し失敗、5分超、値なし、契約違いを理由つきで出し、0%や「更新」と見せない。5分を過ぎたら古い値へ描き直す。
- Windows版と違う点: GETの応答が契約違い（256 KiB超、JSONでない、版違い、`sample` キーなし）のときは読み直しを頼まない。
- `docs/requirement/requirements.md` のAntigravityの段落と、`README.md` のCodexの検出順を更新。

## このMacのGemini Peerの更新（ユーザーの承認「更新する」）

- `~/code/worktrees/codex-peer-gemini-completion` を `origin/codex/gemini-peer-completion`（`2fbf890`）へ進め、`npm ci`、テスト124件（合格123、スキップ1）。
- `~/.gemini-peer/` へ新しい `gemini-peer-server.mjs`、`gemini-usage-collector.mjs`、`node_modules/node-pty` を置き、`~/.gemini/antigravity-cli/settings.json` に `statusLine`（収集スクリプト）を足した。退避: `~/.gemini-peer/gemini-peer-server.before-usage-20261207.mjs`、`~/.gemini/antigravity-cli/settings.before-usage-20261207.json`。`launchctl kickstart -k` で再起動した（実行中の依頼は0件）。
- 最初の読み直しは失敗した。原因はnode-pty 1.1.0のmacOS用 `prebuilds/darwin-arm64/spawn-helper` に実行権限が無いこと。`chmod 755` のあと、`POST /history/api/usage/refresh` が成功し、`gemini-5h` と `gemini-weekly` の値とリセット時刻、モデル名、agy 1.5.25が返った。
- 戻し方: Peerを止め、退避した2ファイルを戻し（settingsは `statusLine` の欄だけ戻す）、起動し直す。

## 検証

- `./script/build_and_run.sh --verify-ai-usage`: 警告0、AI Usage 304項目とチャットのログイン表示の回帰が合格（変更前は205）。追加分は、Codexの候補とPATH、`secondary: null` の応答、設定のCodex行の全分岐、起動失敗、Antigravityの解析、偽のPeerでの読み方、実際のURLSessionでの接続拒否、5分の境界とタイマー、7サービスの描画。
- `script/verify_voice_foundation.py`、`script/verify_pocket_contracts.py`（15スキーマ、72 fixture）、`git diff --check` が合格。`windows/` の差分は0。
- 修正後のビルドで `.build/debug/HoverPocket --require-codex-app-server-ready` が合格（新しい同梱Codexへ実際につながる）。
- `.build/ai-usage-verification/` の設定と一覧の画像を読み、Antigravityの行と理由の表示を確かめた（架空データ）。

## レビュー（Gemini 4 Neon / xhigh、agyの新しい会話、差分を本文で渡して読むだけ）

- 1回目: 重大3件（契約違いのGETでもPOSTする、設定のCodex行でボタンも案内も出ない経路、期限切れタイマーが1回きり）、要修正5件、提案3件。採用分をAstraが直した。不採用は、PATHの末尾スラッシュの正規化、プロキシ辞書の書き換え、パネルでのモデル名の出し方。古い値・記録なし・読み直し失敗・値なしで自動でも読み直しを頼む挙動は、Windows版と同じ仕様として残した。
- 2回目: 8件中6件が解消、2件が一部。新しい重大・要修正はなし。一部のうち「`sample` キーのない応答でPOSTする」はClaudeが直して検証に足した。「値のない記録の見出しが『HH:mm の値』になる」は、Windows版と同じ仕様なので変えていない。
- 2回目のあとのClaudeの修正（パーサー1か所、検証1件、検証のポートの作り方）はNeonの確認を受けていない。

## macOS 0.2.20（789）の配信（ユーザーの承認「配信まで進める」）

- `f49f37a` をmainへpushしてから、`APP_VERSION=0.2.20 APP_BUILD=789 NOTARYTOOL_PROFILE=hover-pocket ./script/publish_github_release.sh` を実行した（終了コード0）。Developer ID署名、Apple公証 `bcbc7e0d-2fe6-4160-8421-fb5335f4c0c2` は `Accepted`、staple、Gatekeeperに合格。
- [macOS 0.2.20（789）](https://github.com/shotaro311/hover-pocket/releases/tag/v0.2.20-789) を公開。タグは `f49f37a`。版付きReleaseの4ファイルと `macos-latest` の更新フィードを789へ更新した。公開ZIPは35,210,925バイト、sha256:71cd7d717fdf2c01367a934cd72be3e0d1cedcda6bbafdec7b7c9c3a0e678aeb。
- 公開後の `verify_release_readback.py --windows-signing-gate beta` は99項目合格（macOSは789のZIPを取り直してハッシュとSparkleのEd25519署名を照合、Windowsは `win-v0.2.24` の全配布物が一致）。`verify_published_macos.sh` は、深い署名検証、stapleの検証、Gatekeeper、フィードと手動用ZIPのバイト一致、Team IDに合格（1回目は通信のタイムアウトで、やり直して合格）。
- このMacの更新前の退避: `~/Library/Application Support/HoverPocketReleaseBackups/2026-12-07-build-789.Y1HBsN/`（利用者データ、設定、インストール済み0.2.19、素材DBのバックアップと整合性ok、222MB）。
- このMacの更新（ユーザーの承認「入れ替えて」）: 手元の公証済みZIPのSHA-256がGitHubの公開物と一致することを確かめ、展開したアプリの署名とGatekeeper（Notarized Developer ID）に合格。0.2.19（PID 13078）を通常の方法で終了し、旧アプリをゴミ箱へ移して0.2.20を置いた。PID 58070で起動、インストール先は展開物と全ファイル一致、署名の検証に合格。
- データ: 素材DBは整合性okで全テーブルの件数が更新前と一致。付箋・タイマー・クリップボード・チャット・自作ツールのファイル数は一致。設定53項目のうち変わったのはSparkleの `SULastCheckTime` だけ。

## 残り

- 本番アプリの設定「AI」とパネルで、CodexとAntigravityの実データが表示されることの目での確認（Claudeは画面を操作できず未確認）。
- codex-peer側: `docs/gemini-usage.md` にmacOSの手順（`spawn-helper` の実行権限）とMacでの受入結果を足すこと。インストーラーがこの3ファイルを配らないこと。別プロジェクトなので手を付けていない。
