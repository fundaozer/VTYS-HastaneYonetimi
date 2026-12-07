using System.Security.Cryptography;

namespace HastaneYonetimDB.Services;

// Şifreler veritabanına açık yazılmaz. PBKDF2 (SHA-256, 100.000 tur) ile
// rastgele tuz (salt) kullanılarak özetlenir. Saklanan biçim:
//   PBKDF2$100000$<tuz base64>$<özet base64>
// Aynı şifre iki kullanıcıda farklı özet üretir; özetten şifre geri çıkarılamaz.
public static class Sifre
{
    private const int Tur = 100_000;
    private const int TuzUzunluk = 16;
    private const int OzetUzunluk = 32;

    public static string Ozetle(string sifre)
    {
        var tuz = RandomNumberGenerator.GetBytes(TuzUzunluk);
        var ozet = Rfc2898DeriveBytes.Pbkdf2(sifre, tuz, Tur, HashAlgorithmName.SHA256, OzetUzunluk);
        return $"PBKDF2${Tur}${Convert.ToBase64String(tuz)}${Convert.ToBase64String(ozet)}";
    }

    public static bool Dogrula(string sifre, string saklanan)
    {
        var p = saklanan.Split('$');
        if (p.Length != 4 || p[0] != "PBKDF2" || !int.TryParse(p[1], out var tur)) return false;
        try
        {
            var tuz = Convert.FromBase64String(p[2]);
            var beklenen = Convert.FromBase64String(p[3]);
            var ozet = Rfc2898DeriveBytes.Pbkdf2(sifre, tuz, tur, HashAlgorithmName.SHA256, beklenen.Length);
            // Sabit süreli karşılaştırma: zamanlama saldırısını önler
            return CryptographicOperations.FixedTimeEquals(ozet, beklenen);
        }
        catch (FormatException) { return false; }
    }

    // Şifre kuralı: en az 8 karakter, en az bir harf ve bir rakam
    public static string? KuralHatasi(string? sifre)
    {
        if (string.IsNullOrEmpty(sifre) || sifre.Length < 8) return "Şifre en az 8 karakter olmalı";
        if (!sifre.Any(char.IsLetter) || !sifre.Any(char.IsDigit)) return "Şifre en az bir harf ve bir rakam içermeli";
        return null;
    }
}
