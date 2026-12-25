using HastaneYonetimDB.Data;
using HastaneYonetimDB.Models;
using HastaneYonetimDB.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HastaneYonetimDB.Controllers;

// Fatura: hastanın faturalanmamış hizmetleri (muayene, tahlil, yatış, ameliyat) seçilir,
// FATURA + FATURA_DETAY yazılır. Ödemeler ODEME tablosuna, durum ödenen tutara göre güncellenir.
[Yetki(Tablolar.Fatura)]
public class FaturalarController(HastaneDbContext db, HastaneVeri veri) : Controller
{
    // SGK'lı hastanın masrafını SGK karşılar; SGK'sı olmayan hasta tamamını öder.
    // Oran fatura ekranında hizmete göre düşürülebilir (ör. hastadan katılım payı alınacaksa).
    public const int SgkVarsayilanOrani = 100;

    public static readonly (string Deger, string Ad)[] OdemeYontemleri =
        { ("Nakit", "Nakit"), ("KrediKarti", "Kredi kartı"), ("BankaKarti", "Banka kartı"), ("Havale", "Havale") };

    // Faturaya eklenebilecek bir hizmet. Kod: M:5 (muayene), L:3 (lab talebi), Y:2 (yatış), A:1 (ameliyat)
    public record Kalem(string Kod, string Tur, string Aciklama, DateTime Tarih, int Adet, decimal? BirimFiyat, bool Secilebilir = true, string? Not = null);

    public IActionResult Index(string? durum)
    {
        ViewBag.Durum = durum;
        ViewBag.Odenen = db.Odemeler.GroupBy(o => o.FaturaID).Select(g => new { g.Key, T = g.Sum(o => o.Tutar) })
            .ToDictionary(x => x.Key, x => x.T);
        return View();
    }

    // Bölüm sekreteri yalnız kendi bölümünün hastalarının faturalarıyla çalışır
    private IActionResult FaturaSizinDegil()
    {
        TempData["Hata"] = "Bu fatura bölümünüzün bir hastasına ait değil.";
        return RedirectToAction(nameof(Index));
    }

    public IActionResult Detay(int id)
    {
        var f = db.Faturalar.AsNoTracking().FirstOrDefault(x => x.FaturaID == id);
        if (f == null) return NotFound();
        if (!veri.Kendisinin(f.HastaID)) return FaturaSizinDegil();
        ViewBag.Detaylar = db.FaturaDetaylari.AsNoTracking().Where(d => d.FaturaID == id).ToList();
        ViewBag.Odemeler = db.Odemeler.AsNoTracking().Where(o => o.FaturaID == id).OrderBy(o => o.OdemeTarihi).ToList();
        return View(f);
    }

