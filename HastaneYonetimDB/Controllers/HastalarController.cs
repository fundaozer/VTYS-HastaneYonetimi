using HastaneYonetimDB.Services;
using HastaneYonetimDB.Data;
using HastaneYonetimDB.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HastaneYonetimDB.Controllers;

[Yetki(Tablolar.Hasta)]
public class HastalarController(HastaneDbContext db, HastaneVeri veri, YetkiServisi yetki) : Controller
{
    // Doktor ve bölüm sekreteri yalnız kendi hastalarının kartına ve düzenlemesine erişir
    private IActionResult HastaSizinDegil()
    {
        TempData["Hata"] = yetki.Sekreter
            ? $"Bu hastanın {yetki.BolumAdi} bölümünde kaydı yok. Hastaya randevu verdiğinizde listenizde görünür."
            : "Bu hasta sizin hastanız değil; kartını yalnız hastanın doktoru görebilir.";
        return RedirectToAction(nameof(Index));
    }

    // GET /Hastalar?ara=ali → liste + arama (SQL'de WHERE ... LIKE olarak çalışır)
    public IActionResult Index(string? ara)
    {
        var sorgu = db.Hastalar.AsNoTracking();
        // Doktor kendi, sekreter bölümünün hastalarını görür (randevusu, yatışı ya da ameliyatı olan)
        if (veri.ErisilenHastalar is { } hastalarim)
        {
            var idler = hastalarim.ToList();
            sorgu = sorgu.Where(h => idler.Contains(h.HastaID));
        }
        if (!string.IsNullOrWhiteSpace(ara))
        {
            ara = ara.Trim();
            sorgu = sorgu.Where(h =>
                (h.Ad + " " + h.Soyad).Contains(ara) ||
                h.TCNo.Contains(ara) ||
                (h.Telefon ?? "").Contains(ara));
        }
        ViewBag.Ara = ara;
        return View(sorgu.OrderByDescending(h => h.KayitTarihi).ToList());
    }

    // GET /Hastalar/Detay/3 → hastanın kartı, randevuları ve faturaları
    public IActionResult Detay(int id)
    {
        var hasta = db.Hastalar.AsNoTracking().FirstOrDefault(h => h.HastaID == id);
        if (hasta == null) return NotFound();
        if (!veri.Kendisinin(id)) return HastaSizinDegil();
        return View(hasta);
    }

    // GET /Hastalar/Yeni → boş form
    [HttpGet]
    [Yetki(Tablolar.Hasta, Islem.Ekleme)]
    public IActionResult Yeni()
    {
        return View(new Hasta { DogumTarihi = new DateOnly(1990, 1, 1) });
    }

    // GET /Hastalar/Duzenle/3
    [HttpGet]
    [Yetki(Tablolar.Hasta, Islem.Guncelleme)]
    public IActionResult Duzenle(int id)
    {
        var hasta = db.Hastalar.AsNoTracking().FirstOrDefault(h => h.HastaID == id);
        if (hasta == null) return NotFound();
        return veri.Kendisinin(id) ? View(hasta) : HastaSizinDegil();
    }

