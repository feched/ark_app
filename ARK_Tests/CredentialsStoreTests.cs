using ark_app.Models;
using ark_app.Services;

namespace ARK_Tests;

public class CredentialsStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "educore-credentials-tests-" + Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(_directory, "credentials.json");

    [Fact]
    public void Load_WhenFileDoesNotExist_ReturnsEmpty()
    {
        var store = new CredentialsStore(FilePath);

        Assert.Empty(store.Load());
    }

    [Fact]
    public void SaveAndLoad_RoundTripsCredentials()
    {
        var store = new CredentialsStore(FilePath);

        store.Save("teacher", "secret-password");
        var loaded = store.Load();

        var saved = Assert.Single(loaded);
        Assert.Equal("teacher", saved.Login);
        Assert.Equal("secret-password", saved.Password);
        Assert.NotEqual(default, saved.LastUsedAt);
    }

    [Fact]
    public void Save_CreatesMissingDirectory()
    {
        var store = new CredentialsStore(FilePath);

        store.Save("teacher", "secret");

        Assert.True(File.Exists(FilePath));
    }

    [Fact]
    public void Save_SameLogin_UpdatesPassword_AndDoesNotDuplicate()
    {
        var store = new CredentialsStore(FilePath);

        store.Save("teacher", "old");
        store.Save("TEACHER", "new");

        var saved = Assert.Single(store.Load());
        Assert.Equal("new", saved.Password);
    }

    [Fact]
    public void Save_TrimsLogin_AndIgnoresBlankLogin()
    {
        var store = new CredentialsStore(FilePath);

        store.Save("  student  ", "secret");
        store.Save("   ", "ignored");

        var saved = Assert.Single(store.Load());
        Assert.Equal("student", saved.Login);
    }

    [Fact]
    public void Save_MultipleUsers_OrdersByLastUsedDescending()
    {
        var store = new CredentialsStore(FilePath);

        store.Save("first", "one");
        Thread.Sleep(25);
        store.Save("second", "two");
        Thread.Sleep(25);
        store.Save("first", "one-updated");

        var loaded = store.Load();

        Assert.Equal(2, loaded.Count);
        Assert.Equal("first", loaded[0].Login);
        Assert.Equal("one-updated", loaded[0].Password);
        Assert.Equal("second", loaded[1].Login);
    }

    [Fact]
    public void Save_DoesNotExceedMaxCredentials()
    {
        var store = new CredentialsStore(FilePath);

        for (var i = 0; i < CredentialsStore.MaxCredentials + 5; i++)
            store.Save($"user{i}", $"password{i}");

        Assert.Equal(CredentialsStore.MaxCredentials, store.Load().Count);
    }

    [Fact]
    public void Delete_RemovesOnlySelectedLogin()
    {
        var store = new CredentialsStore(FilePath);
        store.Save("student", "one");
        store.Save("teacher", "two");

        store.Delete("STUDENT");

        var saved = Assert.Single(store.Load());
        Assert.Equal("teacher", saved.Login);
        Assert.Equal("two", saved.Password);
    }

    [Fact]
    public void Clear_RemovesFile_AndIsIdempotent()
    {
        var store = new CredentialsStore(FilePath);
        store.Save("teacher", "secret");

        store.Clear();
        store.Clear();

        Assert.False(File.Exists(FilePath));
        Assert.Empty(store.Load());
    }

    [Fact]
    public void Load_WithCorruptedJson_ReturnsEmpty()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(FilePath, "{ not valid json");
        var store = new CredentialsStore(FilePath);

        Assert.Empty(store.Load());
    }

    [Fact]
    public void Save_WritesPasswordNotInPlainText()
    {
        var store = new CredentialsStore(FilePath);

        store.Save("teacher", "SuperSecret123");

        var json = File.ReadAllText(FilePath);
        Assert.DoesNotContain("SuperSecret123", json);
        Assert.Contains("protectedPassword", json);
        Assert.True(
            json.Contains("dpapi:", StringComparison.OrdinalIgnoreCase) ||
            json.Contains("\"protectedPassword\": \"b64:", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ClearSession_DoesNotDeleteSavedCredentials()
    {
        var sessionPath = Path.Combine(_directory, "session.json");
        var storage = new TokenStorage(sessionPath);
        storage.Save(new StoredSession
        {
            RefreshToken = "refresh-token",
            Role = "Teacher",
            Login = "teacher"
        });

        var credentials = new CredentialsStore(FilePath);
        credentials.Save("teacher", "secret");

        // Имитация выхода или истечения refresh-сессии.
        storage.Clear();

        Assert.False(File.Exists(sessionPath));
        var saved = Assert.Single(credentials.Load());
        Assert.Equal("teacher", saved.Login);
        Assert.Equal("secret", saved.Password);
    }

    [Fact]
    public void Constructor_DefaultPath_IsInEduCoreLocalAppData()
    {
        var store = new CredentialsStore();

        var expected = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EduCore",
            "credentials.json");
        Assert.Equal(expected, store.FilePath);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }
}
