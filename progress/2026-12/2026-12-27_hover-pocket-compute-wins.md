# 2026-12-27 計算リソースの監査と、使用量を減らすPR

実施: Claude（Opus 5.6）。ユーザーの依頼で、過去の作業の記録、CIの実行結果、常駐中のアプリを調べ、CPU・メモリ・実行時間の無駄を減らすPRを10件作った。どれも未取り込み、未配信。

## PRの一覧（効果の大きい順。同じ効果なら、リスクの低い方を上にした）

| 順位 | PR | 内容 | 効果 | リスク |
|---|---|---|---|---|
| 1 | [#66](https://github.com/shotaro311/hover-pocket/pull/66) | CI: ペアリング補助のビルド結果を使い回す | 高 | 低 |
| 2 | [#69](https://github.com/shotaro311/hover-pocket/pull/69) | Windows: 画面収録のフレーム用メモリを使い回す | 高 | 中 |
| 3 | [#68](https://github.com/shotaro311/hover-pocket/pull/68) | Windows: 同期の待機中に、確かめ終えた変更記録を読み直さない | 高（同期を使う場合） | 中 |
| 4 | [#64](https://github.com/shotaro311/hover-pocket/pull/64) | CI: 配布タグのpushで関係のない検証を動かさない | 中 | 低 |
| 5 | [#65](https://github.com/shotaro311/hover-pocket/pull/65) | CI: PRに新しいpushが来たら古い検証を取り消す | 中 | 低 |
| 6 | [#72](https://github.com/shotaro311/hover-pocket/pull/72) | 進捗の入口ファイルから古い項目を月別へ移す | 中 | 低 |
| 7 | [#67](https://github.com/shotaro311/hover-pocket/pull/67) | Windows: 同期がオフの間、3秒ごとに素材のDBを開かない | 中 | 低 |
| 8 | [#70](https://github.com/shotaro311/hover-pocket/pull/70) | CI: 二重の確認と、文書だけの変更での実行をなくす | 低 | 低 |
| 9 | [#73](https://github.com/shotaro311/hover-pocket/pull/73) | macOS: 同期がオフの間、3秒ごとに素材のDBを開かない | 低（未計測） | 低 |
| 10 | [#71](https://github.com/shotaro311/hover-pocket/pull/71) | macOS: 素材ドロップの重ね表示を、変化がないときに更新しない | 低（未計測） | 低 |

計測の値と確認の内容は、各PRの説明文に書いた。

## 確かめたこと

- 10件とPR #60 を全部取り込んだ手元の写しで、競合なし、Releaseビルドの警告0、`Assets.Sync` 124件、`Assets.Core` 131件、`test_verify_release_readback.py` 23件、`--verify` の capture-destination・settings・ui-model が合格した。
- Gemini 4 Neon（xhigh、読み取りだけ、2回）のレビューを受けた。#66・#69・#71・#73を指摘に沿って直し、2回目に止めるべきとされたのは#73だけだった。#73は、指摘された順序を小さなコードで再現し、直したあとは起きないことを確かめたが、レビューには見せ直していない。

## 確かめて、PRにしなかったもの

- **設定画面のWebView2**: 閉じて6秒後には、片付けの処理の有無にかかわらず、5プロセス・約215〜221MBが0になった（3回ずつ）。問題なし。
- **パネルを隠したときにWebView2へメモリの節約を頼む設定**: 隠して8秒後の専有メモリは161MBから160MBで、変わらなかった。
- **作業フォルダー間でRustのビルド結果を共有する設定**（1つあたり約1分と451MB）: 中身の違うソースでも、更新日時が古いと、別のフォルダーで作った実行ファイルがそのまま渡った。間違ったものを配る恐れがあるので見送った。

## 残り

- #69は、実際の画面を収録する検証（`--verify capture`）が未実施。画面を前面に出すので、ユーザーの了承を得てから1回流す。
- macOSの2件は、CIでの確認だけ。手元のMacでの動きとCPUの変化は確かめていない。
- 設定の窓を閉じた直後に落ちる以前からの不具合が、今回のCIでも1回出た。PR #60 が直す。
