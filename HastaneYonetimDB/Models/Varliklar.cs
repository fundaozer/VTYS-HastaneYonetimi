using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HastaneYonetimDB.Models;

// Bu sınıflar Meltem'in SQL'indeki tabloların C# karşılığı.
// Sütun adları SQL ile aynı; tablo eşlemesi Data/HastaneDbContext.cs içinde.
// [NotMapped] alanlar tabloda yoktur, başka tablolardan doldurulur (Data/HastaneVeri.cs).

public class Bolum
{
    public int BolumID { get; set; }
    public string BolumAdi { get; set; } = "";
    public string? Aciklama { get; set; }
    public string? Telefon { get; set; }
    public int? KatNo { get; set; }
    public bool AktifMi { get; set; } = true;
}

public class Hasta
{
    public int HastaID { get; set; }

    [Required(ErrorMessage = "TC kimlik no zorunlu")]
    [RegularExpression(@"^\d{11}$", ErrorMessage = "TC kimlik no 11 rakam olmalı")]
    [Display(Name = "TC Kimlik No")]
    public string TCNo { get; set; } = "";

    [Required(ErrorMessage = "Ad zorunlu"), StringLength(50)]
    public string Ad { get; set; } = "";

    [Required(ErrorMessage = "Soyad zorunlu"), StringLength(50)]
    public string Soyad { get; set; } = "";

    [Required(ErrorMessage = "Doğum tarihi zorunlu")]
    [Display(Name = "Doğum Tarihi")]
    public DateOnly DogumTarihi { get; set; }

    [Required(ErrorMessage = "Cinsiyet seçin")]
    [RegularExpression("^[EK]$")]
    public string Cinsiyet { get; set; } = "";

    [Phone] public string? Telefon { get; set; }
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta girin")] public string? Eposta { get; set; }
    public string? Adres { get; set; }

    [Display(Name = "Kan Grubu")]
    public string? KanGrubu { get; set; }

    [Display(Name = "Acil Durum Telefonu")]
    public string? AcilDurumTelefon { get; set; }

    [Display(Name = "Sosyal Güvence")]
    public string? SosyalGuvence { get; set; }

    public DateTime KayitTarihi { get; set; } = DateTime.Now;
    public bool AktifMi { get; set; } = true;

    public string AdSoyad => $"{Ad} {Soyad}";
    public int Yas => DateTime.Today.Year - DogumTarihi.Year -
        (DateOnly.FromDateTime(DateTime.Today) < DogumTarihi.AddYears(DateTime.Today.Year - DogumTarihi.Year) ? 1 : 0);
}

// PERSONEL tablosu
public class Personel
{
    public int PersonelID { get; set; }
    public int BolumID { get; set; }
    public string TCNo { get; set; } = "";
    public string Ad { get; set; } = "";
    public string Soyad { get; set; } = "";
    public string Gorev { get; set; } = "";
    public string? Telefon { get; set; }
    public string? Eposta { get; set; }
    public DateOnly? IseBaslamaTarihi { get; set; }
    public bool AktifMi { get; set; } = true;
}

// DOKTOR tablosu (ad, soyad, bölüm PERSONEL'de)
public class DoktorKaydi
{
    public int DoktorID { get; set; }
    public int PersonelID { get; set; }
    public string DiplomaNo { get; set; } = "";
    public string Unvan { get; set; } = "";
    public string UzmanlikAlani { get; set; } = "";
}

// Ekran modeli: DOKTOR + PERSONEL birleşimi (tablo değil, sorguyla doldurulur)
public class Doktor
{
    public int DoktorID { get; set; }
    public int PersonelID { get; set; }
    public string Ad { get; set; } = "";
    public string Soyad { get; set; } = "";
    public string Unvan { get; set; } = "";
    public string UzmanlikAlani { get; set; } = "";
    public string DiplomaNo { get; set; } = "";
    public int BolumID { get; set; }
    public string? Telefon { get; set; }
    public string? Eposta { get; set; }
    public bool AktifMi { get; set; } = true;

