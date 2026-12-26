using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using ark_app.Models;

namespace ark_app.Services;

/// <summary>
/// Контракт локального хранилища сохранённых учётных данных для автозаполнения.
/// Намеренно отделён от refresh-сессии: очистка сессии при выходе или истечении
/// токена не должна удалять сохранённые логины и пароли.
/// </summary>
public interface ICredentialsStore
{
    /// <summary>Возвращает записи, начиная с самой свежей по дате входа.</summary>
    IReadOnlyList<SavedCredential> Load();

    /// <summary>Добавляет запись или обновляет пароль и дату для уже сохранённого логина.</summary>
    void Save(string login, string password);

    /// <summary>Удаляет запись по логину (без учёта регистра).</summary>
    void Delete(string login);

    /// <summary>Полностью очищает список сохранённых учётных данных.</summary>
    void Clear();
}

/// <summary>
/// Хранилище сохранённых учётных данных в профиле пользователя
/// (%LOCALAPPDATA%\EduCore\credentials.json). Файл лежит рядом с session.json,
/// но очищается только по явному запросу пользователя.
/// </summary>
public sealed class CredentialsStore : ICredentialsStore
{
    /// <summary>Разумный лимит, чтобы файл и список не разрастались бесконечно.</summary>
    public const int MaxCredentials = 20;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly object _sync = new();

    public string FilePath { get; }

    public CredentialsStore(string? filePath = null)
    {
        FilePath = filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EduCore",
            "credentials.json");
    }

    public IReadOnlyList<SavedCredential> Load()
    {
        lock (_sync)
        {
            return ReadRecords()
                .Select(r => new SavedCredential
                {
                    Login = r.Login,
                    Password = PasswordProtector.Unprotect(r.ProtectedPassword) ?? string.Empty,
                    LastUsedAt = r.LastUsedAt
                })
                .Where(c => !string.IsNullOrWhiteSpace(c.Login))
                .OrderByDescending(c => c.LastUsedAt)
                .ToList();
        }
    }

    public void Save(string login, string password)
    {
        var normalizedLogin = (login ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(normalizedLogin))
            return;

        lock (_sync)
        {
            var records = ReadRecords();
            var now = DateTime.UtcNow;
            var existing = records.FindIndex(r =>
                string.Equals(r.Login, normalizedLogin, StringComparison.OrdinalIgnoreCase));

            if (existing >= 0)
            {
                records[existing].Login = normalizedLogin;
                records[existing].ProtectedPassword = PasswordProtector.Protect(password ?? string.Empty);
                records[existing].LastUsedAt = now;
            }
            else
            {
                records.Add(new CredentialRecord
                {
                    Login = normalizedLogin,
                    ProtectedPassword = PasswordProtector.Protect(password ?? string.Empty),
                    LastUsedAt = now
                });
            }

            var trimmed = records
                .OrderByDescending(r => r.LastUsedAt)
                .Take(MaxCredentials)
                .ToList();

            WriteRecords(trimmed);
        }
    }

    public void Delete(string login)
    {
        var normalizedLogin = (login ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(normalizedLogin))
            return;

        lock (_sync)
        {
            var records = ReadRecords();
            var removed = records.RemoveAll(r =>
                string.Equals(r.Login, normalizedLogin, StringComparison.OrdinalIgnoreCase));

            if (removed > 0)
                WriteRecords(records);
        }
    }

    public void Clear()
    {
        lock (_sync)
        {
            try
            {
                if (File.Exists(FilePath))
                    File.Delete(FilePath);
            }
            catch
            {
                // Файл может быть занят — приложение продолжает работать.
            }
        }
    }

    private List<CredentialRecord> ReadRecords()
    {
        try
        {
            if (!File.Exists(FilePath)) return new List<CredentialRecord>();
            var json = File.ReadAllText(FilePath);
            var records = JsonSerializer.Deserialize<List<CredentialRecord>>(json, JsonOptions);
            return records ?? new List<CredentialRecord>();
        }
        catch
        {
            // Повреждённый файл не должен мешать входу в приложение.
            return new List<CredentialRecord>();
        }
    }

    private void WriteRecords(List<CredentialRecord> records)
    {
        try
        {
            var directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            File.WriteAllText(FilePath, JsonSerializer.Serialize(records, JsonOptions));
        }
        catch
        {
            // Нет доступа к диску или файл занят — вход всё равно должен пройти.
        }
    }

    /// <summary>Формат строки credentials.json.</summary>
    private sealed class CredentialRecord
    {
        public string Login { get; set; } = string.Empty;
        public string ProtectedPassword { get; set; } = string.Empty;
        public DateTime LastUsedAt { get; set; }
    }
}

