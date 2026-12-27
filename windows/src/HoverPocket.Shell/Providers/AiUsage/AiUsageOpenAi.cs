using System.Text.Json;

namespace HoverPocket.Shell.Providers.AiUsage;

internal sealed partial class AiUsageWebReader
{
    private static async Task<AiUsageResult> ReadOpenAiAsync(AiUsageWebSession session, CancellationToken token)
    {
        for (var attempt = 0; ; attempt++)
        {
            await session.NavigateAsync(new Uri("https://platform.openai.com/robots.txt"), NavigationTimeout, token);
            var json = await session.EvaluateAsync(OpenAiCreditsExpression, DiscoveryTimeout, token);
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return AiUsageResult.Failure(AiUsageErrorCodes.Changed);
            if (root.TryGetProperty("signedOut", out var absent) && absent.ValueKind == JsonValueKind.True)
                return AiUsageResult.SignedOut();
            if (root.TryGetProperty("expired", out var expired) && expired.ValueKind == JsonValueKind.True)
            {
                if (attempt != 0) return AiUsageResult.Failure(AiUsageErrorCodes.Unavailable);
                var rejected = root.TryGetProperty("rejected", out var refused) && refused.ValueKind == JsonValueKind.True;
                // Only the site's own page renews the login. Return to a plain document before reading again.
                var state = await session.WithOffscreenRenderingAsync(async () =>
                {
                    await session.NavigateAsync(SignInUri(AiUsageServiceIds.OpenAiApi), NavigationTimeout, token);
                    return await session.EvaluateAsync(OpenAiRenewalExpression(rejected), NavigationTimeout, token);
                });
                if (state == "signedOut") return AiUsageResult.SignedOut();
                if (state != "ready") return AiUsageResult.Failure(AiUsageErrorCodes.Unavailable);
                continue;
            }
            if (ReadDiscoveredString(root, "error") is { } code)
                return AiUsageResult.Failure(code is AiUsageErrorCodes.Network or AiUsageErrorCodes.Blocked
                    or AiUsageErrorCodes.Ambiguous or AiUsageErrorCodes.Unavailable or AiUsageErrorCodes.NoAccess
                    ? code : AiUsageErrorCodes.Changed);
            return AiUsageResult.Success(AiUsageParsers.ParseOpenAiCredits(root, DateTimeOffset.UtcNow));
        }
    }

    private const string OpenAiTokenScript = """
        const readToken = () => {
          const stored = key => {
            try { return JSON.parse(localStorage.getItem(key)); } catch { return null; }
          };
          let value = stored("oai-auth:onboard")?.accessToken;
          if (typeof value !== "string" || !value) {
            for (let i = 0; i < localStorage.length; i++) {
              const key = localStorage.key(i);
              if (!key?.startsWith("@@auth0spajs@@::") || !key.includes("::https://api.openai.com/v1::")) continue;
              value = stored(key)?.body?.access_token;
              if (typeof value === "string" && value) break;
            }
          }
          if (typeof value !== "string" || !value) return null;
          let exp;
          try {
            const parts = value.split(".");
            if (parts.length === 3) exp = JSON.parse(atob(parts[1].replace(/-/g, "+").replace(/_/g, "/")))?.exp;
          } catch { }
          return { value, jwt: Number.isFinite(exp), expired: Number.isFinite(exp) && exp * 1000 <= Date.now() };
        };
        """;

    /// <param name="rejected">The site refused a login that has not expired by this PC's clock, so wait for another one.</param>
    internal static string OpenAiRenewalExpression(bool rejected) => """
        (async () => {
          if (location.origin !== "https://platform.openai.com") return "unavailable";
          /*TOKEN*/
          try {
            const start = Date.now();
            const first = readToken()?.value;
            for (;;) {
              const token = readToken();
              const elapsed = Date.now() - start;
              const settled = token?.jwt && (!/*REJECTED*/ || token.value !== first);
              if (token && !token.expired && (settled || elapsed >= 10000)) return "ready";
              if (elapsed >= 20000) return token ? "unavailable" : "signedOut";
              await new Promise(resolve => setTimeout(resolve, 250));
            }
          } catch { return "unavailable"; }
        })()
        """.Replace("/*TOKEN*/", OpenAiTokenScript, StringComparison.Ordinal)
        .Replace("/*REJECTED*/", rejected ? "true" : "false", StringComparison.Ordinal);

