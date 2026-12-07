using System.Globalization;
using HastaneYonetimDB.Data;
using HastaneYonetimDB.Models;
using HastaneYonetimDB.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HastaneYonetimDB.Controllers;

// Dışa aktarma: tablolar CSV (Excel) olarak indirilir.
// İçe aktarma: HASTA, ILAC, TANI tablolarına CSV'den toplu kayıt. Hatalı satırlar atlanır, nedeni gösterilir.
[Authorize(Roles = Roller.Yonetici)]
public class AktarimController(HastaneDbContext db) : Controller
{
    // Dışa aktarılabilen tablolar (KULLANICI şifre özetleri içerdiği için listede yok)
    public static readonly (string Tablo, string Ad)[] DisaTablolar =
    {
        ("HASTA", "Hastalar"), ("RANDEVU", "Randevular"), ("MUAYENE", "Muayeneler"), ("MUAYENE_TANI", "Muayene tanıları"),
        ("RECETE", "Reçeteler"), ("RECETE_DETAY", "Reçete ilaçları"), ("LAB_TALEBI", "Tahlil talepleri"), ("LAB_SONUCU", "Tahlil sonuçları"),
        ("YATIS", "Yatışlar"), ("AMELIYAT", "Ameliyatlar"), ("AMELIYAT_DOKTOR", "Ameliyat ekipleri"), ("FATURA", "Faturalar"),
        ("FATURA_DETAY", "Fatura kalemleri"), ("ODEME", "Ödemeler"), ("PERSONEL", "Personel"), ("DOKTOR", "Doktorlar"),
        ("BOLUM", "Bölümler"), ("ODA", "Odalar"), ("ILAC", "İlaçlar"), ("TANI", "Tanılar"), ("LAB_TESTI", "Lab testleri"),
        ("SILINMIS_RANDEVU_KAYITLARI", "Silinmiş randevu kayıtları"),
    };

    public static readonly Dictionary<string, (string Ad, string[] Sutunlar, string[] Ornek)> IceTablolar = new()
    {
        ["HASTA"] = ("Hastalar", ["TCNo", "Ad", "Soyad", "DogumTarihi", "Cinsiyet", "Telefon", "Eposta", "Adres", "KanGrubu", "AcilDurumTelefon", "SosyalGuvence"],
                     ["12345678901", "Ayşe", "Örnek", "15.04.1990", "K", "05001112233", "ayse@ornek.com", "Düzce", "A+", "05004445566", "SGK"]),
        ["ILAC"] = ("İlaçlar", ["IlacAdi", "EtkenMadde", "Form", "KullanimAmaci", "YanEtkiler", "ReceteTuru"],
                    ["Örnek İlaç 500 mg", "Parasetamol", "Tablet", "Ağrı kesici", "Mide bulantısı", "Normal"]),
        ["TANI"] = ("Tanılar", ["TaniKodu", "TaniAdi", "Aciklama"], ["T999", "Örnek tanı", "Açıklama"]),
    };

    public IActionResult Index() => View();

    // GET /Aktarim/Disa?tablo=HASTA → CSV
    public IActionResult Disa(string tablo)
    {
        if (!DisaTablolar.Any(t => t.Tablo == tablo)) return NotFound(); // yalnız listedeki tablo adları (SQL enjeksiyonuna kapalı)
        var baglanti = db.Database.GetDbConnection();
        db.Database.OpenConnection();
        try
        {
            using var komut = baglanti.CreateCommand();
            komut.CommandText = $"SELECT * FROM [{tablo}]";
            using var okuyucu = komut.ExecuteReader();
            var sutunlar = Enumerable.Range(0, okuyucu.FieldCount).Select(okuyucu.GetName).ToArray();
            var satirlar = new List<object?[]>();
            while (okuyucu.Read())
            {
                var s = new object?[okuyucu.FieldCount];
                okuyucu.GetValues(s!);
                satirlar.Add(s);
            }
            return File(Csv.Olustur(sutunlar, satirlar), "text/csv; charset=utf-8", $"{tablo}_{DateTime.Now:yyyyMMdd_HHmm}.csv");
        }
        finally { db.Database.CloseConnection(); }
    }

    // GET /Aktarim/Sablon?tablo=HASTA → başlık + örnek satırlı boş şablon
    public IActionResult Sablon(string tablo)
    {
        if (!IceTablolar.TryGetValue(tablo, out var t)) return NotFound();
        return File(Csv.Olustur(t.Sutunlar, [t.Ornek]), "text/csv; charset=utf-8", $"{tablo}_sablon.csv");
    }