    public string TamAd => $"{Unvan} {Ad} {Soyad}";
}

public class Randevu
{
    public int RandevuID { get; set; }

    [Required(ErrorMessage = "Hasta seçin")]
    [Display(Name = "Hasta")]
    public int HastaID { get; set; }

    [Required(ErrorMessage = "Doktor seçin")]
    [Display(Name = "Doktor")]
    public int DoktorID { get; set; }

    [Required(ErrorMessage = "Tarih seçin")]
    [Display(Name = "Tarih")]
    public DateOnly RandevuTarihi { get; set; }

    [Required(ErrorMessage = "Saat seçin")]
    [Display(Name = "Saat")]
    public TimeOnly RandevuSaati { get; set; }

    [Display(Name = "Randevu Türü")]
    public string RandevuTuru { get; set; } = "Muayene";

    public string Durum { get; set; } = "Planlandi";
    public string? Notlar { get; set; }
    public int KullaniciID { get; set; } // kaydı giren KULLANICI
}

public class Muayene
{
    public int MuayeneID { get; set; }
    public int RandevuID { get; set; }
    public DateTime MuayeneTarihi { get; set; }
    public string Durum { get; set; } = "Bekliyor";
    public string? Sikayet { get; set; }
    public string? Bulgular { get; set; }
    public int? OncekiMuayeneID { get; set; }
    [NotMapped] public List<string> Tanilar { get; set; } = new(); // MUAYENE_TANI → TANI
}

public class Recete
{
    public int ReceteID { get; set; }
    public int MuayeneID { get; set; }
    public string ReceteNo { get; set; } = "";
    public string ReceteTuru { get; set; } = "Normal";
    public DateOnly ReceteTarihi { get; set; }
    [NotMapped] public List<ReceteDetay> Ilaclar { get; set; } = new(); // RECETE_DETAY
}

public class ReceteDetay
{
    public int ReceteDetayID { get; set; }
    public int ReceteID { get; set; }
    public int IlacID { get; set; }
    [NotMapped] public string IlacAdi { get; set; } = ""; // ILAC
    public string Doz { get; set; } = "";
    public int GunlukKullanim { get; set; }
    public int KullanimGunu { get; set; }
    public int KutuAdedi { get; set; } = 1;
}

public class LabTesti
{
    public int TestID { get; set; }
    public string TestAdi { get; set; } = "";
    public string TestTuru { get; set; } = "";
    public decimal Ucret { get; set; }
}

public class LabTalebi
{
    public int TalepID { get; set; }
    public int TestID { get; set; }
    public int MuayeneID { get; set; }
    public DateTime TalepTarihi { get; set; }
    public string Durum { get; set; } = "Beklemede";
    [NotMapped] public string? SonucDegeri { get; set; } // LAB_SONUCU
}

public class Oda
{
    public int OdaID { get; set; }
    public string OdaNo { get; set; } = "";
    public int Kapasite { get; set; }
    public string Durum { get; set; } = "Musait";
    public string OdaTuru { get; set; } = "Normal";
    public decimal GunlukUcret { get; set; }
}

public class Yatis
{
    public int YatisID { get; set; }
    public int HastaID { get; set; }
    public int DoktorID { get; set; }
    public int OdaID { get; set; }
    public DateOnly YatisTarihi { get; set; }
    public DateOnly? TaburcuTarihi { get; set; }
}

public class Fatura
{
    public int FaturaID { get; set; }
    public int HastaID { get; set; }
    public string FaturaNo { get; set; } = "";
    public DateOnly FaturaTarihi { get; set; }
    public string Durum { get; set; } = "Bekliyor";
    public decimal ToplamTutar { get; set; }
    public decimal SgkPayi { get; set; }
    public decimal HastaPayi { get; set; }
}

