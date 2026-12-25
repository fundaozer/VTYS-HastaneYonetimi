using HastaneYonetimDB.Services;
using System.Security.Claims;
using HastaneYonetimDB.Data;
using HastaneYonetimDB.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace HastaneYonetimDB.Controllers;

[Yetki(Tablolar.Randevu)]
public class RandevularController(HastaneDbContext db, HastaneVeri veri, YetkiServisi yetki) : Controller
{
    private static readonly string[] Durumlar = { "Planlandi", "Tamamlandi", "Iptal", "Gelmedi" };

    // GET /Randevular?tarih=2026-12-02&durum=Planlandi
    public IActionResult Index(DateOnly? tarih, string? durum, int? doktorId)
    {
        var gun = tarih ?? DateOnly.FromDateTime(DateTime.Today);
        var sorgu = db.Randevular.AsNoTracking().Where(r => r.RandevuTarihi == gun);
        if (!string.IsNullOrEmpty(durum)) sorgu = sorgu.Where(r => r.Durum == durum);
        if (doktorId != null) sorgu = sorgu.Where(r => r.DoktorID == doktorId);
        // Bölüm sekreteri yalnız kendi bölümünün doktorlarının randevularını görür
        if (yetki.ErisilenDoktorlar is { } bolumunkiler)
        {
            var idler = bolumunkiler.ToList();
            sorgu = sorgu.Where(r => idler.Contains(r.DoktorID));
        }

        ViewBag.Tarih = gun;
        ViewBag.Durum = durum;
        ViewBag.DoktorId = doktorId;
        ViewBag.Bolum = yetki.Sekreter ? yetki.BolumAdi : null;
        ViewBag.Doktorlar = new SelectList(veri.Doktorlar.Where(d => d.AktifMi && yetki.DoktoraErisir(d.DoktorID)), "DoktorID", "TamAd", doktorId);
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
        else if (!yetki.DoktoraErisir(randevu.DoktorID))
            ModelState.AddModelError(nameof(Randevu.DoktorID), $"Yalnız kendi bölümünüzün ({yetki.BolumAdi}) doktorlarına randevu verebilirsiniz");

        // Geçmiş bir güne ya da bugünün geçmiş bir saatine randevu verilemez
        var simdi = DateTime.Now;
        var bugun = DateOnly.FromDateTime(simdi);
        if (randevu.RandevuTarihi < bugun)
            ModelState.AddModelError(nameof(Randevu.RandevuTarihi), "Geçmiş bir tarihe randevu verilemez");
        else if (randevu.RandevuTarihi == bugun && randevu.RandevuSaati < TimeOnly.FromDateTime(simdi))
            ModelState.AddModelError(nameof(Randevu.RandevuSaati), "Bugün için geçmiş bir saate randevu verilemez");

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
        if (r != null && !yetki.DoktoraErisir(r.DoktorID))
            TempData["Hata"] = "Bu randevu size ya da bölümünüze ait değil; değiştiremezsiniz.";
        else if (r != null && Durumlar.Contains(durum))
        {
            r.Durum = durum;
            db.SaveChanges();
        }
        return RedirectToAction(nameof(Index), new { tarih = r?.RandevuTarihi.ToString("yyyy-MM-dd") });
    }

    // POST /Randevular/Sil (ödev madde 7): hatalı girilmiş randevu veritabanından silinir.
    // RANDEVU'daki trg_RANDEVU_Silinme trigger'ı silinen satırı SILINMIS_RANDEVU_KAYITLARI'na yazar;
    // silen kullanıcıyı trigger'a SESSION_CONTEXT ile iletiriz. Muayenesi açılmış randevu silinmez (iptal edilir).
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Yetki(Tablolar.Randevu, Islem.Silme)]
    public IActionResult Sil(int id)
    {
        var r = db.Randevular.Find(id);
        if (r == null) return NotFound();
        var tarih = r.RandevuTarihi.ToString("yyyy-MM-dd");
        if (!yetki.DoktoraErisir(r.DoktorID))
        {
            TempData["Hata"] = "Bu randevu size ya da bölümünüze ait değil; silemezsiniz.";
            return RedirectToAction(nameof(Index), new { tarih });
        }
        if (db.Muayeneler.Any(m => m.RandevuID == id))
        {
            TempData["Hata"] = "Bu randevunun muayenesi açılmış; silinemez. Gerekirse durumunu İptal yapın.";
            return RedirectToAction(nameof(Index), new { tarih });
        }

        db.Database.OpenConnection();
        try
        {
            var silen = KaydedenKullaniciID();
            if (silen != null)
                db.Database.ExecuteSqlRaw("EXEC sp_set_session_context @key = N'KullaniciID', @value = {0}", silen.Value);
            db.Randevular.Remove(r);
            db.SaveChanges();
        }
        catch (DbUpdateException ex)
        {
            TempData["Hata"] = "Randevu silinemedi: " + (ex.InnerException?.Message ?? ex.Message);
            return RedirectToAction(nameof(Index), new { tarih });
        }
        finally
        {
            db.Database.CloseConnection();
        }
        TempData["Mesaj"] = "Randevu silindi ve Silinmiş Randevu Kayıtları'na yazıldı.";
        return RedirectToAction(nameof(Index), new { tarih });
    }

    // GET /Randevular/Silinmis → SILINMIS_RANDEVU_KAYITLARI listesi (trigger'ın yazdığı kayıtlar)
    [Yetki(Tablolar.Randevu, Islem.Silme)]
    public IActionResult Silinmis()
    {
        var liste = db.Database.SqlQueryRaw<SilinmisRandevu>(
            @"SELECT s.SilinmeID, s.RandevuID, s.DoktorID, s.RandevuTarihi, s.RandevuSaati, s.SilinmeTarihi,
                     h.Ad + ' ' + h.Soyad AS Hasta, p.Ad + ' ' + p.Soyad AS Doktor, k.KullaniciAdi AS Silen
              FROM SILINMIS_RANDEVU_KAYITLARI s
              LEFT JOIN HASTA h ON h.HastaID = s.HastaID
              LEFT JOIN DOKTOR d ON d.DoktorID = s.DoktorID
              LEFT JOIN PERSONEL p ON p.PersonelID = d.PersonelID
              LEFT JOIN KULLANICI k ON k.KullaniciID = s.SilenKullaniciID")
            .OrderByDescending(s => s.SilinmeTarihi).ToList();
        if (yetki.ErisilenDoktorlar is { } bolumunkiler)
            liste = liste.Where(s => s.DoktorID is int d && bolumunkiler.Contains(d)).ToList();
        return View(liste);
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
        // Sekreter bölüme ilk kez gelen hastaya da randevu verebilsin diye burada tüm hastalar listelenir
        var hastalar = yetki.Sekreter ? db.Hastalar.AsNoTracking().ToList() : veri.Hastalar;
        ViewBag.Hastalar = new SelectList(hastalar.Where(h => h.AktifMi).OrderBy(h => h.Ad).ThenBy(h => h.Soyad), "HastaID", "AdSoyad");
        ViewBag.Doktorlar = veri.Doktorlar.Where(d => d.AktifMi && yetki.DoktoraErisir(d.DoktorID))
            .Select(d => new SelectListItem($"{d.TamAd} · {d.UzmanlikAlani}", d.DoktorID.ToString())).ToList();
    }
}

public record SilinmisRandevu(int SilinmeID, int RandevuID, int? DoktorID, DateOnly RandevuTarihi, TimeOnly RandevuSaati,
    DateTime SilinmeTarihi, string? Hasta, string? Doktor, string? Silen);
