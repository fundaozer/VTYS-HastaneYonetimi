using HastaneYonetimDB.Data;
using HastaneYonetimDB.Models;

namespace HastaneYonetimDB.Services;

// Giriş yapan kullanıcının bilgisi. KullaniciID = 0 ise ilk kurulum hesabıdır.
public record GirisKullanici(int KullaniciID, string KullaniciAdi, string AdSoyad, string Rol, string RolAdi)
{
    public bool Kurulum => KullaniciID == 0;
}

public interface IKullaniciDogrulama
{
    GirisKullanici? Dogrula(string kullaniciAdi, string sifre, string rol, out string? hata);
}

// KULLANICI tablosundan giriş: şifre özeti doğrulanır, pasif hesap ve yanlış giriş türü reddedilir.
public class VeritabaniKullaniciDogrulama(HastaneDbContext db) : IKullaniciDogrulama
{
    // İLK KURULUM: veritabanında hiç aktif Admin yokken yalnız bu hesapla girilir.
    // Admin, Kullanıcılar ekranından gerçek hesapları açınca bu hesap kendiliğinden kapanır.
    public const string KurulumAdi = "admin";
    private const string KurulumSifresi = "admin123";

    public static bool KurulumModu(HastaneDbContext db) =>
        !(from k in db.Kullanicilar
          join r in db.Roller on k.RolID equals r.RolID
          where k.AktifMi && r.RolAdi == "Admin"
          select k).Any();

    // ROL tablosundaki ad → uygulamadaki giriş türü
    public static string UygulamaRolu(string rolAdi) => rolAdi switch
    {
        "Admin" => Roller.Yonetici,
        "Doktor" => Roller.Doktor,
        _ => Roller.Personel, // Sekreter ve Personel
    };

    public GirisKullanici? Dogrula(string kullaniciAdi, string sifre, string rol, out string? hata)
    {
        hata = null;
        kullaniciAdi = kullaniciAdi?.Trim() ?? "";

        if (KurulumModu(db))
        {
            if (string.Equals(kullaniciAdi, KurulumAdi, StringComparison.OrdinalIgnoreCase)
                && sifre == KurulumSifresi && rol == Roller.Yonetici)
                return new GirisKullanici(0, KurulumAdi, "Kurulum Yöneticisi", Roller.Yonetici, "Admin");
        }

        var kayit = (from k in db.Kullanicilar
                     join p in db.Personeller on k.PersonelID equals p.PersonelID
                     join r in db.Roller on k.RolID equals r.RolID
                     where k.KullaniciAdi == kullaniciAdi
                     select new { k, p.Ad, p.Soyad, r.RolAdi }).FirstOrDefault();

        if (kayit == null || !Sifre.Dogrula(sifre ?? "", kayit.k.SifreHash))
        {
            hata = "Kullanıcı adı veya şifre hatalı.";
            return null;
        }
        if (!kayit.k.AktifMi)
        {
            hata = "Bu hesap pasif. Yöneticiye başvurun.";
            return null;
        }
        var uygulamaRolu = UygulamaRolu(kayit.RolAdi);
        if (uygulamaRolu != rol)
        {
            hata = $"Bu hesap {Roller.Ad(uygulamaRolu)} hesabı; giriş türünü değiştirin.";
            return null;
        }

        kayit.k.SonGirisTarihi = DateTime.Now;
        db.SaveChanges();
        return new GirisKullanici(kayit.k.KullaniciID, kayit.k.KullaniciAdi, $"{kayit.Ad} {kayit.Soyad}", uygulamaRolu, kayit.RolAdi);
    }
}