    // POST /Hastalar/Duzenle/3 → UPDATE
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Yetki(Tablolar.Hasta, Islem.Guncelleme)]
    public IActionResult Duzenle(int id, Hasta form)
    {
        var hasta = db.Hastalar.Find(id);
        if (hasta == null) return NotFound();
        if (!veri.Kendisinin(id)) return HastaSizinDegil();
        if (db.Hastalar.Any(h => h.TCNo == form.TCNo && h.HastaID != id))
            ModelState.AddModelError(nameof(Hasta.TCNo), "Bu TC kimlik no ile kayıtlı başka hasta var");
        form.HastaID = id;
        if (!ModelState.IsValid) return View(form);

        // Yalnız formdaki alanlar güncellenir; kayıt tarihi ve aktiflik korunur
        hasta.TCNo = form.TCNo; hasta.Ad = form.Ad; hasta.Soyad = form.Soyad;
        hasta.DogumTarihi = form.DogumTarihi; hasta.Cinsiyet = form.Cinsiyet;
        hasta.Telefon = form.Telefon; hasta.Eposta = form.Eposta; hasta.Adres = form.Adres;
        hasta.KanGrubu = string.IsNullOrWhiteSpace(form.KanGrubu) ? null : form.KanGrubu;
        hasta.AcilDurumTelefon = form.AcilDurumTelefon; hasta.SosyalGuvence = form.SosyalGuvence;
        try
        {
            db.SaveChanges();
        }
        catch (DbUpdateException ex)
        {
            ModelState.AddModelError("", "Veritabanı kaydı reddetti: " + (ex.InnerException?.Message ?? ex.Message));
            return View(form);
        }
        TempData["Mesaj"] = "Hasta bilgileri güncellendi.";
        return RedirectToAction(nameof(Detay), new { id });
    }

    // POST /Hastalar/AktifDegistir/3 → hasta silinmez, pasife alınır (randevu/fatura geçmişi korunur)
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Yetki(Tablolar.Hasta, Islem.Silme)]
    public IActionResult AktifDegistir(int id)
    {
        var hasta = db.Hastalar.Find(id);
        if (hasta == null) return NotFound();
        if (!veri.Kendisinin(id)) return HastaSizinDegil();
        hasta.AktifMi = !hasta.AktifMi;
        db.SaveChanges();
        TempData["Mesaj"] = $"{hasta.AdSoyad} {(hasta.AktifMi ? "yeniden aktif edildi" : "pasife alındı")}.";
        return RedirectToAction(nameof(Detay), new { id });
    }

    // POST /Hastalar/Yeni → formu HASTA tablosuna kaydet (INSERT)
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Yetki(Tablolar.Hasta, Islem.Ekleme)]
    public IActionResult Yeni(Hasta hasta)
    {
        // SQL'deki UNIQUE (TCNo) kısıtının ekrandaki karşılığı
        if (db.Hastalar.Any(h => h.TCNo == hasta.TCNo))
            ModelState.AddModelError(nameof(Hasta.TCNo), "Bu TC kimlik no ile kayıtlı hasta var" +
                (yetki.Sekreter ? "; Yeni Randevu ekranındaki listeden seçebilirsiniz" : ""));

        if (!ModelState.IsValid) return View(hasta);

        hasta.HastaID = 0;              // IDENTITY: numarayı SQL verir
        hasta.KayitTarihi = DateTime.Now;
        hasta.AktifMi = true;
        // Boş bırakılan isteğe bağlı alanlar NULL yazılsın (KanGrubu CHECK kısıtı boş metni kabul etmez)
        hasta.KanGrubu = string.IsNullOrWhiteSpace(hasta.KanGrubu) ? null : hasta.KanGrubu;
        db.Hastalar.Add(hasta);
        try
        {
            db.SaveChanges();
        }
        catch (DbUpdateException ex)
        {
            ModelState.AddModelError("", "Veritabanı kaydı reddetti: " + (ex.InnerException?.Message ?? ex.Message));
            return View(hasta);
        }

        // Sekreterin listesine hasta, bölümden randevu alınca girer: kayıttan sonra randevu ekranı açılır
        if (yetki.Sekreter && yetki.Var(Tablolar.Randevu, Islem.Ekleme))
        {
            TempData["Mesaj"] = $"{hasta.AdSoyad} kaydedildi. Şimdi randevusunu verin.";
            return RedirectToAction("Yeni", "Randevular", new { hastaId = hasta.HastaID });
        }
        TempData["Mesaj"] = $"{hasta.AdSoyad} kaydedildi.";
        return RedirectToAction(nameof(Detay), new { id = hasta.HastaID });
    }
}