    public record Sonuc(int Satir, bool Basarili, string Mesaj);

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(5_000_000)]
    public async Task<IActionResult> Ice(string tablo, IFormFile? dosya)
    {
        if (!IceTablolar.TryGetValue(tablo, out var tanim)) return NotFound();
        if (dosya == null || dosya.Length == 0) { TempData["Hata"] = "CSV dosyası seçin."; return RedirectToAction(nameof(Index)); }

        string metin;
        using (var r = new StreamReader(dosya.OpenReadStream(), System.Text.Encoding.UTF8, true)) metin = await r.ReadToEndAsync();
        var satirlar = Csv.Oku(metin);
        if (satirlar.Count < 2) { TempData["Hata"] = "Dosyada başlık satırı ve en az bir kayıt olmalı."; return RedirectToAction(nameof(Index)); }

        var baslik = satirlar[0].Select(b => b.Trim()).ToArray();
        var eksik = tanim.Sutunlar.Take(tablo == "TANI" ? 2 : tablo == "ILAC" ? 1 : 5).Where(s => !baslik.Contains(s, StringComparer.OrdinalIgnoreCase)).ToList();
        if (eksik.Count > 0) { TempData["Hata"] = "Zorunlu sütunlar eksik: " + string.Join(", ", eksik) + ". Şablonu indirip kullanın."; return RedirectToAction(nameof(Index)); }

        var sonuclar = new List<Sonuc>();
        for (int i = 1; i < satirlar.Count; i++)
        {
            var alan = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            for (int j = 0; j < baslik.Length; j++)
                alan[baslik[j]] = j < satirlar[i].Length && satirlar[i][j] != "" ? satirlar[i][j] : null;
            try
            {
                var mesaj = tablo switch { "HASTA" => HastaEkle(alan), "ILAC" => IlacEkle(alan), _ => TaniEkle(alan) };
                if (mesaj == null) { db.SaveChanges(); sonuclar.Add(new(i + 1, true, "Eklendi")); }
                else sonuclar.Add(new(i + 1, false, mesaj));
            }
            catch (DbUpdateException ex)
            {
                db.ChangeTracker.Clear();
                sonuclar.Add(new(i + 1, false, "Veritabanı reddetti: " + (ex.InnerException?.Message ?? ex.Message)));
            }
        }
        ViewBag.Tablo = tanim.Ad;
        return View("Sonuc", sonuclar);
    }

    private static readonly string[] KanGruplari = { "A+", "A-", "B+", "B-", "AB+", "AB-", "0+", "0-" };

    private string? HastaEkle(Dictionary<string, string?> a)
    {
        var tc = a.GetValueOrDefault("TCNo");
        if (tc == null || tc.Length != 11 || !tc.All(char.IsDigit)) return "TC 11 rakam olmalı";
        if (db.Hastalar.Any(h => h.TCNo == tc)) return "Bu TC ile kayıtlı hasta var (atlandı)";
        if (string.IsNullOrWhiteSpace(a.GetValueOrDefault("Ad")) || string.IsNullOrWhiteSpace(a.GetValueOrDefault("Soyad"))) return "Ad ve soyad zorunlu";
        if (!DateOnly.TryParseExact(a.GetValueOrDefault("DogumTarihi"), ["dd.MM.yyyy", "d.M.yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var dogum))
            return "Doğum tarihi gg.aa.yyyy biçiminde olmalı";
        var cinsiyet = a.GetValueOrDefault("Cinsiyet")?.ToUpperInvariant();
        if (cinsiyet is not ("E" or "K")) return "Cinsiyet E veya K olmalı";
        var kan = a.GetValueOrDefault("KanGrubu")?.Replace("O", "0");
        if (kan != null && !KanGruplari.Contains(kan)) return "Kan grubu geçersiz";
        db.Hastalar.Add(new Hasta
        {
            TCNo = tc, Ad = a["Ad"]!, Soyad = a["Soyad"]!, DogumTarihi = dogum, Cinsiyet = cinsiyet,
            Telefon = a.GetValueOrDefault("Telefon"), Eposta = a.GetValueOrDefault("Eposta"), Adres = a.GetValueOrDefault("Adres"),
            KanGrubu = kan, AcilDurumTelefon = a.GetValueOrDefault("AcilDurumTelefon"), SosyalGuvence = a.GetValueOrDefault("SosyalGuvence"),
            KayitTarihi = DateTime.Now, AktifMi = true,
        });
        return null;
    }

    private string? IlacEkle(Dictionary<string, string?> a)
    {
        var ad = a.GetValueOrDefault("IlacAdi");
        if (string.IsNullOrWhiteSpace(ad)) return "İlaç adı zorunlu";
        if (db.Ilaclar.Any(i => i.IlacAdi == ad)) return "Bu ilaç zaten kayıtlı (atlandı)";
        db.Ilaclar.Add(new Ilac
        {
            IlacAdi = ad, EtkenMadde = a.GetValueOrDefault("EtkenMadde"), Form = a.GetValueOrDefault("Form"),
            KullanimAmaci = a.GetValueOrDefault("KullanimAmaci"), YanEtkiler = a.GetValueOrDefault("YanEtkiler"),
            ReceteTuru = a.GetValueOrDefault("ReceteTuru"), AktifMi = true,
        });
        return null;
    }

    private string? TaniEkle(Dictionary<string, string?> a)
    {
        var kod = a.GetValueOrDefault("TaniKodu");
        if (string.IsNullOrWhiteSpace(kod) || string.IsNullOrWhiteSpace(a.GetValueOrDefault("TaniAdi"))) return "Tanı kodu ve adı zorunlu";
        if (db.Tanilar.Any(t => t.TaniKodu == kod)) return "Bu tanı kodu kayıtlı (atlandı)";
        db.Tanilar.Add(new Tani { TaniKodu = kod, TaniAdi = a["TaniAdi"]!, Aciklama = a.GetValueOrDefault("Aciklama") });
        return null;
    }
}
