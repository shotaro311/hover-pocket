# 2026-12-08〜09 macOS 0.2.21 と Windows 0.2.25 の配信

実施: Claude（Opus 5.5）。ユーザーの「本番反映して」による。

## 内容

- macOS: パネル内のツール切り替えの軽量化（[作業記録](2026-12-08_hover-pocket-mac-panel-switch.md)）と、AI UsageのGemini読み取りの修正（[作業記録](2026-12-08_hover-pocket-windows-gemini-usage.md)）。
- Windows: AI UsageのGemini読み取りの修正（同じ作業記録）。

## レビュー

別社AIのレビューは受けていない。共通ルール（`~/.codex/AGENTS.md` 5章「レビューを通っていない重要な成果物は、公開や採用へ進めない」）より、同じルール冒頭の「今回のユーザー指示を優先する」に従い、ユーザーの明示の指示で配信した。ユーザーには配信前に伝えた。

## コミットとCI

- `8d150ba`（パネル切り替え）、`4ad5d01`（macOSのGemini）、`bc4704d`（WindowsのGeminiと版0.2.25）、`3a4d7d4`（作業記録）をmainへpush。Verify WindowsとVerify macOS Capabilitiesが成功。

## macOS 0.2.21（795）

- `APP_VERSION=0.2.21 APP_BUILD=795 NOTARYTOOL_PROFILE=hover-pocket ./script/publish_github_release.sh` が終了コード0。Apple公証は `Accepted`、staple、Gatekeeperに合格。
- [macOS 0.2.21（795）](https://github.com/shotaro311/hover-pocket/releases/tag/v0.2.21-795) を公開。タグは `3a4d7d4`。公開ZIPは35,221,564バイト、sha256:48cf27eefbb9c8bcec7e6bffe313f94876653f7fb58a96f467828df8c3f4dd25。`macos-latest` の更新フィードも795へ。
- 公開後の `verify_release_readback.py --windows-signing-gate beta` は99項目で `passed`（macOS 0.2.21・795、Windowsは0.2.24のまま）。`verify_published_macos.sh` は、深い署名検証、staple、Gatekeeper（Notarized Developer ID）に合格。
- このMacの更新前の退避: `~/Library/Application Support/HoverPocketReleaseBackups/2026-12-08-build-mac-0.2.21.O1ucy4/`（素材DBのバックアップと整合性ok、利用者データ、設定、インストール済み0.2.20、252MB）。
- このMacの更新: GitHubから取り直したZIPのSHA-256が手元の公証済みZIPと一致、展開したアプリの署名とGatekeeperに合格。手元用アプリ（PID 63933、本番0.2.20の代わりに動いていたもの）を通常の方法で終了し、0.2.20のアプリをゴミ箱へ移して0.2.21を置いた。PID 77117で起動。インストール先と展開物は137ファイルのハッシュが一致。
- データ: 素材DBは整合性okで全テーブルの件数が更新前と一致。利用者データのファイル数は、Codexの作業用データベースの一時ファイル（-wal・-shm）の増減を除き一致。設定53項目のうち変わったのはSparkleの `SULastCheckTime` だけ。

## Windows 0.2.25

- Windows機のCodex（会話 `01a255f4-7e11-7cb0-a998-0e52d2b28217`）に、`3a4d7d4` からの配信（beta区分、`--latest=false`）、公開後の読み戻し、このPCへの適用を依頼した。
- 1回目は途中でWindows機に接続できなくなった（codex-peerとSSHの両方でタイムアウト。PCの再起動かスリープ復帰とみられる）。中断前は、worktreeを指定コミットに合わせ、ビルドと退避を始めたところまで。配布物の出力先は空、タグと下書きは無く、0.2.25の適用記録も無かった（Codexの報告）。
- 接続が戻ってから続きを依頼し、Codexが同じworktreeの新しい出力先（`C:\Users\shotaro\handoff-claude\hp-win-0225-release\dist\recovery-0225\releases\0.2.25`）で作り直して公開した。下書きの8配布物は大きさとSHA-256が手元と一致。完全版 `HoverPocketWin-0.2.25-full.nupkg` は180,554,403バイト、SHA-256 `21A34123F4FA9ADFB55C7F60FF15A258FC41016701879A9B92B176F0AC1E0EE4`。
- [Windows 0.2.25](https://github.com/shotaro311/hover-pocket/releases/tag/win-v0.2.25) は公開済み、タグは `3a4d7d4`、配布物8件、GitHub Latestは `v0.2.21-795` のまま（Claudeが `gh` で確かめた）。`verify_release_readback.py --windows-tag win-v0.2.25 --windows-signing-gate beta` は、Codexの実行とClaudeの実行のどちらも99項目で `passed`（macOS 0.2.21・795、Windows 0.2.25）。`macos-latest` の `appcast.xml` は公開前後で一致（Codexの報告）。
- このPCへの適用（Codex）: 退避 `C:\Users\shotaro\HoverPocketBackups\20261209-win-0.2.25`（816,682,426バイト、Claudeが大きさを確かめた）、中断前の部分退避 `...\20261208-win-0.2.25`（612ファイル）も残した。録画中でないことを確かめ、`Update.exe apply` は終了コード0。PIDは36796（0.2.24）から45472（0.2.25）。ClaudeがSSHで、PID 45472の版が `0.2.25+3a4d7d4…` であることを確かめた。
- データ（Codexの報告）: 素材原本66件、素材DBの全9テーブル、設定、OAuth、付箋、タイマー、天気、クリップボードは更新前と一致し、DBの整合性検査に合格。差があったのは `CodexVoice` の起動確認用ファイル、ログ、モデルのキャッシュだけ。
- 本番パネルのGemini欄の数値は、パネルが自動で閉じて読み取れず未確認。

## 残り

- Windowsの本番パネルで、Gemini欄に使用率が出ることを確かめる。
- macOSの本番アプリで、パネル切り替えとGemini欄の表示を確かめる（修正入りの手元用アプリではユーザーが確かめた）。
