using System.Text.Json;
using System.Text.Json.Nodes;
using HoverPocket.Shell.Bridge;
using HoverPocket.Shell.Configuration;
using HoverPocket.Shell.Windows;
using Microsoft.Web.WebView2.Core;

namespace HoverPocket.Shell.Providers.AiUsage;

internal sealed partial class AiUsageVerifier
{
    private async Task VerifyUsageChangesAsync(PanelWebView web, PanelBridgeController controller, BridgeDispatcher dispatcher,
        Func<string, Task<bool>> js, Func<string, Task> wait)
    {
        var requests = new List<string>();
        web.CoreWebView2.WebMessageReceived += (_, args) =>
        {
            var message = JsonNode.Parse(args.TryGetWebMessageAsString());
            if (message?["method"]?.GetValue<string>() == "aiUsage.openService")
                requests.Add(message["params"]?["service"] + "/" + message["params"]?["section"]);
        };
        await web.ExecuteScriptAsync("""
            usageVerify.link = (name, section = "order") => usageVerify.one('[data-focus="open:' + section + ':' + name + '"]');
            usageVerify.link("claude").click();
            """);
        await wait("!usageVerify.one('.hp-usage-save-error').hidden");
        Check(await js("""
            usageVerify.text('.hp-usage-save-error') === '開けませんでした。'
            && usageVerify.link('claude').title === 'Claudeを開く'
            && usageVerify.link('colab','balanceOrder').title === 'Colabの残高ページを開く'
            && usageVerify.link('codex','balanceOrder').getAttribute('aria-label') === 'Codex クレジットの確認ページを開く'
            && usageVerify.text('[data-service=openai-api] .hp-usage-balance-amount') === '-$1.23'
            && usageVerify.one('[data-service=openai-api] .hp-usage-balance-reading').title.includes('クレジット')
            """), "panel: meter and balance links, launch failure, negative balance");
        controller.OpenAiUsageForVerify = _ => true;
        await web.ExecuteScriptAsync("usageVerify.link('codex','balanceOrder').click()");
        await wait("usageVerify.one('.hp-usage-save-error').hidden");

        var now = DateTimeOffset.Now;
        var prior = now.AddDays(-2);
        var changesAt = now.AddMinutes(1);
        var later = now.AddDays(3);
        var far = new DateTimeOffset(now.Year + 1, 12, 20, 12, 0, 0, now.Offset);
        object Limit(double usedPercent, DateTimeOffset resetsAt) => new { kind = "session", usedPercent, windowMinutes = 300, resetsAt };
        object Credit(decimal amount, DateTimeOffset? expiresAt) => new { kind = "apiCredit", unit = "usd", amount, expiresAt };
        object Item(string id, object[] windows, object[]? balances = null, string status = "ok", string? errorCode = null,
            bool stale = false, bool refreshing = false, DateTimeOffset? freshUntil = null) => new
        {
            id, windows, balances = balances ?? [], status, errorCode, stale, refreshing, visible = true,
            name = AiUsageServiceIds.DisplayName(id), sharedWith = id == "colab" ? "gemini" : null,
            fetchedAt = stale ? prior : now, freshUntil = freshUntil ?? (id == "antigravity" ? prior : null)
        };
        Task Send(string view, params object[] services) => dispatcher.PostEventAsync("aiUsage.changed", new
        {
            view, services, sort = new { column = "session", direction = "asc" }
        });
        var claude = Item("claude", [Limit(99, changesAt)]);
        var codex = Item("codex", [Limit(25, later)], status: "error", errorCode: "network", stale: true);
        var gemini = Item("gemini", [], status: "signedOut");
        var api = Item("openai-api", [], [Credit(0, now.AddSeconds(10)), Credit(9, prior), Credit(4, changesAt),
            Credit(6, changesAt), Credit(20, far), Credit(2, far.AddHours(3)), Credit(5, null)]);
        var console = Item("claude-api", [], [Credit(0, far), Credit(3, changesAt)]);
        var colab = Item("colab", [], [new { unit = "units", amount = 36, perHour = 60 }]);
        var peer = Item("antigravity", [Limit(20, later)], refreshing: true);
        await Send("list", claude, peer, gemini);
        await wait("usageVerify.text('.hp-usage-updated') === '更新中…'");
        Check(await js("""
            !!usageVerify.one('[data-service=antigravity].is-stale .hp-usage-old')
            && !usageVerify.one('[data-service=antigravity] .hp-usage-error')
            && !usageVerify.one('.hp-usage-updated').title.includes('Antigravity')
            """), "panel: aging during refresh dims the peer without an error");
        await Send("list", claude, Item("antigravity", [Limit(20, later)], refreshing: true, freshUntil: later));
        await wait("!usageVerify.one('[data-service=antigravity] .hp-usage-old')");
        Check(await js("!usageVerify.one('[data-service=antigravity].is-stale') && !!usageVerify.one('[data-service=antigravity] .hp-usage-value')"),
            "panel: a reading that is still fresh is not dimmed while it is read again");
        object Unavailable(string id) => Item(id, [], status: "error", errorCode: "unavailable");
        await Send("list", Unavailable("codex"), Unavailable("openai-api"), Unavailable("muse"));
        await wait("usageVerify.text('.hp-usage-updated') === '未取得3'");
        Check(await js("""
            usageVerify.text('[data-service=codex] .hp-usage-error').includes('続くときは設定でChatGPTにログインし直してください。')
            && usageVerify.text('[data-service=openai-api] .hp-usage-error').includes('続くときは設定でサインインし直してください。')
            && ['codex','openai-api'].every(id => usageVerify.one('[data-service=' + id + '] .hp-usage-action[data-focus]'))
            && !usageVerify.one('[data-service=muse] .hp-usage-action')
            && usageVerify.text('[data-service=muse] .hp-usage-error') === 'いまは取得できません。少し待って更新してください。'
            """), "panel: re-login advice and Settings action only for Codex and OpenAI API");
        var blocked = Item("colab", [], status: "error", errorCode: "blocked");
        await Send("list", blocked, gemini);
        await wait("usageVerify.text('.hp-usage-updated') === '未取得1・未サインイン1'");
        Check(await js("""
            usageVerify.text('[data-service=colab] .hp-usage-error').includes('設定のGeminiのサインイン画面')
            && !!usageVerify.one('[data-service=colab] .hp-usage-action[data-focus]')
            """), "panel: shared sign-in guidance links to settings; no false timestamp");
        await web.ExecuteScriptAsync("usageVerify.one('[data-service=colab] .hp-usage-action').focus()");
        await Send("list", blocked, gemini, claude);
        await wait("!!usageVerify.link('claude')");
        Check(await js("document.activeElement === usageVerify.one('[data-service=colab] .hp-usage-action')"),
            "panel: settings button keeps focus");
        await web.ExecuteScriptAsync("""
            usageVerify.hold = () => {
              const n = usageVerify.held = usageVerify.link('claude');
              n.focus(); usageVerify.pointer('pointerdown', n, usageVerify.center(n));
            };
            usageVerify.hold();
            """);
        await Send("list", claude, codex, gemini, api, console, colab);
        Check(await js("usageVerify.held.isConnected && !usageVerify.one('[data-service=codex]')"),
            "panel: changed event does not disconnect the pressed button");
        await web.ExecuteScriptAsync("""
            usageVerify.pointer('pointerup', usageVerify.held, usageVerify.center(usageVerify.held));
            usageVerify.held.click();
            """);
        await wait("!usageVerify.held.isConnected && !!usageVerify.link('codex')");
        Check(requests.SequenceEqual(["claude/plan", "codex/balance", "claude/plan"])
            && await js("document.activeElement === usageVerify.link('claude')"), "panel: meter, balance, list arguments and focus after click");
        Check(await js("""
            /^\d{2}:\d{2} 更新・未取得1・未サインイン1$/.test(usageVerify.text('.hp-usage-updated'))
            && usageVerify.one('.hp-usage-updated').title === '未取得：Codex\n未サインイン：Gemini'
            && /^\d+\/\d+ \d{2}:\d{2} の値$/.test(usageVerify.text('[data-service=codex] .hp-usage-old'))
            && !usageVerify.one('.hp-usage-balance[data-service=codex]')
            && usageVerify.text('[data-service=colab] .hp-usage-balance-detail').includes('約36分')
            && usageVerify.text('[data-service=openai-api] .hp-usage-balance-amount') === '$37.00'
            && usageVerify.text('[data-service=openai-api] .hp-usage-balance-detail').startsWith('うち$10.00は')
            && usageVerify.text('[data-service=claude-api] .hp-usage-balance-amount') === '$3.00'
            && usageVerify.text('[data-service=claude-api] .hp-usage-balance-detail').endsWith('まで')
            && /\d{4}\/\d+\/\d+ \d{1,2}:\d{2}まで/.test(usageVerify.one('[data-service=claude-api] .hp-usage-balance-reading').title)
            && usageVerify.services() === 'claude,codex,gemini'
            """), "panel: mixed status, previous date, no empty Codex card, minutes and partial expiry");
        foreach (var release in new[] { "pointercancel", "pointerout", "blur" })
        {
            await web.ExecuteScriptAsync("usageVerify.hold()");
            await Send("list", claude, codex, gemini, api, console, colab);
            await web.ExecuteScriptAsync(release == "blur" ? "window.dispatchEvent(new Event('blur'))"
                : $"usageVerify.pointer('{release}',usageVerify.held,{{x:-5,y:-5}})");
            await wait("!usageVerify.held.isConnected");
            Check(await js("!!usageVerify.link('claude')"), "panel: deferral cleared after " + release);
        }
        await web.ExecuteScriptAsync("usageVerify.now = Date.now; Date.now = () => usageVerify.now() + 120000");
        await wait("usageVerify.text('[data-service=claude] .hp-usage-reset') === 'リセット済み'");
        Check(await js("""
            usageVerify.services() === 'codex,claude,gemini'
            && usageVerify.text('[data-service=claude] [data-column=session] .hp-usage-placeholder') === '—'
            && !usageVerify.one('[data-service=claude] .hp-usage-bar')
            && usageVerify.text('[data-service=claude-api] .hp-usage-balance-amount') === '$0.00'
            && !usageVerify.one('[data-service=claude-api] .hp-usage-balance-detail')
            && usageVerify.text('[data-service=openai-api] .hp-usage-balance-amount') === '$27.00'
            && /^うち\$22\.00は\d{4}\/12\/20まで$/.test(usageVerify.text('[data-service=openai-api] .hp-usage-balance-detail'))
            """), "panel: clock tick recomputes reset sort and totals, including mixed undated and distant grants");
        await Send("meter", claude, codex, gemini);
        await wait("!!usageVerify.one('.hp-usage-meter')");
        Check(await js("""
            usageVerify.text('[data-service=claude] .hp-usage-meter-number') === '—'
            && usageVerify.text('[data-service=claude] .hp-usage-reset') === 'リセット済み'
            && !usageVerify.one('[data-service=claude] .hp-usage-needle')
            && usageVerify.one('[data-service=claude] .hp-usage-meter').title === '5時間 リセット済み'
            && usageVerify.one('[data-service=claude] .hp-usage-meter').getAttribute('aria-label') === '5時間 リセット済み'
            """), "panel: reset gauge has no value and is not called unavailable");
        await web.ExecuteScriptAsync("Date.now = usageVerify.now");
        controller.OpenAiUsageForVerify = null;
    }

