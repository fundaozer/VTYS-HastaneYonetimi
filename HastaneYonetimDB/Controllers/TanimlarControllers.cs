using System.ComponentModel.DataAnnotations;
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
public class PersonelController(HastaneDbContext db, YetkiServisi yetki) : Controller
{
    // Yeni personel / yeni doktor formu. Doktor işaretliyse DOKTOR tablosunun alanları da doldurulur.
    public class Form
    {
        [Required(ErrorMessage = "TC kimlik no zorunlu")]
        [RegularExpression(@"^[0-9]{11}$", ErrorMessage = "TC kimlik no 11 rakam olmalı")]
        public string TCNo { get; set; } = "";
        [Required(ErrorMessage = "Ad zorunlu"), StringLength(50, ErrorMessage = "En fazla 50 karakter")]
        public string Ad { get; set; } = "";
        [Required(ErrorMessage = "Soyad zorunlu"), StringLength(50, ErrorMessage = "En fazla 50 karakter")]
        public string Soyad { get; set; } = "";
        [Required(ErrorMessage = "Bölüm seçin")]
        public int? BolumID { get; set; }
        [StringLength(20, ErrorMessage = "En fazla 20 karakter")]
        public string? Telefon { get; set; }
        [EmailAddress(ErrorMessage = "Geçerli bir e-posta yazın"), StringLength(100, ErrorMessage = "En fazla 100 karakter")]
        public string? Eposta { get; set; }
        public DateOnly? IseBaslamaTarihi { get; set; }

        // Doktor değilse
        [StringLength(50, ErrorMessage = "En fazla 50 karakter")]
        public string? Gorev { get; set; }

        // Doktorsa
        public bool Doktor { get; set; }
        [StringLength(30, ErrorMessage = "En fazla 30 karakter")]
        public string? DiplomaNo { get; set; }
        [StringLength(50, ErrorMessage = "En fazla 50 karakter")]
        public string? Unvan { get; set; }
        [StringLength(100, ErrorMessage = "En fazla 100 karakter")]
        public string? UzmanlikAlani { get; set; }
    }

    // GET /Personel/Yeni → personel formu, /Personel/Yeni?doktor=true → doktor formu
    [HttpGet]
    [Yetki(Tablolar.Personel, Islem.Ekleme)]
    public IActionResult Yeni(bool doktor = false)
    {
        if (doktor && !yetki.Var(Tablolar.Doktor, Islem.Ekleme)) return DoktorYetkisiYok();
        ListeleriDoldur();
        return View(new Form { Doktor = doktor, IseBaslamaTarihi = DateOnly.FromDateTime(DateTime.Today) });
    }

    // POST → INSERT PERSONEL, doktorsa ayrıca INSERT DOKTOR
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Yetki(Tablolar.Personel, Islem.Ekleme)]
    public IActionResult Yeni(Form form)
    {
        if (form.Doktor && !yetki.Var(Tablolar.Doktor, Islem.Ekleme)) return DoktorYetkisiYok();

        var bolum = db.Bolumler.AsNoTracking().FirstOrDefault(b => b.BolumID == form.BolumID && b.AktifMi);
        if (form.BolumID != null && bolum == null)
            ModelState.AddModelError(nameof(Form.BolumID), "Bölüm seçin");
        if (db.Personeller.Any(p => p.TCNo == form.TCNo))
            ModelState.AddModelError(nameof(Form.TCNo), "Bu TC kimlik no ile kayıtlı personel var");

        var diploma = form.DiplomaNo?.Trim() ?? "";
        if (form.Doktor)
        {
            if (diploma == "") ModelState.AddModelError(nameof(Form.DiplomaNo), "Diploma no zorunlu");
            else if (db.Doktorlar.Any(d => d.DiplomaNo == diploma))
                ModelState.AddModelError(nameof(Form.DiplomaNo), "Bu diploma no başka bir doktorda kayıtlı");
            if (string.IsNullOrWhiteSpace(form.Unvan)) ModelState.AddModelError(nameof(Form.Unvan), "Unvan seçin");
        }
        else if (string.IsNullOrWhiteSpace(form.Gorev))
            ModelState.AddModelError(nameof(Form.Gorev), "Görev zorunlu");

        if (!ModelState.IsValid)
        {
            ListeleriDoldur();
            return View(form);
        }

        // Uzmanlık boş bırakılırsa bölümün adı yazılır (Kardiyoloji → Kardiyoloji Uzmanı)
        var uzmanlik = string.IsNullOrWhiteSpace(form.UzmanlikAlani) ? bolum!.BolumAdi : form.UzmanlikAlani.Trim();
        var gorev = form.Doktor ? uzmanlik + " Uzmanı" : form.Gorev!.Trim();
        var personel = new Personel
        {
            TCNo = form.TCNo, Ad = form.Ad.Trim(), Soyad = form.Soyad.Trim(), BolumID = bolum!.BolumID,
            Gorev = gorev.Length > 50 ? "Uzman Doktor" : gorev, // PERSONEL.Gorev en fazla 50 karakter
            Telefon = form.Telefon?.Trim(), Eposta = form.Eposta?.Trim(),
            IseBaslamaTarihi = form.IseBaslamaTarihi, AktifMi = true,
        };
        try
        {
            // Transaction: DOKTOR kaydı eklenemezse PERSONEL kaydı da geri alınır
            using var islem = db.Database.BeginTransaction();
            db.Personeller.Add(personel);
            db.SaveChanges();
            if (form.Doktor)
            {
                db.Doktorlar.Add(new DoktorKaydi
                {
                    PersonelID = personel.PersonelID, DiplomaNo = diploma,
                    Unvan = form.Unvan!.Trim(), UzmanlikAlani = uzmanlik,
                });
                db.SaveChanges();
            }
            islem.Commit();
        }
        catch (DbUpdateException ex)
        {
            ModelState.AddModelError("", "Veritabanı kaydı reddetti: " + (ex.InnerException?.Message ?? ex.Message));
            ListeleriDoldur();
            return View(form);
        }

        TempData["Mesaj"] = $"{personel.Ad} {personel.Soyad} eklendi. Sisteme giriş yapacaksa Kullanıcılar ve Yetkiler sayfasından hesap açın.";
        return RedirectToAction("Index", form.Doktor ? "Doktorlar" : "Personel");
    }

    private IActionResult DoktorYetkisiYok() =>
        RedirectToAction("YetkiYok", "Account", new { tablo = Tablolar.Doktor, islem = nameof(Islem.Ekleme) });

    private void ListeleriDoldur()
    {
        ViewBag.Bolumler = db.Bolumler.AsNoTracking().Where(b => b.AktifMi).OrderBy(b => b.BolumAdi).ToList();
        // Görev kutusunda öneri olarak, doktor olmayan personelin mevcut görevleri
        ViewBag.Gorevler = db.Personeller.Where(p => !db.Doktorlar.Any(d => d.PersonelID == p.PersonelID))
            .Select(p => p.Gorev).Distinct().OrderBy(g => g).ToList();
    }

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
