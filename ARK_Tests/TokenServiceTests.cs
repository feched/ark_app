using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using API_ARK.Services;
using Microsoft.Extensions.Configuration;

namespace ARK_Tests;

public class TokenServiceTests
{
    private static TokenService CreateService(DateTimeOffset now) =>
        new(BuildConfiguration(), new FixedTimeProvider(now));

    private static IConfiguration BuildConfiguration() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = "unit-test-signing-key-that-is-long-enough-1234567890",
                ["Jwt:Issuer"] = "ARK_API",
                ["Jwt:Audience"] = "ARK_Client",
                ["Jwt:AccessTokenMinutes"] = "15",
                ["Auth:RememberMeDays"] = "30",
                ["Auth:SessionHours"] = "8"
            })
            .Build();

    [Fact]
    public void CreateAccessToken_ContainsUserAndRole_WithConfiguredLifetime()
    {
        var now = new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
        var service = CreateService(now);

        var (token, expiresAt) = service.CreateAccessToken(42, "Methodologist");

        Assert.Equal(now.UtcDateTime.AddMinutes(15), expiresAt);
        Assert.False(string.IsNullOrWhiteSpace(token));

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
        Assert.Equal("42", jwt.Claims.Single(c => c.Type == ClaimTypes.NameIdentifier).Value);
        Assert.Equal("Methodologist", jwt.Claims.Single(c => c.Type == ClaimTypes.Role).Value);
        Assert.Equal(now.UtcDateTime, jwt.ValidFrom);
        Assert.Equal(expiresAt, jwt.ValidTo);
    }

    [Theory]
    [InlineData(true, 30)]
    [InlineData(false, 8)]
    public void GetRefreshExpiry_UsesRememberMeLifetime(bool rememberMe, int expected)
    {
        var now = new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
        var service = CreateService(now);

        var expiry = service.GetRefreshExpiry(rememberMe);

        var expectedExpiry = rememberMe
            ? now.UtcDateTime.AddDays(expected)
            : now.UtcDateTime.AddHours(expected);

        Assert.Equal(expectedExpiry, expiry);
    }

    [Fact]
    public void GenerateRefreshToken_IsRandomAndUrlSafe()
    {
        var first = TokenService.GenerateRefreshToken();
        var second = TokenService.GenerateRefreshToken();

        Assert.NotEqual(first, second);
        Assert.DoesNotContain('+', first);
        Assert.DoesNotContain('/', first);
        Assert.DoesNotContain('=', first);
    }

    [Fact]
    public void HashRefreshToken_IsDeterministicSha256Hex()
    {
        const string token = "sample-refresh-token";

        var first = TokenService.HashRefreshToken(token);
        var second = TokenService.HashRefreshToken(token);

        Assert.Equal(first, second);
        Assert.Equal(64, first.Length);
        Assert.Matches("^[0-9a-f]{64}$", first);
        Assert.NotEqual(first, TokenService.HashRefreshToken(token + "x"));
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _now;

        public FixedTimeProvider(DateTimeOffset now) => _now = now;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}
