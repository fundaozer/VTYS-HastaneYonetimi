using HastaneYonetimDB.Data;
using HastaneYonetimDB.Models;
using HastaneYonetimDB.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace HastaneYonetimDB.Controllers;

// Yatış / taburcu. Oda durumu (ODA.Durum) odadaki aktif yatış sayısına göre güncellenir:
// yatan sayısı kapasiteye ulaşınca "Dolu", altına inince "Musait". "Bakimda" olan odaya dokunulmaz.
[Yetki(Tablolar.Yatis)]
public class YatislarController(HastaneDbContext db, HastaneVeri veri, YetkiServisi yetki) : Controller
{
    public IActionResult Index() => View();

    [HttpGet]
    [Yetki(Tablolar.Yatis, Islem.Ekleme)]
    public IActionResult Yeni(int? hastaId)
    {
        ListeleriDoldur();
        return View(new Yatis { HastaID = hastaId ?? 0, YatisTarihi = DateOnly.FromDateTime(DateTime.Today) });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Yetki(Tablolar.Yatis, Islem.Ekleme)]
    public IActionResult Yeni(Yatis yatis)
    {
        if (!db.Hastalar.Any(h => h.HastaID == yatis.HastaID && h.AktifMi)) ModelState.AddModelError("", "Hasta seçin.");
        else if (db.Yatislar.Any(y => y.HastaID == yatis.HastaID && y.TaburcuTarihi == null))
            ModelState.AddModelError("", "Hasta zaten yatıyor; önce taburcu edin.");
        if (!db.Doktorlar.Any(d => d.DoktorID == yatis.DoktorID)) ModelState.AddModelError("", "Sorumlu doktoru seçin.");
        else if (yetki.Sekreter && !yetki.DoktoraErisir(yatis.DoktorID)) ModelState.AddModelError("", "Yalnız kendi bölümünüzün doktorlarına hasta yatırabilirsiniz.");
        var oda = db.Odalar.Find(yatis.OdaID);
        if (oda == null || oda.OdaTuru == "Ameliyathane") ModelState.AddModelError("", "Oda seçin.");
        else if (oda.Durum == "Bakimda") ModelState.AddModelError("", "Oda bakımda.");
        else if (db.Yatislar.Count(y => y.OdaID == oda.OdaID && y.TaburcuTarihi == null) >= oda.Kapasite)
            ModelState.AddModelError("", $"{oda.OdaNo} dolu ({oda.Kapasite} kişilik).");
        if (yatis.YatisTarihi > DateOnly.FromDateTime(DateTime.Today)) ModelState.AddModelError("", "Yatış tarihi ileri bir gün olamaz.");

        if (!ModelState.IsValid) { ListeleriDoldur(); return View(yatis); }

        yatis.YatisID = 0;
        yatis.TaburcuTarihi = null;
        db.Yatislar.Add(yatis);
        db.SaveChanges();
        OdaDurumunuGuncelle(yatis.OdaID);
        TempData["Mesaj"] = "Hasta yatışı kaydedildi.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Yetki(Tablolar.Yatis, Islem.Guncelleme)]
    public IActionResult Taburcu(int id, DateOnly? tarih)
    {
        var y = db.Yatislar.Find(id);
        if (y == null) return NotFound();
        if (!veri.YatisaErisir(id))
        {
            TempData["Hata"] = "Bu yatış bölümünüze ait değil.";
            return RedirectToAction(nameof(Index));
        }
        var gun = tarih ?? DateOnly.FromDateTime(DateTime.Today);
        if (y.TaburcuTarihi != null) TempData["Hata"] = "Hasta zaten taburcu.";
        else if (gun < y.YatisTarihi) TempData["Hata"] = "Taburcu tarihi yatış tarihinden önce olamaz.";
        else
        {
            y.TaburcuTarihi = gun;
            db.SaveChanges();
            OdaDurumunuGuncelle(y.OdaID);
            TempData["Mesaj"] = "Hasta taburcu edildi.";
        }
        return RedirectToAction(nameof(Index));
    }

    // Tüm odaların durumunu mevcut yatışlara göre düzeltir (elle girilmiş tutarsız veriler için)
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Yetki(Tablolar.Yatis, Islem.Guncelleme)]
    public IActionResult OdalariGuncelle()
    {
        int degisen = 0;
        foreach (var oda in db.Odalar.Where(o => o.OdaTuru != "Ameliyathane").ToList())
            if (OdaDurumunuGuncelle(oda.OdaID)) degisen++;
        TempData["Mesaj"] = degisen == 0 ? "Oda durumları zaten yatışlarla uyumlu." : $"{degisen} odanın durumu yatışlara göre güncellendi.";
        return RedirectToAction(nameof(Index));
    }

    private bool OdaDurumunuGuncelle(int odaId)
    {
        var oda = db.Odalar.Find(odaId);
        if (oda == null || oda.Durum == "Bakimda" || oda.OdaTuru == "Ameliyathane") return false;
        var yatan = db.Yatislar.Count(y => y.OdaID == odaId && y.TaburcuTarihi == null);
        var yeni = yatan >= oda.Kapasite ? "Dolu" : "Musait";
        if (oda.Durum == yeni) return false;
        oda.Durum = yeni;
        db.SaveChanges();
        return true;
    }

    private void ListeleriDoldur()
    {
        var yatanlar = db.Yatislar.Where(y => y.TaburcuTarihi == null).Select(y => y.HastaID).ToHashSet();
        ViewBag.Hastalar = veri.Hastalar.Where(h => h.AktifMi && !yatanlar.Contains(h.HastaID)).OrderBy(h => h.Ad).ThenBy(h => h.Soyad)
            .Select(h => new SelectListItem($"{h.AdSoyad} · {h.TCNo}", h.HastaID.ToString())).ToList();
        ViewBag.Doktorlar = veri.GorunenDoktorlar.Where(d => d.AktifMi)
            .Select(d => new SelectListItem($"{d.TamAd} · {d.UzmanlikAlani}", d.DoktorID.ToString())).ToList();
        var aktif = db.Yatislar.Where(y => y.TaburcuTarihi == null).GroupBy(y => y.OdaID).ToDictionary(g => g.Key, g => g.Count());
        ViewBag.Odalar = veri.Odalar.Where(o => o.OdaTuru != "Ameliyathane" && o.Durum != "Bakimda" && aktif.GetValueOrDefault(o.OdaID) < o.Kapasite)
            .Select(o => new SelectListItem($"{o.OdaNo} · {Gorunum.OdaTuru(o.OdaTuru)} · {aktif.GetValueOrDefault(o.OdaID)}/{o.Kapasite} dolu · {Gorunum.Para(o.GunlukUcret)}/gün", o.OdaID.ToString())).ToList();
    }
}