    private void VerifyCreditGrants()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1800000000);
        object Grant(decimal amount, long? expires = 1800000300, bool scheduled = false, long start = 1700000000) =>
            new { granted = amount, used = 1, effectiveAt = start, expiresAt = expires, scheduled };
        IReadOnlyList<AiUsageBalance> Parse(object total, params object[] grants) =>
            AiUsageParsers.ParseOpenAiCredits(JsonSerializer.SerializeToElement(new { total, grants }), now).BalanceList;
        var rows = Parse(10, Grant(3), Grant(4), Grant(3, 1800000600), Grant(4, null), Grant(0), Grant(1),
            Grant(5, scheduled: true), Grant(6, start: 1800000001), Grant(7, 1800000000));
        Check(rows is [{ Kind: "apiCredit", Unit: "usd", Amount: 5m }, { Amount: 2m }, { Amount: 3m, ExpiresAt: null }]
            && rows[0].ExpiresAt == now.AddSeconds(300) && rows[1].ExpiresAt == now.AddSeconds(600),
            "OpenAI: only current positive grants, grouped by expiry");
        Check(Parse(5.01m, Grant(6)) is [{ Amount: 5m, ExpiresAt: not null }]
            && Parse(5.02m, Grant(6)) is [{ Amount: 5.02m, ExpiresAt: null }], "OpenAI: one-cent reconciliation tolerance");
        Check(Parse(0) is [{ Amount: 0m, ExpiresAt: null }] && Parse(-0.01m) is [{ Amount: 0m }]
            && Parse(-1.23m, Grant(6)) is [{ Amount: -1.23m, ExpiresAt: null }], "OpenAI: empty, rounding and overage");
        Check(Parse(10_000_000) is [{ Amount: 10_000_000m }] && Parse(-1_000_000) is [{ Amount: -1_000_000m }],
            "OpenAI: total range inclusive");
        foreach (object invalid in new object[] { -1_000_001, 10_000_001, "100" })
            ExpectParseFailure(() => Parse(invalid), "OpenAI: invalid total");
        ExpectParseFailure(() => Parse(1, new { granted = 1 }), "OpenAI: incomplete grant");
        ExpectParseFailure(() => Parse(1, Grant(2, 1800000300000)), "OpenAI: timestamp must be Unix seconds");
        ExpectParseFailure(() => Parse(1, Enumerable.Repeat(Grant(1), 501).ToArray()), "OpenAI: bounded grant count");
        var unknown = JsonSerializer.SerializeToElement(new { total = 23.45m, grants = (object?)null });
        Check(AiUsageParsers.ParseOpenAiCredits(unknown, now).BalanceList is
            [{ Kind: "apiCredit", Unit: "usd", Amount: 23.45m, ExpiresAt: null }], "OpenAI: keep total when detail is unavailable");
        Check(new[] { "accounts.google.com", "appleid.apple.com", "login.microsoftonline.com", "login.live.com" }
            .All(host => AiUsageWebReader.IsExpectedSignInHost("openai-api", host))
            && !AiUsageWebReader.IsExpectedSignInHost("openai-api", "accounts.google.com.example.org"),
            "OpenAI: shared identity providers accepted only at their actual hosts");
        Check(AiUsageWebReader.IsExpectedSignInHost("openai-api", "openai.com")
            && AiUsageWebReader.IsExpectedSignInHost("openai-api", "auth.openai.com")
            && !AiUsageWebReader.IsExpectedSignInHost("openai-api", "notopenai.com")
            && AiUsageServiceIds.Profile("openai-api") == "openai-api" && AiUsageServiceIds.SignIn.Contains("openai-api")
            && AiUsageWebReader.SignInUri("openai-api").AbsoluteUri == "https://platform.openai.com/settings/organization/billing/overview",
            "OpenAI: own sign-in profile and trusted hosts");
        string[] previous = ["muse", "codex", "claude", "claude-api", "gemini", "antigravity", "colab"];
        var settings = UserSettingsStore.Normalize(new UserSettings
        {
            AiUsageServiceOrder = [.. previous], AiUsageBalanceOrder = [.. previous.Reverse()]
        }, ProviderRegistry.CreateDefault().ProviderIds);
        Check(settings.AiUsageServiceOrder.SequenceEqual(previous.Append("openai-api"))
            && settings.AiUsageBalanceOrder.SequenceEqual(previous.Reverse().Append("openai-api")),
            "settings: append OpenAI API to both existing seven-service orders");

        foreach (var (status, code) in new[] { (0, "blocked"), (302, "blocked"), (401, "blocked"), (403, "blocked"), (429, "unavailable"), (503, "unavailable") })
            Check(AiUsageWebReader.Classify(new(status, status == 0 ? "opaqueredirect" : "basic", "", "<html>", true))?.ErrorCode == code,
                $"web: status {status} precedes truncated body");
    }

    private async Task VerifyWebCreationTimeoutAsync()
    {
        Check(AiUsageWebSession.CreationTimeout == TimeSpan.FromSeconds(30), "web: 30-second creation budget");
        var folder = Path.Combine(Path.GetTempPath(), "HoverPocket", "AiUsageTimeout", Guid.NewGuid().ToString("N"));
        var hung = new TaskCompletionSource<CoreWebView2Environment>(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = 0;
        Task<CoreWebView2Environment> Create(string _) => ++attempts == 1 ? hung.Task
            : Task.FromException<CoreWebView2Environment>(new InvalidOperationException("second creation"));
        try
        {
            await AiUsageWebSession.GetEnvironmentAsync(folder, Create, TimeSpan.Zero).WaitAsync(TimeSpan.FromSeconds(2));
            Check(false, "web: environment must time out");
        }
        catch (TimeoutException) { Check(!hung.Task.IsCompleted, "web: bounded wait for a hung environment"); }
        try
        {
            await AiUsageWebSession.GetEnvironmentAsync(folder, Create, TimeSpan.Zero).WaitAsync(TimeSpan.FromSeconds(2));
            Check(false, "web: retry must use a new factory");
        }
        catch (InvalidOperationException) { Check(attempts == 2, "web: timed-out environment is replaced"); }
        finally { hung.TrySetCanceled(); }

        var pending = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var closed = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var service = new AiUsageService("", "", async (id, _) =>
        {
            if (id == "claude")
                await AiUsageWebSession.WaitForControllerAsync(pending.Task, TimeSpan.Zero, value => closed.SetResult(value));
            return AiUsageResult.SignedOut();
        });
        await service.RefreshAsync(["claude", "muse"], true).WaitAsync(TimeSpan.FromSeconds(2));
        Check(service.Snapshot("claude") is { ErrorCode: AiUsageErrorCodes.Timeout, Refreshing: false }
            && service.Snapshot("muse").Status == AiUsageStatus.SignedOut, "web: controller timeout allows the next service to run");
        pending.SetResult(42);
        Check(await closed.Task.WaitAsync(TimeSpan.FromSeconds(2)) == 42, "web: late controller is closed");
        var ready = await AiUsageWebSession.WaitForControllerAsync(Task.FromResult(43), TimeSpan.FromSeconds(1),
            _ => Check(false, "web: active controller was closed"));
        Check(ready == 43, "web: completed controller remains usable");
    }

    private async Task VerifyRefreshIntervalsAsync()
    {
        var now = DateTimeOffset.UtcNow;
        var reset = now.AddSeconds(10);
        var calls = new Dictionary<string, int>();
        using var service = new AiUsageService("", "", (id, _) =>
        {
            calls[id] = calls.GetValueOrDefault(id) + 1;
            return Task.FromResult(id switch
            {
                "openai-api" => AiUsageResult.Success(new(null, [], [new("apiCredit", null, 1m, "usd", null)])),
                "claude" => AiUsageResult.Success(new(null, [new("a", "weekly", null, 45, reset, 10080)])),
                _ => AiUsageResult.Failure(id == "muse" ? "network" : "timeout")
            });
        }, () => now);
        string[] ids = ["openai-api", "claude", "muse", "colab"];
        await service.RefreshAsync(ids, false);
        now = now.AddSeconds(19);
        await service.RefreshAsync(ids, false);
        Check(calls["claude"] == 2 && calls["muse"] == 1 && calls["colab"] == 1, "refresh: reset bypasses cache, network waits 20 seconds");
        now = now.AddSeconds(1);
        await service.RefreshAsync(ids, false);
        Check(calls["claude"] == 2 && calls["muse"] == 2 && calls["colab"] == 2, "refresh: retry timeout and network once due");
        now = now.AddSeconds(879);
        await service.RefreshAsync(["openai-api"], false);
        Check(calls["openai-api"] == 1, "OpenAI: reuse for 15 minutes");
        now = now.AddSeconds(1);
        await service.RefreshAsync(["openai-api"], false);
        await service.RefreshAsync(["openai-api"], true);
        Check(calls["openai-api"] == 3, "OpenAI: refresh at 15 minutes and on demand");

        var failures = 0;
        using var failing = new AiUsageService("", "", (_, _) =>
        {
            failures++;
            return Task.FromResult(AiUsageResult.Failure(AiUsageErrorCodes.Unavailable));
        }, () => now);
        await failing.RefreshAsync(["openai-api"], false);
        now = now.AddSeconds(899);
        await failing.RefreshAsync(["openai-api"], false);
        Check(failures == 1, "OpenAI: a refused read also waits 15 minutes");
        now = now.AddSeconds(1);
        await failing.RefreshAsync(["openai-api"], false);
        Check(failures == 2, "OpenAI: a refused read is retried after 15 minutes");
    }

    private async Task VerifyServiceLinksAsync(PanelBridgeController controller, BridgeDispatcher panel, BridgeDispatcher settings,
        Func<BridgeDispatcher, string, object?, Task<JsonNode>> call)
    {
        const string method = "aiUsage.openService";
        var args = new { service = "claude", section = "plan" };
        Check((await call(panel, method, args))["result"]?["opened"]?.GetValue<bool>() == false,
            "links: no external launches in verification by default");
        Check((await call(settings, method, args))["error"]?["code"]?.GetValue<string>() == "unknown_method",
            "links: panel only");
        Check((await call(panel, method, new { service = "https://example.invalid", section = "plan" }))["error"] != null
            && (await call(panel, method, new { service = "muse", section = "other" }))["error"] != null,
            "links: unknown service or section refused");
        var expected = new Dictionary<string, AiUsageLinks.Destination>
        {
            ["codex"] = new("https://chatgpt.com/codex", "OpenAI.Codex_2p2nqsd0c76g0!App"),
            ["claude"] = new("https://claude.ai/", "Claude_pzs8sxrjxfjjc!Claude"),
            ["claude-api"] = new("https://platform.claude.com/spending/billing"),
            ["openai-api"] = new("https://platform.openai.com/settings/organization/billing/overview"),
            ["gemini"] = new("https://gemini.google.com/app"),
            ["antigravity"] = new("https://antigravity.google/", Antigravity: true),
            ["colab"] = new("https://colab.research.google.com/signup"),
            ["muse"] = new("https://muse.ai/", "Facebook.Muse_8xx8rvfyw5nnt!App")
        };
        AiUsageLinks.Destination? recorded = null;
        controller.OpenAiUsageForVerify = target => { recorded = target; return true; };
        foreach (var service in AiUsageServiceIds.All)
        foreach (var section in new[] { "plan", "balance" })
        {
            recorded = null;
            var result = await call(panel, method, new { service, section });
            var target = service == "codex" && section == "balance"
                ? new AiUsageLinks.Destination("https://chatgpt.com/codex/settings/usage") : expected[service];
            Check(result["result"]?["opened"]?.GetValue<bool>() == true && recorded == target, $"links: {service} {section}");
        }
        controller.OpenAiUsageForVerify = null;
        var missing = expected["claude"] with { AppId = "HoverPocket.Missing_0000000000000!App" };
        var opened = new List<string>();
        Check(AiUsageLinks.Open(missing, id => { opened.Add(id); return unchecked((int)0x80073CF1); }, () => false, opened.Add)
            && opened.SequenceEqual([missing.AppId!, missing.Url]), "links: missing app HRESULT falls back to web");
        opened.Clear();
        Check(AiUsageLinks.Open(expected["muse"], _ => 0, () => false, opened.Add) && opened.Count == 0
            && AiUsageLinks.Open(expected["antigravity"], _ => 0, () => false, opened.Add)
            && opened.SequenceEqual([expected["antigravity"].Url]), "links: successful activation and missing IDE");
    }
}
