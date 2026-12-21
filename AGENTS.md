# HoverPocket Agent Instructions

このリポジトリで作業する AI エージェントは、実装前に次を読む。

## 必読

- `progress/progress.md`: 現在の状態、直近の検証、未完了事項を確認する。
- `docs/requirement/requirements.md`: HoverPocket の体験原則、Windows 要件、Mac / Windows 横断運用方針を確認する。

## 作業別の追加確認

- macOS 実装、配布、Sparkle 更新に触る場合は `README.md` と `script/` の対象スクリプトを読む。
- Windows 実装、配布、更新に触る場合は `windows/README.md` と `windows/script/` の対象スクリプトを読む。
- 作業終了時は `progress/progress.md` と日別ログへ、実行した検証と readback 結果を残す。

## マウスやキーボードを動かす検証

- `--verify ui` は数分間、実際のマウスとキーボードを動かすので、その間ユーザーはPCを使えない。環境変数 `HOVERPOCKET_*_VERIFY_ONLY` で一部だけ流す場合、`windows/script/verify_asset_sync.ps1 -IncludeUi`、既定の対象に `ui` を含む `windows/script/verify_liquid_local.ps1` も同じ。窓を前面に出す検証、画面を撮る・録る検証、`--verify controls --change-brightness` のように実機の設定を変える検証も、ここに含める。
- 環境変数なしの `--verify ui` は、CI（`.github/workflows/windows-verify.yml` の「Verify rendered WebView UI」）が、`windows/**` を変えたPRと main への push のたびに流す。ユーザーのPCでは流さず、CIの結果で確かめる。PRの前に確かめたいときは、ユーザーに確かめてから、ブランチを push して `gh workflow run windows-verify.yml --ref <ブランチ>` で流す。
- 撮影、録画の停止、素材の操作など、環境変数で一部だけ流す検証はCIにない。その機能を変えたときだけ、修正をまとめ終えてから1回流す。流す前に、何を何分ほど動かすかをユーザーに伝えて了承を得る。修正のたびに繰り返さない。本番のアプリを画面操作で確かめるときも同じ。
- ビルドと、マウスやキーボードを動かさない `--verify`（`settings`、`ui-model`、`capabilities` など）は、ユーザーのPCで流してよい。

## 横断リリース方針

- macOS と Windows は GitHub Releases の `latest` を共有しない。
- macOS は macOS 専用 appcast URL を使う。
- Windows は Windows 専用 feed を使う。
- 配信後は各 OS の feed と成果物を別経路で readback する。