    [HttpGet]
    [Yetki(Tablolar.Fatura, Islem.Ekleme)]
    public IActionResult Yeni(int? hastaId)
    {
        ViewBag.HastaId = hastaId;
        if (hastaId is { } h && veri.HastaBul(h) is { } hasta)
        {
            ViewBag.Hasta = hasta;
            ViewBag.Kalemler = Faturalanmamis(h);
            ViewBag.SgkOrani = hasta.SosyalGuvence == "SGK" ? SgkVarsayilanOrani : 0;
        }
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Yetki(Tablolar.Fatura, Islem.Ekleme)]
    public IActionResult Yeni(int hastaId, List<string> secili, decimal? muayeneUcreti, int sgkOrani)
    {
        var kalemler = Faturalanmamis(hastaId).Where(k => k.Secilebilir && secili.Contains(k.Kod)).ToList();
        string? hata = null;
        if (kalemler.Count == 0) hata = "En az bir hizmet seçin.";
        else if (kalemler.Any(k => k.BirimFiyat == null) && (muayeneUcreti is null or < 0)) hata = "Muayene ücretini girin.";
        else if (sgkOrani is < 0 or > 100) hata = "SGK oranı 0 ile 100 arasında olmalı.";
        // SGK'sı olmayan hasta (Özel Sigorta / Yok) masrafın tamamını kendisi öder
        if (hata == null && veri.HastaBul(hastaId)?.SosyalGuvence != "SGK") sgkOrani = 0;
        if (hata != null)
        {
            TempData["Hata"] = hata;
            return RedirectToAction(nameof(Yeni), new { hastaId });
        }

        decimal Fiyat(Kalem k) => k.BirimFiyat ?? muayeneUcreti!.Value;
        var toplam = kalemler.Sum(k => k.Adet * Fiyat(k));
        var sgk = Math.Round(toplam * sgkOrani / 100m, 2);

        using var islem = db.Database.BeginTransaction();
        var fatura = new Fatura
        {
            HastaID = hastaId, FaturaNo = SiradakiNo(), FaturaTarihi = DateOnly.FromDateTime(DateTime.Today),
            // Hasta payı yoksa (tamamı SGK) hastanın borcu da yoktur: fatura doğrudan Ödendi
            Durum = toplam - sgk == 0 ? "Odendi" : "Bekliyor",
            ToplamTutar = toplam, SgkPayi = sgk, HastaPayi = toplam - sgk, // CHECK: Toplam = SGK + Hasta
        };
        db.Faturalar.Add(fatura);
        db.SaveChanges();
        foreach (var k in kalemler)
        {
            var no = int.Parse(k.Kod[2..]);
            db.FaturaDetaylari.Add(new FaturaDetay
            {
                FaturaID = fatura.FaturaID, Adet = k.Adet, BirimFiyat = Fiyat(k), Aciklama = k.Aciklama,
                MuayeneID = k.Kod[0] == 'M' ? no : null, TalepID = k.Kod[0] == 'L' ? no : null,
                YatisID = k.Kod[0] == 'Y' ? no : null, AmeliyatID = k.Kod[0] == 'A' ? no : null,
            });
        }
        db.SaveChanges();
        islem.Commit();
        TempData["Mesaj"] = $"{fatura.FaturaNo} numaralı fatura kesildi.";
        return RedirectToAction(nameof(Detay), new { id = fatura.FaturaID });
    }

