using System.Security.Claims;
using HastaneYonetimDB.Data;
using HastaneYonetimDB.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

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
    // Sekreter: bölüm sekreteri. Hasta kabul, kendi bölümünün randevuları ve fatura işleri.
    //   Reçete ve ameliyat tıbbi kayıt olduğu için yalnız okur (hastaya bilgi verir, değiştiremez).
    // Personel (hemşire, teknik personel): tahlil numunesi/sonucu ve yatan hasta takibi; gerisini okur.
    public static Dictionary<string, string> Sablon(string rolAdi) => rolAdi switch
    {
        "Doktor" => new() { [Hasta] = "O", [Randevu] = "OG", [Doktor] = "O", [Muayene] = "OEG", [Recete] = "OEG",
                            [LabTalebi] = "OE", [Yatis] = "OEG", [Ameliyat] = "O", [Ilac] = "O", [Tani] = "O" },
        "Sekreter" => new() { [Hasta] = "OEG", [Randevu] = "OEGS", [Doktor] = "O", [Bolum] = "O", [Fatura] = "OEG",
                              [Yatis] = "O", [Recete] = "O", [Ameliyat] = "O" },
        "Personel" => new() { [Hasta] = "O", [Randevu] = "O", [Doktor] = "O", [Muayene] = "O", [Recete] = "O",
                              [LabTalebi] = "OG", [Yatis] = "OG", [Ameliyat] = "O", [Ilac] = "O", [Bolum] = "O" },
        _ => new(),
    };
}

// Giriş yapan kullanıcının yetkileri. Yönetici her şeyi yapabilir;
// diğerleri için KULLANICI_YETKI tablosuna bakılır (istek başına bir kez okunur).
public class YetkiServisi
{
    private readonly ClaimsPrincipal _kullanici;
    private readonly Lazy<Dictionary<string, KullaniciYetki>> _yetkiler;
    private readonly Lazy<Bolum?> _bolum;
    private readonly Lazy<HashSet<int>?> _bolumDoktorlari;
    private readonly Lazy<int?> _doktorId;

    public YetkiServisi(IHttpContextAccessor erisim, HastaneDbContext db)
    {
        _kullanici = erisim.HttpContext?.User ?? new ClaimsPrincipal();
        int.TryParse(_kullanici.FindFirstValue("KullaniciID"), out var id);
        _yetkiler = new(() => db.KullaniciYetkileri.Where(y => y.KullaniciID == id).ToList()
            .ToDictionary(y => y.TabloAdi, StringComparer.OrdinalIgnoreCase));

        // Kullanıcının bölümü: KULLANICI → PERSONEL.BolumID → BOLUM (şema değişmeden)
        _bolum = new(() => (from k in db.Kullanicilar
                            join p in db.Personeller on k.PersonelID equals p.PersonelID
                            join b in db.Bolumler on p.BolumID equals b.BolumID
                            where k.KullaniciID == id
                            select b).AsNoTracking().FirstOrDefault());

        // Doktor girişi: kullanıcının kendi DOKTOR kaydı (KULLANICI.PersonelID = DOKTOR.PersonelID)
        _doktorId = new(() => !Doktor ? null :
            (from k in db.Kullanicilar
             join d in db.Doktorlar on k.PersonelID equals d.PersonelID
             where k.KullaniciID == id
             select (int?)d.DoktorID).FirstOrDefault() ?? -1);

        // Sekreterin bölümündeki doktorlar: DOKTOR → PERSONEL.BolumID
        _bolumDoktorlari = new(() =>
        {
            if (DoktorID is int kendisi) return new HashSet<int> { kendisi };
            if (!Sekreter) return null;
            var bolumId = _bolum.Value?.BolumID ?? -1;
            return (from d in db.Doktorlar
                    join p in db.Personeller on d.PersonelID equals p.PersonelID
                    where p.BolumID == bolumId
                    select d.DoktorID).ToHashSet();
        });
    }

    public bool Yonetici => _kullanici.IsInRole(Roller.Yonetici);

    // Bölüm sekreteri: ROL = Sekreter olan kullanıcı, personel kaydındaki bölümün sekreteridir
    // ve yalnız o bölümün doktorlarının hastaları ve kayıtlarıyla çalışır.
    public bool Sekreter => _kullanici.FindFirstValue("RolAdi") == "Sekreter";
    public string? BolumAdi => _bolum.Value?.BolumAdi;
    // Sekreterin bölümü (personel kaydı yoksa -1: hiçbir şey görmez); diğer roller için null.
    public int? SekreterBolumID => Sekreter ? _bolum.Value?.BolumID ?? -1 : null;

    // Doktor girişi: yalnız kendi hastaları ve kayıtları gösterilir (kişisel görünüm).
    public bool Doktor => _kullanici.FindFirstValue("RolAdi") == "Doktor";
    // Doktor için kendi DOKTOR kaydının ID'si (kaydı yoksa -1: hiçbir şey görmez); diğer roller için null.
    public int? DoktorID => _doktorId.Value;

    // Kayıtlarına erişilen doktorlar: doktor için yalnız kendisi, sekreter için bölümündeki
    // doktorlar; yönetici ve diğer roller için null (süzgeç yok).
    public IReadOnlySet<int>? ErisilenDoktorlar => _bolumDoktorlari.Value;
    public bool DoktoraErisir(int doktorId) => _bolumDoktorlari.Value?.Contains(doktorId) ?? true;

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
