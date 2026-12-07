using HastaneYonetimDB.Services;
using Microsoft.AspNetCore.Mvc;

namespace HastaneYonetimDB.Controllers;

// Liste sayfası. Veriler View içinde HastaneVeri üzerinden veritabanından okunuyor.
[Yetki(Tablolar.Doktor)]
public class DoktorlarController : Controller
{
    public IActionResult Index() => View();
}
