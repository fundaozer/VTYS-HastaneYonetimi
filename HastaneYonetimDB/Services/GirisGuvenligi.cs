using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Memory;

namespace HastaneYonetimDB.Services;

// Ödev madde 5 "güvenlik kontrolü":
// 1) Güvenlik sorusu: girişte basit bir toplama sorusu sorulur (otomatik denemeleri zorlaştırır).
//    Doğru cevap sayfaya şifrelenmiş olarak gömülür, kullanıcı göremez/değiştiremez.
// 2) Hesap kilitleme: aynı kullanıcı adıyla 5 hatalı denemede hesap 5 dakika kilitlenir.
public class GirisGuvenligi(IMemoryCache onbellek, IDataProtectionProvider koruma)
{
    public const int HakSayisi = 5;
    public static readonly TimeSpan KilitSuresi = TimeSpan.FromMinutes(5);
    private readonly IDataProtector _koruyucu = koruma.CreateProtector("GuvenlikSorusu");

    public (string Soru, string Anahtar) SoruOlustur()
    {
        int a = Random.Shared.Next(2, 10), b = Random.Shared.Next(2, 10);
        var anahtar = _koruyucu.Protect($"{a + b}|{DateTime.UtcNow.Ticks}");
        return ($"{a} + {b} = ?", anahtar);
    }

    public bool SoruDogruMu(string? anahtar, string? cevap)
    {
        if (string.IsNullOrEmpty(anahtar) || string.IsNullOrWhiteSpace(cevap)) return false;
        try
        {
            var p = _koruyucu.Unprotect(anahtar).Split('|');
            var olusma = new DateTime(long.Parse(p[1]), DateTimeKind.Utc);
            return DateTime.UtcNow - olusma < TimeSpan.FromMinutes(10) && p[0] == cevap.Trim();
        }
        catch { return false; }
    }

    private static string Anahtar(string kullaniciAdi) => "giris:" + kullaniciAdi.Trim().ToLowerInvariant();

    // Kilitliyse kalan süreyi döner
    public TimeSpan? KilitliMi(string kullaniciAdi) =>
        onbellek.TryGetValue(Anahtar(kullaniciAdi), out Deneme? d) && d!.KilitBitis is { } bitis && bitis > DateTime.UtcNow
            ? bitis - DateTime.UtcNow : null;

    // Hatalı denemeyi sayar, kalan hakkı döner (0 = kilitlendi)
    public int HataliDeneme(string kullaniciAdi)
    {
        var d = onbellek.GetOrCreate(Anahtar(kullaniciAdi), e => { e.SlidingExpiration = TimeSpan.FromMinutes(30); return new Deneme(); })!;
        d.Sayi++;
        if (d.Sayi >= HakSayisi)
        {
            d.KilitBitis = DateTime.UtcNow + KilitSuresi;
            d.Sayi = 0;
            return 0;
        }
        return HakSayisi - d.Sayi;
    }

    public void Basarili(string kullaniciAdi) => onbellek.Remove(Anahtar(kullaniciAdi));

    private class Deneme { public int Sayi; public DateTime? KilitBitis; }
}
