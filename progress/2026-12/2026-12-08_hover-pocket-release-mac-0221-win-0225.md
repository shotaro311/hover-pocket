# 2026-12-08 macOS 0.2.21 配信と Windows 0.2.25 の配信依頼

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

## Windows 0.2.25（未公開）

- Windows機のCodex（会話 `01a255f4-7e11-7cb0-a998-0e52d2b28217`）に、`3a4d7d4` からの配信（beta区分、`--latest=false`）、公開後の読み戻し、このPCへの適用を依頼した。
- 依頼の途中でWindows機に接続できなくなった（codex-peerとSSHの両方でタイムアウト）。この時点でGitHubに `win-v0.2.25` は無い。Windows側の作業がどこまで進んだかは未確認。

## 残り

- Windows機の接続を戻し、Codexの作業の結果（配布物の作成、Release、このPCへの適用）を確かめる。途中で止まっていれば続きを依頼する。
- macOSの本番アプリで、パネル切り替えとGemini欄の表示を確かめる（修正入りの手元用アプリではユーザーが確かめた）。
