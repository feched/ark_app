using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using API_ARK;
using ark_app.Services;
using Microsoft.Extensions.Configuration;

namespace ARK_Tests;

/// <summary>
/// Проверки продакшн-безопасности: строгая проверка SSL-сертификата на клиенте
/// и отсутствие реальных секретов в файлах конфигурации.
/// </summary>
public class SecurityConfigTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("0")]
    [InlineData("false")]
    [InlineData("no")]
    public void SelfSignedOptIn_Disabled_ByDefault(string? value)
    {
        Assert.False(ApiClient.IsSelfSignedAllowed(value));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("true")]
    [InlineData("TRUE")]
    [InlineData(" true ")]
    public void SelfSignedOptIn_Enabled_OnlyByExplicitValue(string? value)
    {
        Assert.True(ApiClient.IsSelfSignedAllowed(value));
    }

    [Fact]
    public void CreateHandler_Default_KeepsStrictCertificateValidation()
    {
        using var handler = ApiClient.CreateHandler(allowSelfSigned: false);

        Assert.Null(handler.ServerCertificateCustomValidationCallback);
    }

    [Fact]
    public void CreateHandler_OptIn_InstallsCallback()
    {
        using var handler = ApiClient.CreateHandler(allowSelfSigned: true);

        Assert.NotNull(handler.ServerCertificateCustomValidationCallback);
    }

    [Fact]
    public void SelfSignedCallback_AllowsOnlySelfSignedLoopbackCertificate()
    {
        using var handler = ApiClient.CreateHandler(allowSelfSigned: true);
        var callback = handler.ServerCertificateCustomValidationCallback;
        Assert.NotNull(callback);

        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(
            "CN=localhost",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(1));

        var localhostRequest = new HttpRequestMessage(HttpMethod.Get, "https://localhost:7015/");
        Assert.True(callback!(
            localhostRequest,
            certificate,
            null,
            SslPolicyErrors.RemoteCertificateChainErrors));

        var loopbackIpRequest = new HttpRequestMessage(HttpMethod.Get, "https://127.0.0.1:7015/");
        Assert.True(callback!(
            loopbackIpRequest,
            certificate,
            null,
            SslPolicyErrors.RemoteCertificateChainErrors));

        var remoteRequest = new HttpRequestMessage(HttpMethod.Get, "https://api.example.com/");
        Assert.False(callback!(
            remoteRequest,
            certificate,
            null,
            SslPolicyErrors.RemoteCertificateChainErrors));

        Assert.False(callback!(
            localhostRequest,
            certificate,
            null,
            SslPolicyErrors.RemoteCertificateNameMismatch));

        Assert.False(callback!(
            localhostRequest,
            null,
            null,
            SslPolicyErrors.RemoteCertificateNotAvailable));

        Assert.True(callback!(
            localhostRequest,
            certificate,
            null,
            SslPolicyErrors.None));
    }

    [Fact]
    public void Build_WithPlaceholderConnectionString_ThrowsClearError()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            ArkApiHost.Build(Array.Empty<string>(), builder =>
            {
                builder.Environment.EnvironmentName = "Production";
                builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] =
                        "Host=localhost;Port=5432;Database=ark_db;Username=postgres;Password=CHANGE_ME",
                    ["Jwt:Key"] = "CHANGE_ME_USE_A_LONG_RANDOM_SECRET_AT_LEAST_32_CHARS"
                });
            }));

        Assert.Contains("ConnectionStrings__DefaultConnection", exception.Message);
    }

    [Fact]
    public void Build_WithPlaceholderJwtKey_ThrowsClearError()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            ArkApiHost.Build(Array.Empty<string>(), builder =>
            {
                builder.Environment.EnvironmentName = "Production";
                builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] =
                        "Host=localhost;Port=5432;Database=ark_db;Username=postgres;Password=not-a-placeholder",
                    ["Jwt:Key"] = "CHANGE_ME_USE_A_LONG_RANDOM_SECRET_AT_LEAST_32_CHARS"
                });
            }));

        Assert.Contains("Jwt__Key", exception.Message);
    }

    [Fact]
    public void Build_WithShortJwtKey_ThrowsClearError()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            ArkApiHost.Build(Array.Empty<string>(), builder =>
            {
                builder.Environment.EnvironmentName = "Production";
                builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] =
                        "Host=localhost;Port=5432;Database=ark_db;Username=postgres;Password=not-a-placeholder",
                    ["Jwt:Key"] = "too-short-key"
                });
            }));

        Assert.Contains("Jwt__Key", exception.Message);
    }

    [Fact]
    public async Task Build_InTestingEnvironment_SkipsSecretValidation()
    {
        // ApiFactory задаёт Jwt:Key и заменяет PostgreSQL на EF InMemory,
        // поэтому строка подключения в тестовой конфигурации отсутствует.
        var app = ArkApiHost.Build(Array.Empty<string>(), builder =>
        {
            builder.Environment.EnvironmentName = "Testing";
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = "integration-test-signing-key-that-is-long-enough-123456",
                ["Jwt:Issuer"] = "ARK_API",
                ["Jwt:Audience"] = "ARK_Client"
            });
        });

        try
        {
            Assert.NotNull(app);
        }
        finally
        {
            await app.DisposeAsync();
        }
    }

    [Fact]
    public async Task Build_WithValidSecrets_Succeeds()
    {
        var app = ArkApiHost.Build(Array.Empty<string>(), builder =>
        {
            builder.Environment.EnvironmentName = "Production";
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] =
                    "Host=localhost;Port=5432;Database=ark_db;Username=postgres;Password=secret-value",
                ["Jwt:Key"] = "valid-integration-test-signing-key-at-least-32-chars",
                ["Jwt:Issuer"] = "ARK_API",
                ["Jwt:Audience"] = "ARK_Client"
            });
        });

        try
        {
            Assert.NotNull(app);
        }
        finally
        {
            await app.DisposeAsync();
        }
    }

    [Fact]
    public void ConfigFiles_DoNotContainRealSecrets()
    {
        var repoRoot = FindRepoRoot();

        var appsettings = File.ReadAllText(
            Path.Combine(repoRoot, "API_ARK", "appsettings.json"));
        var developmentExample = File.ReadAllText(
            Path.Combine(repoRoot, "API_ARK", "appsettings.Development.example.json"));

        Assert.Contains("CHANGE_ME", appsettings);
        Assert.Contains("CHANGE_ME", developmentExample);

        // appsettings.Development.json игнорируется Git (локальный файл),
        // но и в нём не должно оставаться реальных секретов.
        var developmentPath = Path.Combine(repoRoot, "API_ARK", "appsettings.Development.json");
        if (File.Exists(developmentPath))
        {
            var development = File.ReadAllText(developmentPath);
            Assert.DoesNotContain("qwerty", development, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("ЭТОТ_КЛЮЧ", development, StringComparison.Ordinal);
            Assert.Contains("CHANGE_ME", development);
        }

        var gitignore = File.ReadAllText(Path.Combine(repoRoot, ".gitignore"));
        Assert.Contains("appsettings.Development.json", gitignore);
    }

    private static string FindRepoRoot(
        [System.Runtime.CompilerServices.CallerFilePath] string sourceFile = "")
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(sourceFile)!);
        while (directory is not null &&
               !File.Exists(Path.Combine(directory.FullName, "ark_app.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory!.FullName;
    }
}
