using CarCareTracker.Models;
using System.Security.Cryptography;
using System.Text;

namespace CarCareTracker.Logic
{
    /// <summary>
    /// Rules for per-device sessions, as pure functions so they can be tested without storage.
    /// </summary>
    public static class SessionRules
    {
        /// <summary>How often the last-seen time is written, so that each request does not write.</summary>
        public static readonly TimeSpan SeenInterval = TimeSpan.FromMinutes(5);
        /// <summary>Ended sessions are kept this long for the device list, then deleted.</summary>
        public static readonly TimeSpan KeepEnded = TimeSpan.FromDays(30);

        /// <summary>A new secret with 256 bits from the system's secure random generator, base64url.</summary>
        public static string NewSecret()
        {
            return Base64Url(RandomNumberGenerator.GetBytes(32));
        }
        /// <summary>SHA-256 of the secret, base64url. The secret is random, so no salt or slow hash is needed.</summary>
        public static string Hash(string secret)
        {
            return Base64Url(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
        }
        /// <summary>True when the secret matches the stored hash, compared in constant time.</summary>
        public static bool Matches(string? secret, string storedHash)
        {
            if (string.IsNullOrEmpty(secret) || string.IsNullOrEmpty(storedHash))
            {
                return false;
            }
            var actual = Encoding.ASCII.GetBytes(Hash(secret));
            var expected = Encoding.ASCII.GetBytes(storedHash);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        /// <summary>Prefix of a Home Assistant token, so it is told apart from an OAuth access token.</summary>
        public const string IntegrationPrefix = "hass_";
        /// <summary>
        /// What a Home Assistant token may do: read /api/v1/ha/*, and, when it was made for that, finish or reopen a
        /// shared task. Everything else is refused, so a leaked token reveals and changes no more than that.
        /// </summary>
        public static bool IntegrationMayCall(string method, string? path, bool canCompleteTasks)
        {
            var parts = (path ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 4 || !new[] { "api", "v1", "ha" }.SequenceEqual(parts.Take(3), StringComparer.OrdinalIgnoreCase))
            {
                return false;
            }
            if (string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return canCompleteTasks && string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase) && parts.Length == 6
                && parts[3].Equals("tasks", StringComparison.OrdinalIgnoreCase)
                && (parts[5].Equals("complete", StringComparison.OrdinalIgnoreCase) || parts[5].Equals("reopen", StringComparison.OrdinalIgnoreCase));
        }
        /// <summary>How long a Home Assistant token lasts before a new one has to be made.</summary>
        public static readonly TimeSpan IntegrationLifetime = TimeSpan.FromDays(365);
        public const int MaxIntegrationTokensPerUser = 5;
        /// <summary>"hass_{sessionId}.{secret}": the id finds the record, the secret proves the holder.</summary>
        public static string FormatIntegrationToken(int sessionId, string secret) => $"{IntegrationPrefix}{sessionId}.{secret}";
        public static bool TryParseIntegrationToken(string? token, out int sessionId, out string secret) => TryParseToken(IntegrationPrefix, token, out sessionId, out secret);

        /// <summary>Prefix of a bot token.</summary>
        public const string BotPrefix = "sbot_";
        /// <summary>How long a bot token lasts before a new one has to be made.</summary>
        public static readonly TimeSpan BotLifetime = TimeSpan.FromDays(365);
        public const int MaxBotTokensPerUser = 5;
        public static string FormatBotToken(int sessionId, string secret) => $"{BotPrefix}{sessionId}.{secret}";
        public static bool TryParseBotToken(string? token, out int sessionId, out string secret) => TryParseToken(BotPrefix, token, out sessionId, out secret);
        public static bool IsMcp(string? path)
        {
            return string.Equals((path ?? string.Empty).TrimEnd('/'), OAuthRules.McpPath, StringComparison.OrdinalIgnoreCase);
        }
        /// <summary>True without an Origin header (not a browser) or when the page is on this site.</summary>
        public static bool IsOwnOrigin(string? origin, string? host)
        {
            return string.IsNullOrEmpty(origin) || (Uri.TryCreate(origin, UriKind.Absolute, out var uri) && string.Equals(uri.Authority, host, StringComparison.OrdinalIgnoreCase));
        }
        /// <summary>
        /// What a bot token may do: the shared to-do list, through REST or MCP. Everything it can do there can be undone
        /// (a deleted task stays in the bin for 30 days). Finance, health, vehicles, settings and accounts are refused.
        /// </summary>
        public static bool BotMayCall(string method, string? path)
        {
            if (IsMcp(path))
            {
                return true;
            }
            var parts = (path ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3 || !new[] { "api", "v1", "tasks" }.SequenceEqual(parts.Take(3), StringComparer.OrdinalIgnoreCase))
            {
                return false;
            }
            bool Is(params string[] methods) => methods.Contains(method, StringComparer.OrdinalIgnoreCase);
            if (parts.Length == 3)
            {
                return Is("GET", "POST");
            }
            if (!int.TryParse(parts[3], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _))
            {
                return false;
            }
            return parts.Length == 4 ? Is("GET", "PUT", "DELETE")
                : parts.Length == 5 && Is("POST") && new[] { "complete", "reopen", "restore" }.Contains(parts[4], StringComparer.OrdinalIgnoreCase);
        }
        private static bool TryParseToken(string prefix, string? token, out int sessionId, out string secret)
        {
            sessionId = 0;
            secret = string.Empty;
            if (string.IsNullOrEmpty(token) || !token.StartsWith(prefix, StringComparison.Ordinal))
            {
                return false;
            }
            var body = token[prefix.Length..];
            var dot = body.IndexOf('.');
            if (dot <= 0 || dot == body.Length - 1)
            {
                return false;
            }
            if (!int.TryParse(body[..dot], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out sessionId) || sessionId <= 0)
            {
                return false;
            }
            secret = body[(dot + 1)..];
            return secret.Length is >= 32 and <= 128;
        }
        public static bool IsActive(UserSession session, DateTime nowUtc)
        {
            return session.RevokedUtc == null && session.ExpiresUtc > nowUtc;
        }
        public static bool ShouldRecordSeen(DateTime lastSeenUtc, DateTime nowUtc)
        {
            return nowUtc - lastSeenUtc >= SeenInterval;
        }
        /// <summary>
        /// A short name for the device list from the browser's User-Agent, e.g. "iPhone · Safari".
        /// Empty when nothing is recognised. Only for display: the header is easy to fake.
        /// </summary>
        public static string DescribeDevice(string? userAgent)
        {
            if (string.IsNullOrWhiteSpace(userAgent))
            {
                return string.Empty;
            }
            string Has(params string[] parts) => parts.FirstOrDefault(x => userAgent.Contains(x, StringComparison.OrdinalIgnoreCase)) ?? string.Empty;
            string device = Has("iPhone") != "" ? "iPhone"
                : Has("iPad") != "" ? "iPad"
                : Has("Android") != "" ? "Android"
                : Has("Windows") != "" ? "Windows"
                : Has("Macintosh", "Mac OS X") != "" ? "Mac"
                : Has("CrOS") != "" ? "ChromeOS"
                : Has("Linux") != "" ? "Linux"
                : string.Empty;
            string browser = Has("Edg/", "EdgA/", "EdgiOS/") != "" ? "Edge"
                : Has("OPR/") != "" ? "Opera"
                : Has("SamsungBrowser/") != "" ? "Samsung Internet"
                : Has("CriOS/", "Chrome/") != "" ? "Chrome"
                : Has("FxiOS/", "Firefox/") != "" ? "Firefox"
                : Has("Safari/") != "" ? "Safari"
                : string.Empty;
            return string.Join(" · ", new[] { device, browser }.Where(x => x.Length > 0));
        }
        private static string Base64Url(byte[] bytes)
        {
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
    }
}
