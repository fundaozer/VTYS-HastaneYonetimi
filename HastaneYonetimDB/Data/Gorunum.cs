namespace HastaneYonetimDB.Data;

// Durum yazılarını Türkçeleştirip renkli rozet (badge) sınıfı verir
public static class Gorunum
{
    public static (string Yazi, string Renk) Durum(string durum) => durum switch
    {
        "Planlandi" => ("Planlandı", "primary"),
        "Tamamlandi" => ("Tamamlandı", "success"),
        "Iptal" or "Iptal Edildi" => ("İptal", "secondary"),
        "Gelmedi" => ("Gelmedi", "danger"),
        "Bekliyor" => ("Bekliyor", "warning"),
        "Devam Ediyor" or "DevamEdiyor" => ("Devam ediyor", "info"),
        "Beklemede" => ("Beklemede", "warning"),
        "Alindi" => ("Numune alındı", "info"),
        "Sonuclandi" => ("Sonuçlandı", "success"),
        "Musait" => ("Müsait", "success"),
        "Dolu" => ("Dolu", "danger"),
        "Bakimda" => ("Bakımda", "secondary"),
        "Odendi" => ("Ödendi", "success"),
        "KismiOdendi" => ("Kısmi ödendi", "info"),
        _ => (durum, "light"),
    };

    public static string OdaTuru(string t) => t switch
    {
        "Ozel" => "Özel", "YogunBakim" => "Yoğun Bakım", _ => t,
    };

    public static string Para(decimal tutar) => tutar.ToString("N2", new System.Globalization.CultureInfo("tr-TR")) + " ₺";
}
