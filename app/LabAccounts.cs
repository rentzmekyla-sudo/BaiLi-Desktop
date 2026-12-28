using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace CodexDragonPet;

internal record LabAccount(string Url, string Key, bool Responses, bool Selected);

internal class LabAccounts(string file)
{
    public LabAccount[] Load()
    {
        if (!File.Exists(file)) return [];
        var bytes = ProtectedData.Unprotect(File.ReadAllBytes(file), null, DataProtectionScope.CurrentUser);
        try { return JsonSerializer.Deserialize<LabAccount[]>(bytes) ?? []; }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public void Save(LabAccount[] accounts)
    {
        if (accounts.Length == 0) { File.Delete(file); return; }
        var bytes = JsonSerializer.SerializeToUtf8Bytes(accounts);
        try
        {
            var encrypted = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file + ".tmp", encrypted);
            File.Move(file + ".tmp", file, true);
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
}