    internal static string OpenAiCreditsExpression => OpenAiCreditsScript
        .Replace("/*TOKEN*/", OpenAiTokenScript, StringComparison.Ordinal)
        .Replace("/*READ_CAPPED*/", AiUsageWebSession.ReadCappedScript, StringComparison.Ordinal);

    // Never serialize site objects, arbitrary strings or exception details across the WebView boundary.
    private const string OpenAiCreditsScript = """
        (async () => {
          const fail = error => JSON.stringify({ error });
          if (location.origin !== "https://platform.openai.com") return fail("network");
          /*TOKEN*/
          /*READ_CAPPED*/
          const options = () => ({
            credentials: "omit", mode: "cors", cache: "no-store", redirect: "error",
            signal: AbortSignal.timeout(20000)
          });
          const read = async response => {
            if (response.status === 401) return { failure: JSON.stringify({ expired: true, rejected: true }) };
            if (response.status === 429 || response.status >= 500) return { failure: fail("unavailable") };
            const body = await readCapped(response, 1048576);
            let data;
            if (!body.truncated) {
              try { data = JSON.parse(body.text); } catch { }
            }
            if (response.status === 403) {
              const error = data?.error;
              const denied = typeof error === "string" || (error && typeof error === "object" && !Array.isArray(error));
              return { failure: fail(denied ? "noAccess" : "blocked") };
            }
            if (response.status !== 200 || !data) return { failure: fail("changed") };
            return { data };
          };
          try {
            const token = readToken();
            if (!token) return JSON.stringify({ signedOut: true });
            if (token.expired) return JSON.stringify({ expired: true });
            const login = await read(await fetch("https://api.openai.com/v1/dashboard/onboarding/login", {
              ...options(), method: "POST", body: '{"app":"api"}',
              headers: { Authorization: "Bearer " + token.value, "Content-Type": "application/json" }
            }));
            if (login.failure) return login.failure;
            const session = login.data.user?.session?.sensitive_id;
            const orgs = login.data.user?.orgs?.data;
            if (typeof session !== "string" || !session.startsWith("sess-") || session.length <= 5 ||
                !Array.isArray(orgs) || orgs.some(o => typeof o?.id !== "string" || !o.id)) return fail("changed");
            let active = localStorage.getItem("oai/activeOrg");
            try { active = JSON.parse(active); } catch { }
            const defaults = orgs.filter(o => o.is_default === true);
            const org = orgs.find(o => o.id === active) ?? (defaults.length === 1 ? defaults[0] : orgs.length === 1 ? orgs[0] : null);
            if (!org) return fail("ambiguous");

            // POST on this endpoint would purchase credits. Only a literal GET is allowed.
            const credits = await read(await fetch("https://api.openai.com/v1/dashboard/billing/credit_grants", {
              ...options(), method: "GET",
              headers: { Authorization: "Bearer " + session, "OpenAI-Organization": org.id }
            }));
            if (credits.failure) return credits.failure;
            const total = credits.data.total_available;
            if (!Number.isFinite(total)) return fail("changed");
            const totalOnly = () => JSON.stringify({ total, grants: null });
            const rows = credits.data.grants?.data;
            if (!Array.isArray(rows) || rows.length > 500) return totalOnly();
            const validTime = value => Number.isFinite(value) && value >= 0 && value <= 253402300799;
            const validAmount = value => Number.isFinite(value) && value >= 0 && value <= 7.922816251426433e28
              && (value === 0 || value >= 1e-28);
            const grants = [];
            for (const row of rows) {
              const granted = row?.grant_amount, used = row?.used_amount;
              if (!row || typeof row !== "object") return totalOnly();
              const { effective_at: effectiveAt = 0, expires_at: expiresAt, is_scheduled: scheduled = false } = row;
              if (!validAmount(granted) || !validAmount(used) || !validTime(effectiveAt) ||
                  !(expiresAt === null || validTime(expiresAt)) || typeof scheduled !== "boolean") return totalOnly();
              grants.push({ granted, used, effectiveAt, expiresAt, scheduled });
            }
            return JSON.stringify({ total, grants });
          } catch { return fail("network"); }
        })()
        """;
}