public class Ilac
{
    public int IlacID { get; set; }
    public string IlacAdi { get; set; } = "";
    public string? EtkenMadde { get; set; }
    public string? Form { get; set; }
    public string? KullanimAmaci { get; set; }
    public string? YanEtkiler { get; set; }
    public bool AktifMi { get; set; } = true;
    public string? ReceteTuru { get; set; }
}

public class Tani
{
    public int TaniID { get; set; }
    public string TaniKodu { get; set; } = "";
    public string TaniAdi { get; set; } = "";
    public string? Aciklama { get; set; }
}

// MUAYENE_TANI: muayene ile tanı arasındaki çoka-çok tablo
public class MuayeneTani
{
    public int MuayeneID { get; set; }
    public int TaniID { get; set; }
    public string TaniTuru { get; set; } = "";
}

public class LabSonucu
{
    public int SonucID { get; set; }
    public int TalepID { get; set; }
    public DateTime SonucTarihi { get; set; }
    public string SonucDegeri { get; set; } = "";
    public string? Aciklama { get; set; }
}

// KULLANICI: sisteme giriş yapan personel. Şifre açık değil, PBKDF2 özeti (hash) olarak saklanır.
public class Kullanici
{
    public int KullaniciID { get; set; }
    public int PersonelID { get; set; }
    public string KullaniciAdi { get; set; } = "";
    public string SifreHash { get; set; } = "";
    public bool AktifMi { get; set; } = true;
    public DateTime OlusturmaTarihi { get; set; } = DateTime.Now;
    public DateTime? SonGirisTarihi { get; set; }
    public int RolID { get; set; }
}

public class Rol
{
    public int RolID { get; set; }
    public string RolAdi { get; set; } = "";
    public string? Aciklama { get; set; }
}

// KULLANICI_YETKI: kullanıcı bazlı tablo yetkisi (ödev madde 6)
public class KullaniciYetki
{
    public int YetkiID { get; set; }
    public int KullaniciID { get; set; }
    public string TabloAdi { get; set; } = "";
    public bool Okuma { get; set; }
    public bool Ekleme { get; set; }
    public bool Guncelleme { get; set; }
    public bool Silme { get; set; }
}

public class Ameliyat
{
    public int AmeliyatID { get; set; }
    public int YatisID { get; set; }
    public int OdaID { get; set; }
    public string AmeliyatAdi { get; set; } = "";
    public DateTime AmeliyatTarihi { get; set; }
    public int Sure { get; set; }
    public string Durum { get; set; } = "Planlandi";
    public decimal Ucret { get; set; }
    public string? Notlar { get; set; }
}

// AMELIYAT_DOKTOR: ameliyat ile doktor arasındaki çoka-çok tablo
public class AmeliyatDoktor
{
    public int AmeliyatID { get; set; }
    public int DoktorID { get; set; }
    public string Gorev { get; set; } = "";
}

// FATURA_DETAY: faturanın kalemleri. Her satır tam olarak bir hizmete bağlı
// (lab talebi, yatış, muayene veya ameliyat; CHECK kısıtı). Tutar = Adet × BirimFiyat (SQL hesaplar).
public class FaturaDetay
{
    public int FaturaDetayID { get; set; }
    public int FaturaID { get; set; }
    public int? TalepID { get; set; }
    public int? YatisID { get; set; }
    public int? MuayeneID { get; set; }
    public int? AmeliyatID { get; set; }
    public int Adet { get; set; } = 1;
    public decimal BirimFiyat { get; set; }
    public string? Aciklama { get; set; }
    public decimal? Tutar { get; set; }

    [NotMapped] public string Tur => TalepID != null ? "Laboratuvar" : YatisID != null ? "Yatış"
        : MuayeneID != null ? "Muayene" : AmeliyatID != null ? "Ameliyat" : "-";
}

public class Odeme
{
    public int OdemeID { get; set; }
    public DateTime OdemeTarihi { get; set; } = DateTime.Now;
    public string OdemeYontemi { get; set; } = "Nakit";
    public decimal Tutar { get; set; }
    public int FaturaID { get; set; }
}
