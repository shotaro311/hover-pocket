using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace HoverPocket.Shell.Providers.AiUsage;

internal sealed partial class AiUsageVerifier
{
    private async Task VerifyOfflineSitesAsync()
    {
        var folder = Path.Combine(Path.GetTempPath(), "HoverPocket", "AiUsageOffline", Guid.NewGuid().ToString("N"));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        var token = deadline.Token;
        await using var session = await AiUsageWebSession.CreateAsync(folder, "openai-api");
        var core = session.CoreWebView2;
        Check(core.Profile.ProfileName == "ai-usage-openai-api", "OpenAI: isolated profile name");
        var environment = await AiUsageWebSession.GetEnvironmentAsync(folder);
        var reader = new AiUsageWebReader();
        var discoveries = 0;
        var navigations = 0;
        var queries = 0;
        var robots = 0;
        var queryStatus = 200;
        var login = false;
        var loginStatus = 200;
        var redirect = false;
        var nullViewers = 0;
        var denied = false;
        var museCalls = 0;
        var musePages = 0;
        var status = 403;
        var error = """{"error":"denied"}""";
        var unexpected = 0;
        var billingPages = 0;
        var initialRendering = session.RenderingForVerify;
        var renderedBilling = false;
        var robotsStatus = 200;
        Check(!initialRendering.Visible && core.IsMuted, "web: hidden and muted by default");
        try
        {
            await session.WithOffscreenRenderingAsync(() => Task.FromException<string>(new TimeoutException()));
            Check(false, "OpenAI: rendering scope must propagate failures");
        }
        catch (TimeoutException)
        {
            Check(session.RenderingForVerify == initialRendering && core.IsMuted, "OpenAI: restore visibility and bounds after failure");
        }
        var scenario = "normal";
        var readAfterRenewal = false;
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, args) =>
        {
            CoreWebView2WebResourceResponse Reply(string text, int code = 200, string headers = "") =>
                environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(text)), code,
                    code == 200 ? "OK" : "Fixture", "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\n" + headers);
            CoreWebView2WebResourceResponse Redirect(string url) => Reply("", 302, "Location: " + url + "\r\n");
            // Fail closed for every resource, even if a fixture does not recognize the request.
            args.Response = Reply("", 404);
            var uri = new Uri(args.Request.Uri);
            var path = uri.AbsolutePath;
            var document = args.ResourceContext == CoreWebView2WebResourceContext.Document;
            if (path == "/favicon.ico") return;
            // WebView2 raises this before NavigationStarting cancels the redirect; the page never loads.
            if (uri.Host == "other.invalid") return;
            if (uri.Host == "platform.openai.com")
            {
                if (path == "/settings/organization/billing/overview")
                {
                    billingPages++;
                    var rendering = session.RenderingForVerify;
                    renderedBilling = rendering.Visible && rendering.Bounds is { Width: 1300, Height: 1600 } && core.IsMuted;
                    readAfterRenewal = true;
                }
                var mode = scenario == "rejected" && path != "/robots.txt" ? "renewing"
                    : readAfterRenewal && (scenario is "expired" or "rejected") ? "normal" : scenario;
                args.Response = Reply("<script>const scenario = " + JsonSerializer.Serialize(mode) + ";\n" + FakeBillingPage + "</script>");
                return;
            }
            if (path == "/robots.txt")
            {
                robots++;
                args.Response = Reply("robots", robotsStatus);
                return;
            }
            if (uri.Host == "accounts.google.com")
            {
                args.Response = login ? Reply("sign in", loginStatus) : Redirect("https://gemini.google.com/accounts/SetOSID");
                return;
            }
            if (uri.Host == "gemini.google.com")
            {
                if (path == "/accounts/SetOSID") args.Response = Redirect("https://gemini.google.com/usage?renewed");
                else if (path == "/usage" && document)
                {
                    if (uri.Query == "?renewed") args.Response = Reply("ready");
                    else
                    {
                        navigations++;
                        args.Response = Redirect(denied ? "https://other.invalid/" : "https://accounts.google.com/ServiceLogin?passive");
                    }
                }
                else if (path == "/usage")
                {
                    discoveries++;
                    args.Response = redirect ? Redirect("https://accounts.google.com/ServiceLogin?passive")
                        : Reply("""<script type="application/json">{"expected":[{"id":"usage:0","querySignature":"current","variables":{}}]}</script>""");
                    redirect = false;
                }
                else if (path.EndsWith("/executeQuery", StringComparison.Ordinal))
                {
                    queries++;
                    args.Response = queryStatus != 200 ? Reply(error, queryStatus)
                        : nullViewers > 0 ? Reply("""{"data":{"viewer":null}}""")
                        : Reply("""{"data":{"viewer":{"rpcs":{"getUsageInfo":{"pools":[{"poolType":"GXU_WEEKLY","percentageUsed":0.25}]}}}}}""");
                    if (nullViewers > 0) nullViewers--;
                    queryStatus = 200;
                }
                return;
            }
            if (uri.Host == "muse.ai")
            {
                if (path == "/settings") args.Response = Reply("gate");
                else if (args.Request.Method == "POST")
                    args.Response = Reply(++museCalls == 2 ? "1:{}" : """1:{"success":true,"subscription":{"usage":{"percentUsed":10}}}""");
                else if (path == "/") { musePages++; args.Response = Reply("static/chunks/app.js"); }
                else if (path.EndsWith("/app.js", StringComparison.Ordinal))
                    args.Response = Reply("e.A(42).then(({preloadSettings  [42,e=>{e.v(x=>Promise.all([\"static/chunks/settings.js\"]");
                else args.Response = Reply("""createServerReference("0000000000000000000000000000000000000000",null,"fetchSubscriptionAction")""");
                return;
            }
            if (path == "/api/organizations")
                args.Response = Reply("""[{"uuid":"00000000-0000-4000-8000-000000000002","capabilities":["chat","api"]}]""");
            else if (path.EndsWith("/usage", StringComparison.Ordinal) || path.EndsWith("/credits", StringComparison.Ordinal) || path == "/tun/m/ccu-info")
                args.Response = Reply(error, status);
            else unexpected++;
        };

        Task<AiUsageResult> Read(string id) => reader.ReadAsync(session, id, token);
        Check((await Read("claude")).ErrorCode == "unavailable" && (await Read("colab")).ErrorCode == "unavailable"
            && (await Read("claude-api")).ErrorCode == "noAccess", "web: signed-in 403 error classifications");
        error = "<html>challenge";
        Check((await Read("claude-api")).ErrorCode == "blocked", "web: Console HTML 403 keeps the last reading");
        status = 401;
        Check((await Read("colab")).Status == "signedOut", "web: Colab 401 even for HTML");
        error = """{"error":"denied"}""";
        Check((await Read("claude-api")).Status == "signedOut" && (await Read("claude")).Status == "signedOut",
            "web: JSON 401 still classified as signed out");
        robotsStatus = 404;
        status = 200;
        error = """{"currentBalance":12.5,"consumptionRateHourly":1}""";
        Check((await Read("colab")).Reading?.BalanceList is [{ Amount: 12.5m }],
            "web: 404 robots document permits the subsequent same-origin fetch");
        robotsStatus = 200;
        error = """{"error":"denied"}""";
        Check((await Read("muse")).Status == "ok" && (await Read("muse")).Status == "ok" && museCalls == 3 && musePages == 2,
            "Muse: unreadable cached action is rediscovered once");

        Check((await Read("gemini")).Status == "ok" && discoveries == 1, "Gemini: discover query");
        foreach (var code in new[] { 400, 404, 409, 429, 503 })
        {
            var before = discoveries;
            queryStatus = code;
            var result = await Read("gemini");
            Check(code < 429 ? result.Status == "ok" && discoveries == before + 1
                : result.ErrorCode == "unavailable" && discoveries == before,
                $"Gemini: cached query HTTP {code}");
        }
        var previous = (robots, queries, discoveries);
        nullViewers = 1;
        Check((await Read("gemini")).Status == "ok" && navigations == 1 && robots == previous.robots + 2
            && queries == previous.queries + 2 && discoveries == previous.discoveries, "Gemini: null viewer renews then retries from robots");
        nullViewers = 2;
        Check((await Read("gemini")).Status == "signedOut" && navigations == 2 && nullViewers == 0,
            "Gemini: only one renewal for repeated signed-out viewer");
        reader = new AiUsageWebReader();
        redirect = true;
        Check((await Read("gemini")).Status == "ok" && navigations == 3, "Gemini: discovery redirect renews passively");
        login = true;
        queryStatus = 403;
        Check((await Read("gemini")).Status == "signedOut" && navigations == 4 && new Uri(core.Source).Host == "accounts.google.com",
            "Gemini: remaining at accounts after 403 is signed out");
        loginStatus = 503;
        queryStatus = 403;
        Check((await Read("gemini")).ErrorCode == "network", "Gemini: an accounts error page is not signed out");
        loginStatus = 200;
        login = false;
        denied = true;
        queryStatus = 401;
        Check((await Read("gemini")).ErrorCode == "network", "Gemini: transit to any third origin is denied");

        async Task CheckRestored()
        {
            var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Started(object? sender, CoreWebView2NavigationStartingEventArgs args) => cancelled.TrySetResult(args.Cancel);
            core.NavigationStarting += Started;
            try
            {
                core.Navigate("https://accounts.google.com/");
                Check(await cancelled.Task.WaitAsync(token), "Gemini: temporary origin permission was revoked");
                await Task.Delay(100, token);
            }
            finally { core.NavigationStarting -= Started; }
        }
        await CheckRestored();
        denied = false;
        try
        {
            var final = await session.NavigateAsync(new Uri("https://gemini.google.com/usage"), TimeSpan.FromSeconds(10), token,
                new Uri("https://accounts.google.com"));
            Check(final == "https://gemini.google.com" && new Uri(core.Source).Query == "?renewed",
                "Gemini: passive redirect returns through SetOSID");
        }
        catch (AiUsageFetchException) { Check(false, "Gemini: passive redirect failed in fixture"); }
        await CheckRestored();

        foreach (var (mode, expected) in new[] { ("normal", "ok"), ("missing", "signedOut"), ("expired", "ok"),
            ("auth0", "ok"), ("forbidden", "noAccess"), ("challenge", "blocked"), ("ambiguous", "ambiguous"),
            ("throttle", "unavailable"), ("bad", "ok"), ("oversize", "ok"), ("missingRows", "ok"), ("optional", "ok"),
            ("badTotal", "changed"), ("offline", "network"), ("401", "unavailable"),
            ("bounce", "unavailable"), ("rejected", "ok") })
        {
            scenario = mode;
            readAfterRenewal = false;
            billingPages = 0;
            renderedBilling = false;
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            var result = await Read("openai-api");
            var renewal = mode is "expired" or "401" or "bounce" or "rejected";
            if (mode == "rejected") Check(elapsed.Elapsed is { TotalSeconds: >= 2 and < 9 },
                "OpenAI: after a refusal, wait for the site to replace the login and then continue at once");
            var totalOnly = mode is "bad" or "oversize" or "missingRows";
            Check((result.ErrorCode ?? result.Status) == expected && billingPages == (renewal ? 1 : 0)
                && (expected != "ok" || result.Reading?.BalanceList is [{ Amount: 8m } balance]
                    && (balance.ExpiresAt is null) == totalOnly), $"OpenAI: {mode}");
            if (renewal) Check(renderedBilling && session.RenderingForVerify == initialRendering && core.IsMuted,
                $"OpenAI: full-size rendering only during renewal ({mode})");
            var raw = await session.EvaluateAsync(AiUsageWebReader.OpenAiCreditsExpression, TimeSpan.FromSeconds(5), token);
            if (totalOnly) Check(raw == """{"total":8,"grants":null}""", $"OpenAI: discard the entire unknown breakdown ({mode})");
            Check(!raw.Contains("fake-token") && !raw.Contains("sess-") && !raw.Contains("fake-org"),
                $"OpenAI: no credentials or ids returned ({mode})");
            Check(await core.ExecuteScriptAsync("window.onlyGet && " + (expected == "ok" ? "window.grantReads === 2" : "true")) == "true",
                $"OpenAI: credit grants only by GET ({mode})");
        }
        Check(unexpected == 0, "offline: no unexpected site requests");
    }

    // Simulated storage lives in memory. The fake fetch checks the method and authority before answering.
    private const string FakeBillingPage = """
        // The billing page of an ended login leaves for the sign-in site before it has loaded.
        if (scenario === "bounce" && location.pathname !== "/robots.txt") location.href = "https://other.invalid/";
        window.onlyGet = true;
        window.grantReads = 0;
        let token = "fake-token." + btoa(JSON.stringify({exp:scenario === "expired" || scenario === "bounce" ? 1 : 4102444800})) + ".signature";
        if (scenario === "renewing") setTimeout(() => { token = token.replace("fake", "new"); }, 2000);
        const fallback = "@@auth0spajs@@::app::https://api.openai.com/v1::scopes";
        Object.defineProperty(window, "localStorage", { value: {
          length: 1, key: () => fallback,
          getItem(key) {
            if (scenario === "missing") return null;
            if (key === "oai/activeOrg") return scenario === "ambiguous" ? null : JSON.stringify("fake-org-b");
            if (scenario === "auth0") return key === fallback ? JSON.stringify({body:{access_token:token}}) : null;
            return key === "oai-auth:onboard" ? JSON.stringify({accessToken:token}) : null;
          }
        }});
        window.fetch = async (url, options) => {
          const json = (obj, status = 200) => new Response(JSON.stringify(obj), {status});
          if (scenario === "offline" || options.credentials !== "omit" || options.mode !== "cors" ||
              options.cache !== "no-store" || !options.signal || options.redirect !== "error") throw Error();
          if (url === "https://api.openai.com/v1/dashboard/onboarding/login") {
            if (options.method !== "POST" || options.headers.Authorization !== "Bearer " + token ||
                options.body !== '{"app":"api"}' || options.headers["Content-Type"] !== "application/json") throw Error();
            if (scenario === "401" || scenario === "rejected") return json({},401);
            return json({user:{session:{sensitive_id:"sess-fixture"},orgs:{data:[
              {id:"fake-org-a",is_default:scenario !== "ambiguous"},{id:"fake-org-b",is_default:false}
            ]}}});
          }
          if (url !== "https://api.openai.com/v1/dashboard/billing/credit_grants") throw Error();
          window.grantReads++;
          if (options.method !== "GET" || options.body != null) window.onlyGet = false;
          if (options.headers.Authorization !== "Bearer sess-fixture" || options.headers["OpenAI-Organization"] !== "fake-org-b") throw Error();
          if (scenario === "forbidden") return json({error:"sess-fixture"},403);
          if (scenario === "challenge") return new Response("<html>", {status:403});
          if (scenario === "throttle") return json({},429);
          const grant = {grant_amount:10,used_amount:2,effective_at:1700000000,expires_at:2100000000,
            is_scheduled:false,id:"fake-org-b",name:token};
          if (scenario === "bad") grant.used_amount = "sess-fixture";
          if (scenario === "optional") return json({total_available:8, grants:{data:[
            {grant_amount:10, used_amount:2, expires_at:2100000000}
          ]}});
          if (scenario === "missingRows") return json({total_available:8,grants:{data:{}}});
          if (scenario === "badTotal") return json({total_available:token,grants:{data:[]}});
          return json({total_available:8,grants:{data:Array(scenario === "oversize" ? 501 : 1).fill(grant)}});
        };
        """;
}
