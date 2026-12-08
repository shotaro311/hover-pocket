# 2026-12-08 Windows: AI UsageのGeminiが読めなくなった不具合の修正（未配信）

## 症状

本番のWindows版で、AI UsageのGemini欄が「使用状況の応答を読み取れませんでした（サービス側の変更の可能性があります）。」になる（ユーザーの画面で確認）。

## 原因（MacのChromeで確認）

- アプリは保存済みのGraphQL署名 `2/dWbCvkVB0X…`（CodexBar由来）で `executeQuery` を呼んでいた。2026-12-08時点でGoogleはこれに `{"data":null,"errors":[{"message":"field does not exist: ViewerRpcs.getUserStatus"}]}` を返す。Googleが問い合わせの対象を作り替え、古い署名が使えなくなった。
- 使用量ページ `https://gemini.google.com/usage` は、自分の問い合わせの署名と変数を `<script type="application/json">{"expected":[{"id":"usage:0","querySignature":…,"variables":{…,"includeUsageLimits":true,…}}]}` に埋め込んでいる。その署名で問い合わせると成功し、使用量は `data.viewer.if_can_see_usage_limits.rpcs.getUsageInfo` にある（項目名 `pools`、`poolType`、`percentageUsed`、`gxu.windowRefreshesAt` は従来どおり）。
- サインアウト中の `/usage` も200で返るが、埋め込みの署名が無く、アカウントメニューの `SignOutOptions` リンクも無い。サインイン中はどちらもある。

## 変更（`windows/src/HoverPocket.Shell/Providers/AiUsage/`）

- `AiUsageFetchers.cs`: 署名を固定値で持つのをやめた。使用量ページから署名と変数を読み、メモリに保持する（Museの `_museActionId` と同じ形）。保持中の署名が解析に失敗したら、ページから1回だけ読み直す。ページに署名が無く `SignOutOptions` も無いときだけ「サインアウト」とし、`SignOutOptions` があるのに署名が無いときは「仕様変更」とする。
- `AiUsageParsers.cs`: `rpcs.getUsageInfo` を、viewer直下だけでなく別名の下（4段まで）も探す。`data` が null でエラーだけの応答は、従来どおり解析の失敗（サインアウトとは見なさない）。
- `AiUsageVerifier.cs`: 2026-12の応答の形（別名の下の使用量、差分配信の配列）と、使えなくなった署名への応答を検査に加えた。

## 検証

- 署名の読み取りスクリプト: MacのNode.jsで模擬ページ6種類（サインイン中、サインアウト中、仕様変更、壊れたJSONの混在、別サイト、サーバーエラー）が合格。
- 実サイト（MacのChrome、サインイン中のアカウント）: ページから読んだ署名と変数での問い合わせが200で、`getUsageInfo` が上の位置にあり、2つの枠（週・5時間、どちらも0%）とプランTIER1が読めた。
- Windows（Codex、検証用worktree `C:\Users\shotaro\handoff-claude\hp-gemini-wt`、基点 `470e12e`）: パッチの適用に成功し、Release・Debugとも警告0。`--verify ai-usage` は232項目合格。`--verify ai-usage-live`（Geminiだけ、一時プロファイル）は、Geminiを `signedOut` と判定した（新しい読み取りの流れが本物のGoogleで動いた）。ログはClaudeがSSHで読み直して確かめた。
- 未確認: Windowsのサインイン済みプロファイルで、アプリとして `Ok` と実際の使用率まで読めること。別社AIによるコードレビュー。コミット、配信。

## Mac版（同日、ユーザーの「Mac版も直す」を受けて）

- Mac版も同じ固定の署名を使っていたので、同じ方式に直した。`AiUsageReaders.swift` は使用量ページ `/usage` のHTMLをSwiftへ取り込み、`AiUsageParsers.geminiUsageQuery` で署名と変数を読んで `geminiQuery` に保持する。保持中の署名が解析に失敗したら1回だけ読み直す。`AiUsageParsers.gemini` は別名の下の `rpcs.getUsageInfo` も探す。
- 警告を許さないビルドが成功。`--verify-ai-usage` は310項目合格（新しい検査6件: 別名の下の使用量、使えなくなった署名への応答、ページからの署名と変数の読み取り、問い合わせパスの符号化、サインアウトの判定、仕様変更の判定）。
- `--verify-ai-usage-anonymous`（保存しない一時プロファイルで実サイト）: Geminiは使用量ページを200で受け取り `signedOut`。5サービスとも `signedOut` で合格。
- 修正を含めた手元用アプリ（リリース構成）をこのMacで起動し直した（PID 63933）。ユーザーがパネルを開き、サインイン済みのGemini欄に使用率が表示されたと確かめた。
