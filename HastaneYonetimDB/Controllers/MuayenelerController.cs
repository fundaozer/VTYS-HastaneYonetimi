using HastaneYonetimDB.Data;
using HastaneYonetimDB.Models;
using HastaneYonetimDB.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HastaneYonetimDB.Controllers;

// Muayene akışı: Randevu → Muayene başlat → şikayet/bulgu, tanı, reçete, tahlil → Tamamla
[Yetki(Tablolar.Muayene)]
public class MuayenelerController(HastaneDbContext db) : Controller
{
    public static readonly string[] TaniTurleri = { "Ön tanı", "Kesin tanı", "Ek tanı" };

    public IActionResult Index(string? durum)
    {
        ViewBag.Durum = durum;
        return View();
    }

    // POST /Muayeneler/Baslat?randevuId=5 → MUAYENE kaydı açılır (bir randevuya tek muayene: UNIQUE RandevuID)
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Yetki(Tablolar.Muayene, Islem.Ekleme)]
    public IActionResult Baslat(int randevuId)
    {
        var randevu = db.Randevular.Find(randevuId);
        if (randevu == null) return NotFound();
        var mevcut = db.Muayeneler.FirstOrDefault(m => m.RandevuID == randevuId);
        if (mevcut != null) return RedirectToAction(nameof(Detay), new { id = mevcut.MuayeneID });
        if (randevu.Durum != "Planlandi")
        {
            TempData["Hata"] = "Yalnız planlanmış randevu için muayene başlatılabilir.";
            return RedirectToAction("Index", "Randevular", new { tarih = randevu.RandevuTarihi.ToString("yyyy-MM-dd") });
        }

        // Hastanın bir önceki muayenesi (kontrol muayenesi bağlantısı: OncekiMuayeneID)
        var onceki = (from m in db.Muayeneler
                      join r in db.Randevular on m.RandevuID equals r.RandevuID
                      where r.HastaID == randevu.HastaID
                      orderby m.MuayeneTarihi descending
                      select (int?)m.MuayeneID).FirstOrDefault();

        var muayene = new Muayene
        {
            RandevuID = randevuId, MuayeneTarihi = DateTime.Now, Durum = "Devam Ediyor", OncekiMuayeneID = onceki,
        };
        db.Muayeneler.Add(muayene);
        db.SaveChanges();
        return RedirectToAction(nameof(Detay), new { id = muayene.MuayeneID });
    }

    public IActionResult Detay(int id)
    {
        var m = db.Muayeneler.AsNoTracking().FirstOrDefault(x => x.MuayeneID == id);
        if (m == null) return NotFound();
        ViewBag.Tanilar = (from mt in db.MuayeneTanilari.AsNoTracking()
                           join t in db.Tanilar on mt.TaniID equals t.TaniID
                           where mt.MuayeneID == id
                           select new { mt.TaniID, t.TaniKodu, t.TaniAdi, mt.TaniTuru }).ToList()
                           .Select(x => (x.TaniID, x.TaniKodu, x.TaniAdi, x.TaniTuru)).ToList();
        ViewBag.TumTanilar = db.Tanilar.AsNoTracking().OrderBy(t => t.TaniKodu).ToList();
        ViewBag.Testler = db.LabTestleri.AsNoTracking().OrderBy(t => t.TestAdi).ToList();
        return View(m);
    }

    // Şikayet ve bulgular (UPDATE)
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Yetki(Tablolar.Muayene, Islem.Guncelleme)]
    public IActionResult Kaydet(int id, string? sikayet, string? bulgular)
    {
        var m = db.Muayeneler.Find(id);
        if (m == null) return NotFound();
        m.Sikayet = string.IsNullOrWhiteSpace(sikayet) ? null : sikayet.Trim();
        m.Bulgular = string.IsNullOrWhiteSpace(bulgular) ? null : bulgular.Trim();
        db.SaveChanges();
        TempData["Mesaj"] = "Muayene notları kaydedildi.";
        return RedirectToAction(nameof(Detay), new { id });
    }

    // MUAYENE_TANI'ya satır (çoka-çok ilişki)
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Yetki(Tablolar.Muayene, Islem.Guncelleme)]
    public IActionResult TaniEkle(int id, int taniId, string taniTuru)
    {
        if (!TaniTurleri.Contains(taniTuru)) taniTuru = TaniTurleri[0];
        if (!db.Tanilar.Any(t => t.TaniID == taniId)) TempData["Hata"] = "Tanı seçin.";
        else if (db.MuayeneTanilari.Any(x => x.MuayeneID == id && x.TaniID == taniId)) TempData["Hata"] = "Bu tanı zaten ekli.";
        else
        {
            db.MuayeneTanilari.Add(new MuayeneTani { MuayeneID = id, TaniID = taniId, TaniTuru = taniTuru });
            db.SaveChanges();
        }
        return RedirectToAction(nameof(Detay), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Yetki(Tablolar.Muayene, Islem.Guncelleme)]
    public IActionResult TaniSil(int id, int taniId)
    {
        var x = db.MuayeneTanilari.Find(id, taniId);
        if (x != null) { db.MuayeneTanilari.Remove(x); db.SaveChanges(); }
        return RedirectToAction(nameof(Detay), new { id });
    }

    // Tamamla / İptal: randevunun durumu da birlikte güncellenir
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Yetki(Tablolar.Muayene, Islem.Guncelleme)]
    public IActionResult DurumDegistir(int id, string durum)
    {
        var m = db.Muayeneler.Find(id);
        if (m == null) return NotFound();
        if (durum == "Tamamlandi" && !db.MuayeneTanilari.Any(x => x.MuayeneID == id))
        {
            TempData["Hata"] = "Muayeneyi tamamlamak için en az bir tanı ekleyin.";
            return RedirectToAction(nameof(Detay), new { id });
        }
        if (durum is "Tamamlandi" or "Iptal Edildi" or "Devam Ediyor")
        {
            m.Durum = durum;
            var r = db.Randevular.Find(m.RandevuID);
            if (r != null) r.Durum = durum switch { "Tamamlandi" => "Tamamlandi", "Iptal Edildi" => "Iptal", _ => "Planlandi" };
            db.SaveChanges();
            TempData["Mesaj"] = durum == "Tamamlandi" ? "Muayene tamamlandı." : durum == "Iptal Edildi" ? "Muayene iptal edildi." : "Muayene yeniden açıldı.";
        }
        return RedirectToAction(nameof(Detay), new { id });
    }
}
