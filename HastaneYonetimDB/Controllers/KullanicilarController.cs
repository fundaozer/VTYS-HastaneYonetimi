using System.Security.Claims;
using HastaneYonetimDB.Data;
using HastaneYonetimDB.Models;
using HastaneYonetimDB.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace HastaneYonetimDB.Controllers;

// Ödev madde 6: Admin kullanıcı açar, diğer kullanıcılara kullanıcı bazlı
// okuma / ekleme / güncelleme / silme yetkisi verir (KULLANICI ve KULLANICI_YETKI tabloları).
[Authorize(Roles = Roller.Yonetici)]
public class KullanicilarController(HastaneDbContext db) : Controller
{
    public record Satir(Kullanici K, string AdSoyad, string Gorev, string BolumAdi, string RolAdi, int YetkiSayisi);

    public IActionResult Index()
    {
        var liste = (from k in db.Kullanicilar.AsNoTracking()
                     join p in db.Personeller on k.PersonelID equals p.PersonelID
                     join r in db.Roller on k.RolID equals r.RolID
                     join b in db.Bolumler on p.BolumID equals b.BolumID
                     orderby k.KullaniciAdi
                     select new Satir(k, p.Ad + " " + p.Soyad, p.Gorev, b.BolumAdi, r.RolAdi,
                         db.KullaniciYetkileri.Count(y => y.KullaniciID == k.KullaniciID))).ToList();
        ViewBag.Kurulum = VeritabaniKullaniciDogrulama.KurulumModu(db);
        return View(liste);
    }

