using HastaneYonetimDB.Data;
using HastaneYonetimDB.Models;
using HastaneYonetimDB.Services;

using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HastaneYonetimDB.Controllers;

[Yetki(Tablolar.Recete)]
public class RecetelerController(HastaneDbContext db, HastaneVeri veri) : Controller
    {
    public static readonly string[] ReceteTurleri = { "Normal", "Kırmızı", "Yeşil", "Mor", "Turuncu" };

    public IActionResult Index() => View();

    // GET /Receteler/Pdf/3 → tek reçetenin PDF'i (raporlarla aynı PDF kodu: Services/RaporDosyasi.cs)
    // indir=true: dosya olarak iner, indir=false: tarayıcıda açılır (yazdırmak için)
    public IActionResult Pdf(int id, bool indir = false)
        {
        var r = veri.Receteler.FirstOrDefault(x => x.ReceteID == id);
        if (r == null) return NotFound();
        var hasta = veri.MuayeneHastasi(r.MuayeneID);
        var doktor = veri.MuayeneDoktoru(r.MuayeneID);

        var bilgi = $"Hasta: {hasta?.AdSoyad} · TC: {hasta?.TCNo}\n"
                  + $"Tarih: {r.ReceteTarihi:dd.MM.yyyy} · {r.ReceteTuru} reçete · Yazan: {doktor?.TamAd}\n"
                  + "Ders projesi çıktısıdır, gerçek reçete yerine geçmez.";
        var satirlar = r.Ilaclar.Select(i => new object?[]
            { i.IlacAdi, i.Doz, $"Günde {i.GunlukKullanim} × {i.KullanimGunu} gün", i.KutuAdedi });
        var dosya = RaporDosyasi.Pdf($"Reçete {r.ReceteNo}", bilgi, ["İlaç", "Doz", "Kullanım", "Kutu"], satirlar);

        return indir ? File(dosya, "application/pdf", r.ReceteNo + ".pdf") : File(dosya, "application/pdf");
        }

    // GET /Receteler/Yeni?muayeneId=3
    [HttpGet]
    [Yetki(Tablolar.Recete, Islem.Ekleme)]
    public IActionResult Yeni(int muayeneId)
        {
        if (Kontrol(muayeneId) is { } hata) { TempData["Hata"] = hata; return RedirectToAction("Detay", "Muayeneler", new { id = muayeneId }); }
        ViewBag.MuayeneId = muayeneId;
        ViewBag.Ilaclar = db.Ilaclar.AsNoTracking().Where(i => i.AktifMi).OrderBy(i => i.IlacAdi).ToList();
        return View(new List<ReceteDetay> { new() });
        }

    // POST: RECETE + RECETE_DETAY satırları tek işlemde (transaction) yazılır
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Yetki(Tablolar.Recete, Islem.Ekleme)]
    public IActionResult Yeni(int muayeneId, string receteTuru, List<ReceteDetay> ilaclar)
        {
        if (Kontrol(muayeneId) is { } hata) { TempData["Hata"] = hata; return RedirectToAction("Detay", "Muayeneler", new { id = muayeneId }); }
        if (!ReceteTurleri.Contains(receteTuru)) receteTuru = "Normal";

        ilaclar = ilaclar.Where(i => i.IlacID > 0).ToList();
        if (ilaclar.Count == 0) ModelState.AddModelError("", "En az bir ilaç ekleyin.");
        if (ilaclar.Any(i => string.IsNullOrWhiteSpace(i.Doz) || i.GunlukKullanim < 1 || i.KullanimGunu < 1 || i.KutuAdedi < 1))
            ModelState.AddModelError("", "Her ilaç için doz yazın; günlük kullanım, gün ve kutu sayısı en az 1 olmalı.");
        if (ilaclar.GroupBy(i => i.IlacID).Any(g => g.Count() > 1))
            ModelState.AddModelError("", "Aynı ilaç iki kez eklenmiş.");

        if (!ModelState.IsValid)
            {
            ViewBag.MuayeneId = muayeneId;
            ViewBag.ReceteTuru = receteTuru;
            ViewBag.Ilaclar = db.Ilaclar.AsNoTracking().Where(i => i.AktifMi).OrderBy(i => i.IlacAdi).ToList();
            return View(ilaclar.Count == 0 ? new List<ReceteDetay> { new() } : ilaclar);
            }

        using var islem = db.Database.BeginTransaction();
        var recete = new Recete
            {
            MuayeneID = muayeneId,
            ReceteTuru = receteTuru,
            ReceteTarihi = DateOnly.FromDateTime(DateTime.Today),
            ReceteNo = SiradakiNo(),
            };
        db.Receteler.Add(recete);
        db.SaveChanges();
        foreach (var i in ilaclar)
            {
            db.ReceteDetaylari.Add(new ReceteDetay
                {
                ReceteID = recete.ReceteID,
                IlacID = i.IlacID,
                Doz = i.Doz.Trim(),
                GunlukKullanim = i.GunlukKullanim,
                KullanimGunu = i.KullanimGunu,
                KutuAdedi = i.KutuAdedi,
                });
            }
        db.SaveChanges();
        islem.Commit();

        TempData["Mesaj"] = $"{recete.ReceteNo} numaralı reçete yazıldı.";
        return RedirectToAction("Detay", "Muayeneler", new { id = muayeneId });
        }

    private string? Kontrol(int muayeneId)
        {
        var m = db.Muayeneler.AsNoTracking().FirstOrDefault(x => x.MuayeneID == muayeneId);
        if (m == null) return "Muayene bulunamadı.";
        if (!veri.MuayeneyeErisir(muayeneId)) return "Bu muayene bölümünüze ait değil.";
        if (m.Durum is "Tamamlandi" or "Iptal Edildi") return "Kapanmış muayeneye reçete yazılamaz.";
        if (db.Receteler.Any(r => r.MuayeneID == muayeneId)) return "Bu muayeneye zaten reçete yazılmış (bir muayeneye bir reçete).";
        return null;
        }

    // RCT + yıl + 3 haneli sıra: RCT2026001
    private string SiradakiNo()
        {
        var onEk = "RCT" + DateTime.Today.Year;
        var son = db.Receteler.Where(r => r.ReceteNo.StartsWith(onEk)).Select(r => r.ReceteNo).ToList()
            .Select(n => int.TryParse(n[onEk.Length..], out var s) ? s : 0).DefaultIfEmpty(0).Max();
        return onEk + (son + 1).ToString("000");
        }
    }
