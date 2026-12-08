# 2026-12-08 macOS: パネル内のツール切り替えを軽くする（未配信）

## 依頼

パネルの切り替えがもっさりするので、レスポンスを良くしてほしい。

## 原因

`HoverWindowController` が `selectedPluginID` の変化を購読し、素材以外のツールへ切り替えるたびに `assets.endPreview()` と `assets.onLayout?()` を呼んでいた。`onLayout` は `resizePreviewForPanelSizeChange()` で、窓の大きさが変わらなくても次を毎回行っていた。

- 補助窓の位置の再設定（`syncAccessWindows`）とチャット欄の高さの再計算
- 画面更新の一時停止、影を消す、`setFrame(display: true)` による同期の再描画
- 液体アニメーションの表示リンクを起動し、ばねが収まるまで動かす。収まったあと影の付け直しとマウスの経路の再設定

素材の拡大表示から戻るときだけ必要な処理が、全ての切り替えで走っていた。

## 変更

- 購読を `observeAssetSelectionChanges()` へまとめた。素材から離れるとき、または素材の拡大・全画面が残っているときだけ `endPreview()` を呼び、大きさを戻す `onLayout` は拡大・全画面が残っているときだけ呼ぶ。
- `--verify-panel-soak` に「パネルを開いたまま20回切り替える」計測を足した。`panel_soak_open_switch_max_ms` と `panel_soak_open_switch_resize_starts` を出し、切り替えで窓のアニメーションが1回でも始まったら失敗にする。

## 計測（デバッグビルド、このMac）

| | 窓のアニメーションの起動 | 1回の処理の最大 |
|---|---|---|
| 変更前 | 20回中20回 | 37.6ms |
| 変更後 | 20回中0回 | 36.3ms |

1回の処理の時間（20〜35ms）は、新しいツール画面をSwiftUIで作る時間で、デバッグビルドの値。`lastSelectedProviderRawValue` の `@Published` を外して全体の再描画を減らす案も測ったが、差は1ms程度だったので採用しなかった。

## 検証

- `swift build -Xswiftc -warnings-as-errors`: 警告0。
- `script/verify_mac_assets.sh`: exit 0。素材UI 83項目（拡大表示から閉じたときに大きさとツールが戻る確認を含む）、チャット、パネル配置、パネル反復などが合格。
- `--verify-liquid-motion`: `liquid_screen_edge_hardware_alignment` で失敗。変更前のHEADを別の作業フォルダでビルドしても2回とも同じ失敗になるため、このMacの画面環境で以前からある失敗で、今回の変更とは関係しない。
- 修正版をリリース構成でビルドし、このMacで起動した（`dist/HoverPocket.app`、本番の0.2.20は起動スクリプトが停止）。ユーザーが実際に切り替えて「軽くなった」と確かめた。
- 別社AIのレビューと配信は未実施。