    [HttpGet]
    public IActionResult Yeni()
    {
        ListeleriDoldur();
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Yeni(int personelId, string kullaniciAdi, string sifre, string sifreTekrar, int rolId, bool sablonUygula = true)
    {
        kullaniciAdi = kullaniciAdi?.Trim() ?? "";
        if (!db.Personeller.Any(p => p.PersonelID == personelId && p.AktifMi)) ModelState.AddModelError("", "Personel seçin.");
        else if (db.Kullanicilar.Any(k => k.PersonelID == personelId)) ModelState.AddModelError("", "Bu personelin zaten hesabı var.");
        if (kullaniciAdi.Length < 3) ModelState.AddModelError("", "Kullanıcı adı en az 3 karakter olmalı.");
        else if (db.Kullanicilar.Any(k => k.KullaniciAdi == kullaniciAdi)) ModelState.AddModelError("", "Bu kullanıcı adı alınmış.");
        if (Sifre.KuralHatasi(sifre) is { } h) ModelState.AddModelError("", h);
        else if (sifre != sifreTekrar) ModelState.AddModelError("", "Şifreler aynı değil.");
        var rol = db.Roller.Find(rolId);
        if (rol == null) ModelState.AddModelError("", "Rol seçin.");

        if (!ModelState.IsValid)
        {
            ListeleriDoldur();
            ViewBag.Form = new { personelId, kullaniciAdi, rolId };
            return View();
        }

        var k = new Kullanici
        {
            PersonelID = personelId, KullaniciAdi = kullaniciAdi, SifreHash = Sifre.Ozetle(sifre),
            RolID = rolId, AktifMi = true, OlusturmaTarihi = DateTime.Now,
        };
        db.Kullanicilar.Add(k);
        db.SaveChanges();

        if (sablonUygula)
        {
            foreach (var (tablo, harfler) in Tablolar.Sablon(rol!.RolAdi))
                db.KullaniciYetkileri.Add(new KullaniciYetki
                {
                    KullaniciID = k.KullaniciID, TabloAdi = tablo, Okuma = harfler.Contains('O'),
                    Ekleme = harfler.Contains('E'), Guncelleme = harfler.Contains('G'), Silme = harfler.Contains('S'),
                });
            db.SaveChanges();
        }
        TempData["Mesaj"] = $"{kullaniciAdi} hesabı oluşturuldu.";
        return rol!.RolAdi == "Admin" ? RedirectToAction(nameof(Index)) : RedirectToAction(nameof(Yetkiler), new { id = k.KullaniciID });
    }

    // GET /Kullanicilar/Yetkiler/5 → tablo × işlem onay kutuları
    [HttpGet]
    public IActionResult Yetkiler(int id)
    {
        var k = KullaniciBilgisi(id);
        if (k == null) return NotFound();
        ViewBag.Kullanici = k;
        var mevcut = db.KullaniciYetkileri.AsNoTracking().Where(y => y.KullaniciID == id).ToList();
        return View(mevcut);
    }

    // POST: işaretli kutular "TABLO:Islem" biçiminde gelir; kullanıcının satırları yeniden yazılır
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Yetkiler(int id, List<string> secili)
    {
        if (!db.Kullanicilar.Any(k => k.KullaniciID == id)) return NotFound();
        var set = secili.ToHashSet();
        var mevcut = db.KullaniciYetkileri.Where(y => y.KullaniciID == id).ToDictionary(y => y.TabloAdi);

        foreach (var (tablo, _) in Tablolar.Hepsi)
        {
            bool o = set.Contains($"{tablo}:Okuma"), e = set.Contains($"{tablo}:Ekleme"),
                 g = set.Contains($"{tablo}:Guncelleme"), s = set.Contains($"{tablo}:Silme");
            // Ekleme/güncelleme/silme okumasız olmaz
            if (e || g || s) o = true;

            if (mevcut.TryGetValue(tablo, out var y))
            {
                if (!(o || e || g || s)) db.KullaniciYetkileri.Remove(y);
                else { y.Okuma = o; y.Ekleme = e; y.Guncelleme = g; y.Silme = s; }
            }
            else if (o)
            {
                db.KullaniciYetkileri.Add(new KullaniciYetki { KullaniciID = id, TabloAdi = tablo, Okuma = o, Ekleme = e, Guncelleme = g, Silme = s });
            }
        }
        db.SaveChanges();
        TempData["Mesaj"] = "Yetkiler kaydedildi.";
        return RedirectToAction(nameof(Index));
    }

    // Aktif ↔ pasif (kullanıcı silinmez; RANDEVU kayıtları ona bağlı olabilir)
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult AktifDegistir(int id)
    {
        var k = db.Kullanicilar.Find(id);
        if (k == null) return NotFound();
        if (k.KullaniciID.ToString() == User.FindFirstValue("KullaniciID"))
            TempData["Hata"] = "Kendi hesabınızı pasife alamazsınız.";
        else
        {
            k.AktifMi = !k.AktifMi;
            db.SaveChanges();
            TempData["Mesaj"] = $"{k.KullaniciAdi} {(k.AktifMi ? "aktif edildi" : "pasife alındı")}.";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult SifreSifirla(int id, string yeniSifre)
    {
        var k = db.Kullanicilar.Find(id);
        if (k == null) return NotFound();
        if (Sifre.KuralHatasi(yeniSifre) is { } h) TempData["Hata"] = h;
        else
        {
            k.SifreHash = Sifre.Ozetle(yeniSifre);
            db.SaveChanges();
            TempData["Mesaj"] = $"{k.KullaniciAdi} kullanıcısının şifresi değiştirildi.";
        }
        return RedirectToAction(nameof(Index));
    }

    private Satir? KullaniciBilgisi(int id) =>
        (from k in db.Kullanicilar.AsNoTracking()
         join p in db.Personeller on k.PersonelID equals p.PersonelID
         join r in db.Roller on k.RolID equals r.RolID
         join b in db.Bolumler on p.BolumID equals b.BolumID
         where k.KullaniciID == id
         select new Satir(k, p.Ad + " " + p.Soyad, p.Gorev, b.BolumAdi, r.RolAdi, 0)).FirstOrDefault();

    private void ListeleriDoldur()
    {
        var hesapli = db.Kullanicilar.Select(k => k.PersonelID).ToList();
        var bolumler = db.Bolumler.AsNoTracking().ToDictionary(b => b.BolumID, b => b.BolumAdi);
        ViewBag.Personeller = db.Personeller.AsNoTracking().Where(p => p.AktifMi && !hesapli.Contains(p.PersonelID))
            .OrderBy(p => p.Ad).ThenBy(p => p.Soyad).ToList()
            .Select(p => new SelectListItem($"{p.Ad} {p.Soyad} · {p.Gorev} · {bolumler.GetValueOrDefault(p.BolumID)}", p.PersonelID.ToString())).ToList();
        ViewBag.Roller = db.Roller.AsNoTracking().OrderBy(r => r.RolID).ToList();
    }
}
