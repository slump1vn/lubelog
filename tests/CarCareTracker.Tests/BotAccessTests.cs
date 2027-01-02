using CarCareTracker.Logic;
using CarCareTracker.Mcp;
using CarCareTracker.Models.Api;
using Xunit;

namespace CarCareTracker.Tests
{
    public class BotAccessTests
    {
        [Theory]
        [InlineData("GET", "/api/v1/tasks", true)]
        [InlineData("POST", "/api/v1/tasks", true)]
        [InlineData("GET", "/api/v1/tasks/5", true)]
        [InlineData("PUT", "/api/v1/tasks/5", true)]
        [InlineData("DELETE", "/api/v1/tasks/5", true)]
        [InlineData("POST", "/api/v1/tasks/5/complete", true)]
        [InlineData("POST", "/api/v1/tasks/5/reopen", true)]
        [InlineData("POST", "/api/v1/tasks/5/restore", true)]
        [InlineData("POST", "/mcp", true)]
        [InlineData("POST", "/mcp/", true)]
        [InlineData("PUT", "/api/v1/tasks/settings", false)]
        [InlineData("POST", "/api/v1/tasks/batch", false)]
        [InlineData("POST", "/api/v1/tasks/read-note", false)]
        [InlineData("DELETE", "/api/v1/tasks", false)]
        [InlineData("GET", "/api/v1/tasks/5/complete", false)]
        [InlineData("POST", "/api/v1/tasks/5/other", false)]
        [InlineData("POST", "/api/v1/tasks/5/complete/x", false)]
        [InlineData("GET", "/api/v1/tasksx", false)]
        [InlineData("GET", "/api/v1/finance/dashboard", false)]
        [InlineData("GET", "/api/v1/ha/tasks", false)]
        [InlineData("GET", "/mcp/other", false)]
        [InlineData("GET", "/Home/Index", false)]
        [InlineData("GET", "/", false)]
        [InlineData("GET", null, false)]
        public void ABotReachesTheSharedTasksOnly(string method, string? path, bool allowed)
        {
            Assert.Equal(allowed, SessionRules.BotMayCall(method, path));
        }

        [Theory]
        [InlineData(null, true)]
        [InlineData("https://family.example", true)]
        [InlineData("https://evil.example", false)]
        [InlineData("https://family.example.evil.example", false)]
        [InlineData("null", false)]
        public void OtherWebsitesCannotCallMcp(string? origin, bool allowed)
        {
            Assert.Equal(allowed, SessionRules.IsOwnOrigin(origin, "family.example"));
        }

        [Fact]
        public void ABotTokenIsNotAHomeAssistantToken()
        {
            var secret = SessionRules.NewSecret();
            var token = SessionRules.FormatBotToken(42, secret);
            Assert.True(SessionRules.TryParseBotToken(token, out int id, out string parsed));
            Assert.Equal(42, id);
            Assert.Equal(secret, parsed);
            Assert.False(SessionRules.TryParseIntegrationToken(token, out _, out _));
            Assert.False(SessionRules.TryParseBotToken(SessionRules.FormatIntegrationToken(42, secret), out _, out _));
            Assert.False(SessionRules.TryParseBotToken("sbot_42.short", out _, out _));
        }

        [Fact]
        public void OnlyTheAssistantGetsATokenForMcp()
        {
            const string site = "https://family.example";
            var claude = OAuthRules.FindClient(OAuthRules.ClaudeClientId)!;
            var phone = OAuthRules.FindClient(OAuthRules.IosClientId)!;
            Assert.True(claude.TasksOnly);
            Assert.All(OAuthRules.Clients.Where(x => x != claude), x => Assert.False(x.TasksOnly));
            Assert.True(OAuthRules.IsAllowedResource(claude, site + "/mcp", site));
            Assert.True(OAuthRules.IsAllowedResource(claude, site + "/mcp/", site));
            Assert.True(OAuthRules.IsAllowedResource(claude, null, site));
            Assert.False(OAuthRules.IsAllowedResource(claude, site, site));
            Assert.False(OAuthRules.IsAllowedResource(claude, "https://other.example/mcp", site));
            Assert.True(OAuthRules.IsAllowedResource(phone, null, site));
            Assert.False(OAuthRules.IsAllowedResource(phone, site + "/mcp", site));
        }

        [Theory]
        [InlineData("everyone", 0)]
        [InlineData("", 0)]
        [InlineData(" BÌNH ", 7)]
        [InlineData("root", -1)]
        [InlineData("An", null)]
        [InlineData("nobody", null)]
        public void AssigneeIsFoundByNameAndNeverGuessed(string name, int? expected)
        {
            var members = new List<TaskMemberDto> { new() { Id = -1, Name = "root" }, new() { Id = 7, Name = "Bình" }, new() { Id = 8, Name = "An" }, new() { Id = 9, Name = "an" } };
            Assert.Equal(expected, TaskMcpTools.FindAssignee(name, members));
        }
    }
}