    // Ödeme al: hasta payından kalan kadar ödenebilir; durum Odendi / KismiOdendi olur
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Yetki(Tablolar.Fatura, Islem.Guncelleme)]
    public IActionResult OdemeEkle(int id, decimal tutar, string yontem)
    {
        var f = db.Faturalar.Find(id);
        if (f == null) return NotFound();
        if (!veri.Kendisinin(f.HastaID)) return FaturaSizinDegil();
        var odenen = db.Odemeler.Where(o => o.FaturaID == id).Sum(o => (decimal?)o.Tutar) ?? 0;
        var kalan = f.HastaPayi - odenen;
        if (f.Durum == "Iptal") TempData["Hata"] = "İptal edilmiş faturaya ödeme alınamaz.";
        else if (!OdemeYontemleri.Any(y => y.Deger == yontem)) TempData["Hata"] = "Ödeme yöntemi seçin.";
        else if (tutar <= 0) TempData["Hata"] = "Tutar sıfırdan büyük olmalı.";
        else if (tutar > kalan) TempData["Hata"] = $"Kalan hasta payı {Gorunum.Para(Math.Max(0, kalan))}; daha fazlası alınamaz.";
        else
        {
            db.Odemeler.Add(new Odeme { FaturaID = id, Tutar = tutar, OdemeYontemi = yontem, OdemeTarihi = DateTime.Now });
            f.Durum = odenen + tutar >= f.HastaPayi ? "Odendi" : "KismiOdendi";
            db.SaveChanges();
            TempData["Mesaj"] = $"{Gorunum.Para(tutar)} ödeme alındı.";
        }
        return RedirectToAction(nameof(Detay), new { id });
    }

    // İptal: ödemesi olmayan fatura iptal edilir; kalemleri yeniden faturalanabilir
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Yetki(Tablolar.Fatura, Islem.Silme)]
    public IActionResult Iptal(int id)
    {
        var f = db.Faturalar.Find(id);
        if (f == null) return NotFound();
        if (!veri.Kendisinin(f.HastaID)) return FaturaSizinDegil();
        if (db.Odemeler.Any(o => o.FaturaID == id)) TempData["Hata"] = "Ödemesi olan fatura iptal edilemez.";
        else { f.Durum = "Iptal"; db.SaveChanges(); TempData["Mesaj"] = $"{f.FaturaNo} iptal edildi."; }
        return RedirectToAction(nameof(Detay), new { id });
    }

    // Hastanın henüz (iptal edilmemiş) bir faturada yer almayan hizmetleri
    private List<Kalem> Faturalanmamis(int hastaId)
    {
        var faturali = (from d in db.FaturaDetaylari
                        join f in db.Faturalar on d.FaturaID equals f.FaturaID
                        where f.Durum != "Iptal"
                        select d).AsNoTracking().ToList();
        var mF = faturali.Where(d => d.MuayeneID != null).Select(d => d.MuayeneID!.Value).ToHashSet();
        var lF = faturali.Where(d => d.TalepID != null).Select(d => d.TalepID!.Value).ToHashSet();
        var yF = faturali.Where(d => d.YatisID != null).Select(d => d.YatisID!.Value).ToHashSet();
        var aF = faturali.Where(d => d.AmeliyatID != null).Select(d => d.AmeliyatID!.Value).ToHashSet();

        var liste = new List<Kalem>();
        var randevular = veri.Randevular.Where(r => r.HastaID == hastaId).Select(r => r.RandevuID).ToHashSet();
        var muayeneler = veri.Muayeneler.Where(m => randevular.Contains(m.RandevuID)).ToList();
        foreach (var m in muayeneler.Where(m => m.Durum == "Tamamlandi" && !mF.Contains(m.MuayeneID)))
        {
            var d = veri.MuayeneDoktoru(m.MuayeneID);
            liste.Add(new Kalem($"M:{m.MuayeneID}", "Muayene", $"Muayene · {(d == null ? "" : veri.BolumAdi(d.BolumID))}", m.MuayeneTarihi, 1, null));
        }
        var muayeneIdleri = muayeneler.Select(m => m.MuayeneID).ToHashSet();
        foreach (var t in veri.LabTalepleri.Where(t => muayeneIdleri.Contains(t.MuayeneID) && t.Durum != "Iptal" && !lF.Contains(t.TalepID)))
        {
            var test = veri.LabTestleri.FirstOrDefault(x => x.TestID == t.TestID);
            liste.Add(new Kalem($"L:{t.TalepID}", "Laboratuvar", test?.TestAdi ?? "Tahlil", t.TalepTarihi, 1, test?.Ucret ?? 0));
        }
        var yatislar = veri.Yatislar.Where(y => y.HastaID == hastaId).ToList();
        foreach (var y in yatislar.Where(y => !yF.Contains(y.YatisID)))
        {
            var oda = veri.Odalar.FirstOrDefault(o => o.OdaID == y.OdaID);
            var gun = Math.Max(1, (y.TaburcuTarihi ?? DateOnly.FromDateTime(DateTime.Today)).DayNumber - y.YatisTarihi.DayNumber);
            liste.Add(new Kalem($"Y:{y.YatisID}", "Yatış", $"Yatış · Oda {oda?.OdaNo} ({gun} gün)", y.YatisTarihi.ToDateTime(TimeOnly.MinValue),
                gun, oda?.GunlukUcret ?? 0, y.TaburcuTarihi != null, y.TaburcuTarihi == null ? "Hasta yatıyor; taburcu sonrası faturalanır" : null));
        }
        var yatisIdleri = yatislar.Select(y => y.YatisID).ToHashSet();
        foreach (var a in db.Ameliyatlar.AsNoTracking().Where(a => yatisIdleri.Contains(a.YatisID) && a.Durum != "Iptal").ToList().Where(a => !aF.Contains(a.AmeliyatID)))
        {
            liste.Add(new Kalem($"A:{a.AmeliyatID}", "Ameliyat", a.AmeliyatAdi, a.AmeliyatTarihi, 1, a.Ucret,
                a.Durum == "Tamamlandi", a.Durum == "Tamamlandi" ? null : "Ameliyat tamamlanmadı"));
        }
        return liste.OrderBy(k => k.Tarih).ToList();
    }

    // FTR + yıl + 3 haneli sıra (Meltem'in verisiyle aynı biçim: FTR2026012)
    private string SiradakiNo()
    {
        var onEk = "FTR" + DateTime.Today.Year;
        var son = db.Faturalar.Where(f => f.FaturaNo.StartsWith(onEk)).Select(f => f.FaturaNo).ToList()
            .Select(n => int.TryParse(n[onEk.Length..], out var s) ? s : 0).DefaultIfEmpty(0).Max();
        return onEk + (son + 1).ToString("000");
    }
}
