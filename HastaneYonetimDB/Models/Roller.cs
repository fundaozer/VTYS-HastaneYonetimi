namespace HastaneYonetimDB.Models;

// Sistemdeki 3 kullanıcı rolü. Sistem hastane içi kullanılır, hasta girişi yoktur
// (randevuyu danışma personeli kaydeder). Claim'de bu sabit isimler saklanır,
// [Authorize(Roles = Roller.Yonetici)] gibi yerlerde de bunlar kullanılır.
public static class Roller
{
    public const string Yonetici = "Yonetici";
    public const string Doktor = "Doktor";
    public const string Personel = "Personel";

    public static readonly string[] Hepsi = { Yonetici, Doktor, Personel };

    // Ekranda gösterilecek Türkçe ad
    public static string Ad(string? rol) => rol switch
    {
        Yonetici => "Yönetici",
        Doktor => "Doktor",
        Personel => "Personel",
        _ => "-"
    };
}
