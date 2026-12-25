using HastaneYonetimDB.Data;
using HastaneYonetimDB.Models;
using HastaneYonetimDB.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HastaneYonetimDB.Controllers;

// AMELIYAT + AMELIYAT_DOKTOR (çoka-çok) + YATIS → HASTA
[Yetki(Tablolar.Ameliyat)]
public class AmeliyatlarController(HastaneDbContext db, HastaneVeri veri) : Controller
{
    public record Satir(Ameliyat A, Hasta? Hasta, string OdaNo, List<(Doktor? Doktor, string Gorev)> Ekip);

    public IActionResult Index(string? durum)
    {
        var sorgu = db.Ameliyatlar.AsNoTracking();
        // Doktor ekibinde olduğu, sekreter bölümünün doktorlarının olduğu ameliyatları görür (AMELIYAT_DOKTOR)
        if (veri.ErisilenAmeliyatlar is { } ameliyatlarim)
        {
            var idler = ameliyatlarim.ToList();
            sorgu = sorgu.Where(a => idler.Contains(a.AmeliyatID));
        }
        var sayilar = sorgu.GroupBy(a => a.Durum).Select(g => new { g.Key, Sayi = g.Count() }).ToDictionary(x => x.Key, x => x.Sayi);
        if (!string.IsNullOrEmpty(durum)) sorgu = sorgu.Where(a => a.Durum == durum);
        var ameliyatlar = sorgu.OrderByDescending(a => a.AmeliyatTarihi).ToList();
        var ekip = db.AmeliyatDoktorlari.AsNoTracking().ToList();

        var liste = ameliyatlar.Select(a =>
        {
            var yatis = veri.Yatislar.FirstOrDefault(y => y.YatisID == a.YatisID);
            return new Satir(a,
                yatis == null ? null : veri.HastaBul(yatis.HastaID),
                veri.Odalar.FirstOrDefault(o => o.OdaID == a.OdaID)?.OdaNo ?? "-",
                ekip.Where(e => e.AmeliyatID == a.AmeliyatID).Select(e => (veri.DoktorBul(e.DoktorID), e.Gorev)).ToList());
        }).ToList();

        ViewBag.Durum = durum;
        ViewBag.Sayilar = sayilar;
        return View(liste);
    }
}

[Yetki(Tablolar.Personel)]
public class PersonelController(HastaneDbContext db) : Controller
{
    public IActionResult Index(string? ara, int? bolumId)
    {
        var sorgu = db.Personeller.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(ara))
        {
            ara = ara.Trim();
            sorgu = sorgu.Where(p => (p.Ad + " " + p.Soyad).Contains(ara) || p.Gorev.Contains(ara) || p.TCNo.Contains(ara));
        }
        if (bolumId != null) sorgu = sorgu.Where(p => p.BolumID == bolumId);

        ViewBag.Ara = ara;
        ViewBag.BolumId = bolumId;
        ViewBag.HesabiOlanlar = db.Kullanicilar.Select(k => k.PersonelID).ToHashSet();
        ViewBag.Doktorlar = db.Doktorlar.Select(d => d.PersonelID).ToHashSet();
        return View(sorgu.OrderBy(p => p.BolumID).ThenBy(p => p.Ad).ToList());
    }
}

[Yetki(Tablolar.Bolum)]
public class BolumlerController(HastaneDbContext db, YetkiServisi yetki) : Controller
{
    public record Satir(Bolum B, int Personel, int Doktor);

    public IActionResult Index()
    {
        // Sekreter yalnız kendi bölümünü görür
        var bolumum = yetki.SekreterBolumID;
        var liste = db.Bolumler.AsNoTracking().Where(b => bolumum == null || b.BolumID == bolumum).OrderBy(b => b.BolumAdi).Select(b => new Satir(b,
            db.Personeller.Count(p => p.BolumID == b.BolumID && p.AktifMi),
            (from d in db.Doktorlar join p in db.Personeller on d.PersonelID equals p.PersonelID
             where p.BolumID == b.BolumID select d).Count())).ToList();
        return View(liste);
    }
}

[Yetki(Tablolar.Ilac)]
public class IlaclarController(HastaneDbContext db) : Controller
{
    public IActionResult Index(string? ara)
    {
        var sorgu = db.Ilaclar.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(ara))
        {
            ara = ara.Trim();
            sorgu = sorgu.Where(i => i.IlacAdi.Contains(ara) || (i.EtkenMadde ?? "").Contains(ara) || (i.KullanimAmaci ?? "").Contains(ara));
        }
        ViewBag.Ara = ara;
        return View(sorgu.OrderBy(i => i.IlacAdi).ToList());
    }
}

[Yetki(Tablolar.Tani)]
public class TanilarController(HastaneDbContext db) : Controller
{
    public IActionResult Index(string? ara)
    {
        var sorgu = db.Tanilar.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(ara))
        {
            ara = ara.Trim();
            sorgu = sorgu.Where(t => t.TaniKodu.Contains(ara) || t.TaniAdi.Contains(ara));
        }
        ViewBag.Ara = ara;
        return View(sorgu.OrderBy(t => t.TaniKodu).ToList());
    }
}
