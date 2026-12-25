using HastaneYonetimDB.Data;
using HastaneYonetimDB.Models;
using HastaneYonetimDB.Services;
using Microsoft.AspNetCore.Mvc;

namespace HastaneYonetimDB.Controllers;

// Tahlil akışı: muayenede istenir (Beklemede) → numune alınır (Alindi) → sonuç girilir (Sonuclandi, LAB_SONUCU)
[Yetki(Tablolar.LabTalebi)]
public class LaboratuvarController(HastaneDbContext db, HastaneVeri veri) : Controller
{
    // Sekreter yalnız bölümünün muayenelerinin tahlilleriyle çalışır
    private IActionResult TahlilSizinDegil()
    {
        TempData["Hata"] = "Bu tahlil bölümünüze ait değil.";
        return RedirectToAction(nameof(Index));
    }

    public IActionResult Index(string? durum)
    {
        ViewBag.Durum = durum;
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Yetki(Tablolar.LabTalebi, Islem.Ekleme)]
    public IActionResult TalepEkle(int muayeneId, int testId)
    {
        var m = db.Muayeneler.Find(muayeneId);
        if (m == null) return NotFound();
        if (!veri.MuayeneyeErisir(muayeneId)) return TahlilSizinDegil();
        if (m.Durum is "Tamamlandi" or "Iptal Edildi") TempData["Hata"] = "Kapanmış muayeneye tahlil istenemez.";
        else if (!db.LabTestleri.Any(t => t.TestID == testId)) TempData["Hata"] = "Test seçin.";
        else
        {
            db.LabTalepleri.Add(new LabTalebi { MuayeneID = muayeneId, TestID = testId, TalepTarihi = DateTime.Now, Durum = "Beklemede" });
            db.SaveChanges();
            TempData["Mesaj"] = "Tahlil istendi.";
        }
        return RedirectToAction("Detay", "Muayeneler", new { id = muayeneId });
    }

    // Numune alındı / iptal
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Yetki(Tablolar.LabTalebi, Islem.Guncelleme)]
    public IActionResult DurumDegistir(int id, string durum)
    {
        var t = db.LabTalepleri.Find(id);
        if (t != null && !veri.MuayeneyeErisir(t.MuayeneID)) return TahlilSizinDegil();
        if (t != null && t.Durum != "Sonuclandi" && durum is "Alindi" or "Iptal" or "Beklemede")
        {
            t.Durum = durum;
            db.SaveChanges();
        }
        return RedirectToAction(nameof(Index));
    }

    // Sonuç girişi: LAB_SONUCU'na yazılır (talep başına tek sonuç: UNIQUE TalepID), talep Sonuclandi olur
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Yetki(Tablolar.LabTalebi, Islem.Guncelleme)]
    public IActionResult SonucGir(int id, string sonucDegeri, string? aciklama)
    {
        var t = db.LabTalepleri.Find(id);
        if (t == null) return NotFound();
        if (!veri.MuayeneyeErisir(t.MuayeneID)) return TahlilSizinDegil();
        if (string.IsNullOrWhiteSpace(sonucDegeri)) { TempData["Hata"] = "Sonuç değeri boş olamaz."; return RedirectToAction(nameof(Index)); }
        if (t.Durum == "Iptal") { TempData["Hata"] = "İptal edilmiş talebe sonuç girilemez."; return RedirectToAction(nameof(Index)); }
        if (t.Durum == "Beklemede") { TempData["Hata"] = "Önce numune alınmalı; numunesi alınmamış talebe sonuç girilemez."; return RedirectToAction(nameof(Index)); }

        var sonuc = db.LabSonuclari.FirstOrDefault(s => s.TalepID == id);
        if (sonuc == null)
        {
            sonuc = new LabSonucu { TalepID = id };
            db.LabSonuclari.Add(sonuc);
        }
        sonuc.SonucDegeri = sonucDegeri.Trim();
        sonuc.Aciklama = string.IsNullOrWhiteSpace(aciklama) ? null : aciklama.Trim();
        sonuc.SonucTarihi = DateTime.Now;
        t.Durum = "Sonuclandi";
        db.SaveChanges();
        TempData["Mesaj"] = "Sonuç kaydedildi.";
        return RedirectToAction(nameof(Index));
    }
}
