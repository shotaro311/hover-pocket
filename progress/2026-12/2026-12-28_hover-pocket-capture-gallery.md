# Windows版のCaptureで画面収録を再生する

Windows 0.2.30の配信後のmain（`c0d6092`）から、別の作業フォルダーで変更した。元の作業フォルダーには古い版と未確定の変更があるので、そのまま残した。使い方と表示対象は[Windows版の説明](../../windows/README.md)を参照。

- 保存時のファイル名で候補を判別する。収録元を記録するデータがないため、同じ形式の名前で取り込んだファイルも候補になる。録画、保存先、元ファイルの形式には変更なし。
- パネルごとに一時的なIDを割り当て、選んだ1件だけを素材ライブラリと共通の仕組みで読み出す。動画を一覧の件数分読み込むことはない。
- Releaseビルドで警告・エラーともに0件。`node --check windows/ui/providers/capture/capture.js`、`--verify ui-model`、`--verify capture-destination` に合格。保存待ちからの復旧後、対象外ファイルの除外、パスの直接指定の拒否、古いIDの失効を確認した。
- `HOVERPOCKET_CAPTURE_VIDEO_FIXTURE` に6秒の無音のH.264 MP4を指定して撮影先の検査を実行した。非表示のWebView2で両保存先のカードを開き、実際に再生時間が進むこと、一時停止、1.5秒への移動、途中の20バイトの読み出し、PNGへの切り替え、再生し直し、パネルを閉じた後の停止と旧URLの403応答を確認。初回は最小サイズでサムネイルの読み込みが始まらず、先頭3件を即時に読み、保存先の欄を一覧の後に移した。変更後は520×372で先頭の画像全体が見えることを確認した。
- `windows/script/verify_asset_sync.ps1` は同期124件、素材保存131件、ペアリング20件が合格。検査ログとビルド先の画面ファイルを読み直し、ソースとの一致を確認した。
- このPCの機能検査には一時データと合成映像を使用した。実デスクトップの録画と、使用中のパネルを直接動かす検査はしていない。

## Windows 0.2.31 の公開

- 本人の依頼で、[c488cc2](https://github.com/shotaro311/hover-pocket/commit/c488cc2fd710ea1e66c0ca3c93ca3ec712556b71) をmainへ反映した。[GitHubの検査](https://github.com/shotaro311/hover-pocket/actions/runs/52239527462)は画面操作を含めて合格。配布用のアプリでも撮影先、画面の設定、更新、AI使用量など10種類の検査に合格した。
- 15:34 JST に [Windows 0.2.31 公開ベータ](https://github.com/shotaro311/hover-pocket/releases/tag/win-v0.2.31)を公開した。従来どおり未署名で、SmartScreenの注意書きを掲載。8ファイルの照合と公開後の検査99項目に合格した。Windowsのフィードが新版を選び、GitHubのLatestは `v0.2.22-798`、Macのappcastも配信前と同じ。公開先から取り直した完全版のSHA-256は `3190f3475f012c22f5844216fba62d0bebbd92bc13bb11e0698dc4fe354f411b`。
- [6c36c17](https://github.com/shotaro311/hover-pocket/commit/6c36c173745932676e1e1851ca4aef6164fa1617) でREADMEと公式ページのリンクを変更。[GitHub Pages](https://github.com/shotaro311/hover-pocket/actions/runs/52240593851) とCloudflareの2ドメインに反映し、日英のリンクを読み直した。3サイト各3ファイルを照合。hoverpocket.shotaromatsumoto.com の2ページだけCloudflareのアクセス解析が1行加わり、その行を除くと一致した。

## このPCの更新と復旧

- 録画とタイマーが動いていないことを確認し、公開先から取り直した完全版を適用した。15:35:57 JST に0.2.31が起動し、15:35:59に準備完了。更新ツールに旧プロセスを待てなかった警告と自身を終了対象から外した記録が残った。終了コードは0で、旧版は終了し、新版が応答している。
- Windowsのアプリ一覧、DLL、sq.versionは0.2.31で一致。インストール先573ファイルはすべて完全版と一致した。インストール後も撮影先、機能の呼び出し、PC Monitorの検査に合格。更新直前・直後・検査後の設定44項目、素材157件の一覧とDBの9テーブルが一致し、DBの整合性も正常。差分はCodex音声機能のログ、キャッシュ、ロック、一時ファイルだけだった。
- 元の作業フォルダーの `artifacts/release-0.2.31-20261228/`（Git管理外）に、利用データ（WebView2のプロファイル4つを除く）、素材ライブラリ、旧版一式を退避した。旧版573ファイルと素材原本157件はコピーのハッシュを照合済み。戻す場合は最新データを別に保存し、同フォルダーの `rollback-0.2.30/HoverPocketWin-0.2.30-full.nupkg` を指定してVelopackの `Update.exe apply` を使う。切り戻しは未実施。
