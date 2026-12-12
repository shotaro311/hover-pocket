# 2026-12-12 HoverPocket 本番更新

[Windows 0.2.26 公開ベータ](https://github.com/shotaro311/hover-pocket/releases/tag/win-v0.2.26) と [macOS 0.2.22（798）](https://github.com/shotaro311/hover-pocket/releases/tag/v0.2.22-798) を公開した。両版のソースは [a6f62a3](https://github.com/shotaro311/hover-pocket/commit/a6f62a3b719e8343ab17fec8292e7ad8ac53535d)。両端末とも、配信先から取得し直したアプリに更新して起動を確認した。

## 主な変更

- 両OSでカレンダーの重複読み込みを抑えた。Windowsでは月送りの連続操作をまとめ、日付を選ぶと手元にある予定をすぐに表示する。予定の保存に失敗した場合は入力内容を保持する。
- Windowsの「コントロール」で、対応ディスプレイごとに輝度を切り替えられる。0%のときは「最大」で100%に、それ以外は「最小」で0%にする。スライダーは継続して使える。Macは既存の5%と100%の切り替えを維持した。
- 保存データの保護、タイマーの通知、素材の検索やキーボード操作も改善した。

## 配信と検証

- [Windows](https://github.com/shotaro311/hover-pocket/actions/runs/48944196304)、[macOS](https://github.com/shotaro311/hover-pocket/actions/runs/48944196374)、[Pocket](https://github.com/shotaro311/hover-pocket/actions/runs/48944196291) の自動検査はすべて成功。Windowsの配布用アプリでカレンダー、タイマー、付箋、クリップボード、画面モデル、電卓、AI操作、更新処理などを検査した。MacではRustとSwiftのリリースビルド、タイマー、付箋の通知、AI操作、天気の位置情報、素材同期などの検査が通った。
- MacはDeveloper IDで署名し、Appleの公証に合格。公証結果をアプリに添付した。公開後に取得したZIPでコード署名、Gatekeeper、Sparkleの更新署名を確認した。バージョン別のZIPと手動配布用ZIPは同一だった。
- Windowsは従来どおり未署名の公開ベータ。公開した8ファイルのサイズとSHA-256を照合した。セットアップに含まれるパッケージ、ポータブル版のアプリ、更新用パッケージの内容の一致も別に確認した。この検査は発行元の署名を保証しない。
- Mac専用の `macos-latest` とWindows専用の `releases.win.json` を別々に確認した。Windows公開後もGitHubのLatestは `v0.2.22-798` で、Macの更新情報は変わっていない。`script/verify_release_readback.py` の公開後の検査は99項目すべて合格。

| 配布ファイル | SHA-256 |
| --- | --- |
| HoverPocketWin-win-Setup.exe | `ff655fe7076400df12022104f11770123bb8760b21c09faf641b13a5476bd8c3` |
| HoverPocketWin-0.2.26-full.nupkg | `4747f67199226d5eacdc235e0bbdfb5dcd57f5fcdcc1ef5ee65204f4efe007c4` |
| HoverPocket-0.2.22-798.zip | `370e8194703e98e1928dcc3eb87f2c3872fde05f3bef7ae7c487eeeb7adf0426` |

## 新規インストールの案内

日英のWindowsのリンクと版番号が0.2.7のままだったため、[0.2.26に修正](https://github.com/shotaro311/hover-pocket/commit/688b1e0515ef1af9ba802e98878a29c910ae4d9b)した。[GitHub Pagesの配信](https://github.com/shotaro311/hover-pocket/actions/runs/48945475211)に成功し、Cloudflareでも変更した1ファイルだけを配信した。[公式サイト](https://hoverpocket.s-original.com/)、[別ドメイン](https://hoverpocket.shotaromatsumoto.com/)、[GitHub Pages](https://shotaro311.github.io/hover-pocket/) で日英計6か所のリンクを読み直した。Macのリンクは維持し、公式2ドメインのプライバシーポリシーとサイト所有権確認ファイルも更新前と一致した。

## 端末への反映と復旧方法

- 録画中でないことを確認し、旧版と利用データを端末ごとに退避した。Windowsは0.2.25から0.2.26へ更新し、起動中の版、応答と、配布物に含まれるアプリ本体の567ファイルの一致を確認した。Macは0.2.21（795）から0.2.22（798）へ更新し、起動中の版と、署名済みアプリの137ファイルの一致を確認した。
- 両OSとも素材データベースの整合性検査が通り、9テーブルの件数が更新直前と一致した。素材原本、クリップボード、タイマー、付箋も更新前と照合した。Macの設定で変化したのは自動更新の最終確認時刻だけだった。
- 端末を戻す場合は最新データを別に保存してアプリを終了し、Windowsは退避済みの0.2.25のパッケージ、Macは退避した0.2.21のアプリに戻す。データは必要な場合だけ更新前の控えから復元する。旧版への切り戻し自体は実行していない。

## 残る確認

Googleカレンダーの実通信での速度と予定の書き込み、接続中のディスプレイの輝度変更は試していない。カレンダーの応答速度の比較は模擬データで行った。今回の端末確認は起動、版、配布物、保存データの照合までで、実際の録画や常駐パネルの全操作は含まない。
