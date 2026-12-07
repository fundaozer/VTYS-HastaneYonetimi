using HastaneYonetimDB.Services;
using System.Security.Claims;
using HastaneYonetimDB.Data;
using HastaneYonetimDB.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace HastaneYonetimDB.Controllers;

[Yetki(Tablolar.Randevu)]
public class RandevularController(HastaneDbContext db, HastaneVeri veri) : Controller
{
    private static readonly string[] Durumlar = { "Planlandi", "Tamamlandi", "Iptal", "Gelmedi" };

    // GET /Randevular?tarih=2026-12-02&durum=Planlandi
    public IActionResult Index(DateOnly? tarih, string? durum, int? doktorId)
    {
        var gun = tarih ?? DateOnly.FromDateTime(DateTime.Today);
        var sorgu = db.Randevular.AsNoTracking().Where(r => r.RandevuTarihi == gun);
        if (!string.IsNullOrEmpty(durum)) sorgu = sorgu.Where(r => r.Durum == durum);
        if (doktorId != null) sorgu = sorgu.Where(r => r.DoktorID == doktorId);

        ViewBag.Tarih = gun;
        ViewBag.Durum = durum;
        ViewBag.DoktorId = doktorId;
        ViewBag.Doktorlar = new SelectList(veri.Doktorlar.Where(d => d.AktifMi), "DoktorID", "TamAd", doktorId);
        return View(sorgu.OrderBy(r => r.RandevuSaati).ToList());
    }

    [HttpGet]
    [Yetki(Tablolar.Randevu, Islem.Ekleme)]
    public IActionResult Yeni(int? hastaId)
    {
        ListeleriDoldur();
        return View(new Randevu
        {
            HastaID = hastaId ?? 0,
            RandevuTarihi = DateOnly.FromDateTime(DateTime.Today.AddDays(1)),
            RandevuSaati = new TimeOnly(9, 0),
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Yetki(Tablolar.Randevu, Islem.Ekleme)]
    public IActionResult Yeni(Randevu randevu)
    {
        if (!db.Hastalar.Any(h => h.HastaID == randevu.HastaID))
            ModelState.AddModelError(nameof(Randevu.HastaID), "Hasta seçin");
        if (!db.Doktorlar.Any(d => d.DoktorID == randevu.DoktorID))
            ModelState.AddModelError(nameof(Randevu.DoktorID), "Doktor seçin");

        // SQL'deki UNIQUE Doktor_Randevu_Cakisma (DoktorID, RandevuTarihi, RandevuSaati)
        // kısıtının ekrandaki karşılığı: aynı doktora aynı gün ve saatte ikinci randevu yazılamaz
        bool cakisma = db.Randevular.Any(r =>
            r.DoktorID == randevu.DoktorID && r.RandevuTarihi == randevu.RandevuTarihi &&
            r.RandevuSaati == randevu.RandevuSaati);
        if (cakisma)
            ModelState.AddModelError(nameof(Randevu.RandevuSaati), "Doktorun bu saatte başka randevusu var");

        // RANDEVU.KullaniciID zorunlu: randevuyu kaydeden kullanıcı KULLANICI tablosunda olmalı
        var kullaniciId = KaydedenKullaniciID();
        if (kullaniciId == null)
            ModelState.AddModelError("", "Randevuyu kaydedecek kullanıcı bulunamadı: KULLANICI tablosu boş. " +
                "Randevu eklemek için veritabanına en az bir kullanıcı girilmeli.");

        if (!ModelState.IsValid)
        {
            ListeleriDoldur();
            return View(randevu);
        }

        randevu.RandevuID = 0;          // IDENTITY
        randevu.Durum = "Planlandi";
        randevu.KullaniciID = kullaniciId!.Value;
        db.Randevular.Add(randevu);
        try
        {
            db.SaveChanges();
        }
        catch (DbUpdateException ex)
        {
            ModelState.AddModelError("", "Veritabanı kaydı reddetti: " + (ex.InnerException?.Message ?? ex.Message));
            ListeleriDoldur();
            return View(randevu);
        }
        TempData["Mesaj"] = "Randevu oluşturuldu.";
        return RedirectToAction(nameof(Index), new { tarih = randevu.RandevuTarihi.ToString("yyyy-MM-dd") });
    }

    // POST /Randevular/DurumDegistir → Tamamlandı / Gelmedi / İptal düğmeleri (UPDATE)
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Yetki(Tablolar.Randevu, Islem.Guncelleme)]
    public IActionResult DurumDegistir(int id, string durum)
    {
        var r = db.Randevular.Find(id);
        if (r != null && Durumlar.Contains(durum))
        {
            r.Durum = durum;
            db.SaveChanges();
        }
        return RedirectToAction(nameof(Index), new { tarih = r?.RandevuTarihi.ToString("yyyy-MM-dd") });
    }

    // Giriş yapan kullanıcının KULLANICI kaydı; giriş henüz veritabanından
    // yapılmadığı için adı eşleşmezse ilk aktif kullanıcı kullanılır.
    private int? KaydedenKullaniciID()
    {
        var ad = User.FindFirstValue(ClaimTypes.Name);
        return db.Kullanicilar.Where(k => k.AktifMi && k.KullaniciAdi == ad).Select(k => (int?)k.KullaniciID).FirstOrDefault()
            ?? db.Kullanicilar.Where(k => k.AktifMi).OrderBy(k => k.KullaniciID).Select(k => (int?)k.KullaniciID).FirstOrDefault();
    }

    private void ListeleriDoldur()
    {
        ViewBag.Hastalar = new SelectList(veri.Hastalar.Where(h => h.AktifMi).OrderBy(h => h.Ad).ThenBy(h => h.Soyad), "HastaID", "AdSoyad");
        ViewBag.Doktorlar = veri.Doktorlar.Where(d => d.AktifMi)
            .Select(d => new SelectListItem($"{d.TamAd} · {d.UzmanlikAlani}", d.DoktorID.ToString())).ToList();
    }
}
