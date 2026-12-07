using System.Security.Claims;
using HastaneYonetimDB.Data;
using HastaneYonetimDB.Models;
using HastaneYonetimDB.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HastaneYonetimDB.Controllers;

// Giriş sayfası herkese açık olmalı (diğer tüm sayfalar giriş ister)
[AllowAnonymous]
public class AccountController(IKullaniciDogrulama dogrulama, GirisGuvenligi guvenlik, HastaneDbContext db) : Controller
{
    // GET /Account/Login → giriş ekranı
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToAction("Index", "Home");
        return FormuGoster(returnUrl, Roller.Yonetici, null, null);
    }

    // POST /Account/Login → güvenlik sorusu + kilit + kullanıcı adı/şifre/giriş türü kontrolü
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(string kullaniciAdi, string sifre, string rol, string? guvenlikAnahtari,
                                           string? guvenlikCevabi, bool beniHatirla = false, string? returnUrl = null)
    {
        kullaniciAdi = kullaniciAdi?.Trim() ?? "";
        if (!Roller.Hepsi.Contains(rol)) rol = Roller.Yonetici;

        // 1) Hesap kilitli mi?
        if (guvenlik.KilitliMi(kullaniciAdi) is { } kalan)
            return FormuGoster(returnUrl, rol, kullaniciAdi,
                $"Çok fazla hatalı deneme. Hesap {Math.Ceiling(kalan.TotalMinutes)} dakika kilitli.");

        // 2) Güvenlik sorusu
        if (!guvenlik.SoruDogruMu(guvenlikAnahtari, guvenlikCevabi))
            return FormuGoster(returnUrl, rol, kullaniciAdi, "Güvenlik sorusunun cevabı yanlış.");

        // 3) Kullanıcı adı, şifre, giriş türü
        var kullanici = dogrulama.Dogrula(kullaniciAdi, sifre, rol, out var hata);
        if (kullanici == null)
        {
            var hak = guvenlik.HataliDeneme(kullaniciAdi);
            var ek = hak == 0 ? $" Hesap {GirisGuvenligi.KilitSuresi.TotalMinutes} dakika kilitlendi."
                              : $" Kalan deneme hakkı: {hak}.";
            return FormuGoster(returnUrl, rol, kullaniciAdi, (hata ?? "Kullanıcı adı, şifre veya giriş türü hatalı.") + ek);
        }
        guvenlik.Basarili(kullaniciAdi);

        // Giriş yapan kişinin bilgileri çereze yazılır
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, kullanici.KullaniciAdi),
            new("AdSoyad", kullanici.AdSoyad),
            new(ClaimTypes.Role, kullanici.Rol),
            new("RolAdi", kullanici.RolAdi),
            new("KullaniciID", kullanici.KullaniciID.ToString()),
        };
        var kimlik = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(kimlik), new AuthenticationProperties { IsPersistent = beniHatirla });

        if (kullanici.Kurulum)
            return RedirectToAction("Index", "Kullanicilar");
        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            return Redirect(returnUrl);
        return RedirectToAction("Index", "Home");
    }

    private IActionResult FormuGoster(string? returnUrl, string rol, string? kullaniciAdi, string? hata)
    {
        var (soru, anahtar) = guvenlik.SoruOlustur();
        ViewData["ReturnUrl"] = returnUrl;
        ViewData["Rol"] = rol;
        ViewData["KullaniciAdi"] = kullaniciAdi;
        ViewData["Hata"] = hata;
        ViewData["GuvenlikSorusu"] = soru;
        ViewData["GuvenlikAnahtari"] = anahtar;
        ViewData["Kurulum"] = VeritabaniKullaniciDogrulama.KurulumModu(db);
        return View("Login");
    }

    // POST /Account/Logout → çıkış
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Login");
    }

    // Yetkisi olmayan sayfaya girilirse buraya yönlenir
    [HttpGet]
    public IActionResult YetkiYok(string? tablo, string? islem)
    {
        ViewData["Title"] = "Yetkiniz yok";
        ViewBag.Tablo = Tablolar.Hepsi.FirstOrDefault(t => t.Tablo == tablo).Ad ?? tablo;
        ViewBag.Islem = islem switch { "Ekleme" => "ekleme", "Guncelleme" => "güncelleme", "Silme" => "silme", _ => "görüntüleme" };
        return View();
    }
}