/// <summary>
/// Защита пароля на диске. На Windows используется DPAPI (CryptProtectData):
/// зашифрованное значение привязано к учётной записи Windows и расшифровывается
/// без хранения отдельного ключа. На других ОС и при недоступности DPAPI
/// применяется обратимая обфускация с явной пометкой формата — это защищает
/// только от чтения файла глазами, а не от целевой атаки.
/// </summary>
internal static class PasswordProtector
{
    private const string DpapiPrefix = "dpapi:";
    private const string ObfuscatedPrefix = "b64:";
    private const int CryptProtectUiForbidden = 0x1;
    private const string Description = "EduCore credentials";

    // Дополнительная энтропия ограничивает область действия DPAPI-блобом EduCore.
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("EduCore.Credentials.v1");

    // Ключ обратимой обфускации для платформ без DPAPI.
    private static readonly byte[] ObfuscationKey =
        Encoding.UTF8.GetBytes("EduCore.LocalCredentials.Obfuscation.v1");

    public static string Protect(string password)
    {
        var plain = Encoding.UTF8.GetBytes(password ?? string.Empty);

        if (OperatingSystem.IsWindows())
        {
            try
            {
                var encrypted = DpapiProtect(plain);
                if (encrypted is not null)
                    return DpapiPrefix + Convert.ToBase64String(encrypted);
            }
            catch
            {
                // Если DPAPI недоступен — уходим в обфусцированный fallback.
            }
        }

        return ObfuscatedPrefix + Convert.ToBase64String(Xor(plain));
    }

    public static string? Unprotect(string? stored)
    {
        if (string.IsNullOrEmpty(stored))
            return string.Empty;

        if (stored.StartsWith(DpapiPrefix, StringComparison.Ordinal))
        {
            if (!OperatingSystem.IsWindows())
                return null;

            try
            {
                var bytes = Convert.FromBase64String(stored[DpapiPrefix.Length..]);
                var plain = DpapiUnprotect(bytes);
                return plain is null ? null : Encoding.UTF8.GetString(plain);
            }
            catch
            {
                return null;
            }
        }

        if (stored.StartsWith(ObfuscatedPrefix, StringComparison.Ordinal))
        {
            try
            {
                var bytes = Convert.FromBase64String(stored[ObfuscatedPrefix.Length..]);
                return Encoding.UTF8.GetString(Xor(bytes));
            }
            catch
            {
                return null;
            }
        }

        return null;
    }

    private static byte[] Xor(byte[] data)
    {
        var result = new byte[data.Length];
        for (var i = 0; i < data.Length; i++)
            result[i] = (byte)(data[i] ^ ObfuscationKey[i % ObfuscationKey.Length]);
        return result;
    }

    private static byte[]? DpapiProtect(byte[] plain) =>
        RunDpapi(plain, protect: true);

    private static byte[]? DpapiUnprotect(byte[] cipher) =>
        RunDpapi(cipher, protect: false);

    private static byte[]? RunDpapi(byte[] input, bool protect)
    {
        var inputPtr = IntPtr.Zero;
        var entropyPtr = IntPtr.Zero;
        var output = new DataBlob();
        try
        {
            inputPtr = Marshal.AllocHGlobal(input.Length);
            Marshal.Copy(input, 0, inputPtr, input.Length);
            entropyPtr = Marshal.AllocHGlobal(Entropy.Length);
            Marshal.Copy(Entropy, 0, entropyPtr, Entropy.Length);

            var inputBlob = new DataBlob { cbData = input.Length, pbData = inputPtr };
            var entropyBlob = new DataBlob { cbData = Entropy.Length, pbData = entropyPtr };

            var ok = protect
                ? CryptProtectData(ref inputBlob, Description, ref entropyBlob,
                    IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out output)
                : CryptUnprotectData(ref inputBlob, IntPtr.Zero, ref entropyBlob,
                    IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out output);

            if (!ok || output.pbData == IntPtr.Zero || output.cbData <= 0)
                return null;

            var result = new byte[output.cbData];
            Marshal.Copy(output.pbData, result, 0, output.cbData);
            return result;
        }
        finally
        {
            if (output.pbData != IntPtr.Zero)
                LocalFree(output.pbData);
            if (inputPtr != IntPtr.Zero)
                Marshal.FreeHGlobal(inputPtr);
            if (entropyPtr != IntPtr.Zero)
                Marshal.FreeHGlobal(entropyPtr);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(
        ref DataBlob pDataIn,
        string? szDataDescr,
        ref DataBlob pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DataBlob pDataOut);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptUnprotectData(
        ref DataBlob pDataIn,
        IntPtr ppszDataDescr,
        ref DataBlob pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DataBlob pDataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);
}
