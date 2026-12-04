using ark_app.Models;
using ark_app.Services;

namespace ARK_Tests;

public class TokenStorageTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "edocore-tests-" + Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(_directory, "session.json");

    [Fact]
    public void Load_WhenFileDoesNotExist_ReturnsNull()
    {
        var storage = new TokenStorage(FilePath);

        Assert.Null(storage.Load());
    }

    [Fact]
    public void SaveAndLoad_RoundTripsSession()
    {
        var storage = new TokenStorage(FilePath);
        var expected = new StoredSession
        {
            RefreshToken = "refresh-token",
            Role = "Teacher",
            Login = "teacher",
            RefreshTokenExpiresAt = new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc)
        };

        storage.Save(expected);
        var actual = storage.Load();

        Assert.NotNull(actual);
        Assert.Equal(expected.RefreshToken, actual!.RefreshToken);
        Assert.Equal(expected.Role, actual.Role);
        Assert.Equal(expected.Login, actual.Login);
        Assert.Equal(expected.RefreshTokenExpiresAt, actual.RefreshTokenExpiresAt);
    }

    [Fact]
    public void Save_CreatesMissingDirectory()
    {
        var storage = new TokenStorage(FilePath);

        storage.Save(new StoredSession { RefreshToken = "token" });

        Assert.True(File.Exists(FilePath));
    }

    [Fact]
    public void Load_WithCorruptedJson_ReturnsNull()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(FilePath, "{ not valid json");
        var storage = new TokenStorage(FilePath);

        Assert.Null(storage.Load());
    }

    [Fact]
    public void Clear_RemovesFile_AndIsIdempotent()
    {
        var storage = new TokenStorage(FilePath);
        storage.Save(new StoredSession { RefreshToken = "token" });

        storage.Clear();
        storage.Clear();

        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public void StoredSession_DoesNotSerializeAccessToken()
    {
        var storage = new TokenStorage(FilePath);
        storage.Save(new StoredSession { RefreshToken = "refresh" });

        var json = File.ReadAllText(FilePath);

        Assert.Contains("refreshToken", json);
        Assert.DoesNotContain("accessToken", json, StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }
}
