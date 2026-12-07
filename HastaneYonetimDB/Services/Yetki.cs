using System.Security.Claims;
using HastaneYonetimDB.Data;
using HastaneYonetimDB.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace HastaneYonetimDB.Services;

public enum Islem { Okuma, Ekleme, Guncelleme, Silme }

// KULLANICI_YETKI.TabloAdi değerleri: veritabanındaki tablo adları.
public static class Tablolar
{
    public const string Hasta = "HASTA", Doktor = "DOKTOR", Randevu = "RANDEVU", Muayene = "MUAYENE",
        Recete = "RECETE", LabTalebi = "LAB_TALEBI", Yatis = "YATIS", Ameliyat = "AMELIYAT",
        Fatura = "FATURA", Personel = "PERSONEL", Bolum = "BOLUM", Ilac = "ILAC", Tani = "TANI";

    // Yetki ekranında gösterilen sıra ve Türkçe adlar
    public static readonly (string Tablo, string Ad)[] Hepsi =
    {
        (Hasta, "Hastalar"), (Randevu, "Randevular"), (Doktor, "Doktorlar"), (Muayene, "Muayeneler"),
        (Recete, "Reçeteler"), (LabTalebi, "Laboratuvar"), (Yatis, "Yatış ve Odalar"), (Ameliyat, "Ameliyatlar"),
        (Fatura, "Faturalar"), (Personel, "Personel"), (Bolum, "Bölümler"), (Ilac, "İlaçlar"), (Tani, "Tanılar"),
    };

    // Yeni kullanıcı açılınca rolüne göre önerilen başlangıç yetkileri (admin sonra değiştirebilir)
    // Harfler: O = okuma, E = ekleme, G = güncelleme, S = silme
    public static Dictionary<string, string> Sablon(string rolAdi) => rolAdi switch
    {
        "Doktor" => new() { [Hasta] = "O", [Randevu] = "OG", [Doktor] = "O", [Muayene] = "OEG", [Recete] = "OEG",
                            [LabTalebi] = "OE", [Yatis] = "OEG", [Ameliyat] = "O", [Ilac] = "O", [Tani] = "O" },
        "Sekreter" => new() { [Hasta] = "OEG", [Randevu] = "OEGS", [Doktor] = "O", [Bolum] = "O" },
        "Personel" => new() { [Hasta] = "O", [Randevu] = "O", [Doktor] = "O", [LabTalebi] = "OG", [Yatis] = "OG",
                              [Ameliyat] = "O", [Ilac] = "O" },
        _ => new(),
    };
}

// Giriş yapan kullanıcının yetkileri. Yönetici her şeyi yapabilir;
// diğerleri için KULLANICI_YETKI tablosuna bakılır (istek başına bir kez okunur).
public class YetkiServisi
{
    private readonly ClaimsPrincipal _kullanici;
    private readonly Lazy<Dictionary<string, KullaniciYetki>> _yetkiler;

    public YetkiServisi(IHttpContextAccessor erisim, HastaneDbContext db)
    {
        _kullanici = erisim.HttpContext?.User ?? new ClaimsPrincipal();
        _yetkiler = new(() =>
        {
            int.TryParse(_kullanici.FindFirstValue("KullaniciID"), out var id);
            return db.KullaniciYetkileri.Where(y => y.KullaniciID == id).ToList()
                .ToDictionary(y => y.TabloAdi, StringComparer.OrdinalIgnoreCase);
        });
    }

    public bool Yonetici => _kullanici.IsInRole(Roller.Yonetici);

    public bool Var(string tablo, Islem islem = Islem.Okuma)
    {
        if (Yonetici) return true;
        if (!_yetkiler.Value.TryGetValue(tablo, out var y)) return false;
        return islem switch
        {
            Islem.Okuma => y.Okuma,
            Islem.Ekleme => y.Ekleme,
            Islem.Guncelleme => y.Guncelleme,
            Islem.Silme => y.Silme,
            _ => false,
        };
    }
}

// Controller'a veya action'a konur: [Yetki(Tablolar.Hasta, Islem.Ekleme)]
// Yetkisi olmayan kullanıcı "Yetkiniz yok" sayfasına yönlenir.
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public class YetkiAttribute(string tablo, Islem islem = Islem.Okuma) : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (context.HttpContext.User.Identity?.IsAuthenticated != true) return; // giriş kontrolünü genel kural yapar
        var yetki = context.HttpContext.RequestServices.GetRequiredService<YetkiServisi>();
        if (!yetki.Var(tablo, islem))
            context.Result = new RedirectToActionResult("YetkiYok", "Account", new { tablo, islem = islem.ToString() });
    }
}
