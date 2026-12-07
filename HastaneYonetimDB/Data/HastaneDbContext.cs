using HastaneYonetimDB.Models;
using Microsoft.EntityFrameworkCore;

namespace HastaneYonetimDB.Data;

// Meltem'in HastaneYonetimDB veritabanına bağlantı (Entity Framework Core).
// Her sınıf, aynı adlı SQL tablosuna eşlenir. Tablo yapısı SQL'de tanımlı;
// buradan tablo oluşturulmaz (migration yok), sadece okunur/yazılır.
public class HastaneDbContext(DbContextOptions<HastaneDbContext> options) : DbContext(options)
{
    public DbSet<Bolum> Bolumler => Set<Bolum>();
    public DbSet<Personel> Personeller => Set<Personel>();
    public DbSet<DoktorKaydi> Doktorlar => Set<DoktorKaydi>();
    public DbSet<Hasta> Hastalar => Set<Hasta>();
    public DbSet<Randevu> Randevular => Set<Randevu>();
    public DbSet<Muayene> Muayeneler => Set<Muayene>();
    public DbSet<Tani> Tanilar => Set<Tani>();
    public DbSet<MuayeneTani> MuayeneTanilari => Set<MuayeneTani>();
    public DbSet<Recete> Receteler => Set<Recete>();
    public DbSet<ReceteDetay> ReceteDetaylari => Set<ReceteDetay>();
    public DbSet<Ilac> Ilaclar => Set<Ilac>();
    public DbSet<LabTesti> LabTestleri => Set<LabTesti>();
    public DbSet<LabTalebi> LabTalepleri => Set<LabTalebi>();
    public DbSet<LabSonucu> LabSonuclari => Set<LabSonucu>();
    public DbSet<Oda> Odalar => Set<Oda>();
    public DbSet<Yatis> Yatislar => Set<Yatis>();
    public DbSet<Fatura> Faturalar => Set<Fatura>();
    public DbSet<Kullanici> Kullanicilar => Set<Kullanici>();
    public DbSet<Rol> Roller => Set<Rol>();
    public DbSet<KullaniciYetki> KullaniciYetkileri => Set<KullaniciYetki>();
    public DbSet<Ameliyat> Ameliyatlar => Set<Ameliyat>();
    public DbSet<AmeliyatDoktor> AmeliyatDoktorlari => Set<AmeliyatDoktor>();
    public DbSet<FaturaDetay> FaturaDetaylari => Set<FaturaDetay>();
    public DbSet<Odeme> Odemeler => Set<Odeme>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        mb.Entity<Bolum>().ToTable("BOLUM").HasKey(x => x.BolumID);
        mb.Entity<Personel>().ToTable("PERSONEL").HasKey(x => x.PersonelID);
        mb.Entity<DoktorKaydi>().ToTable("DOKTOR").HasKey(x => x.DoktorID);
        mb.Entity<Hasta>().ToTable("HASTA").HasKey(x => x.HastaID);
        mb.Entity<Randevu>().ToTable("RANDEVU").HasKey(x => x.RandevuID);
        mb.Entity<Muayene>().ToTable("MUAYENE").HasKey(x => x.MuayeneID);
        mb.Entity<Tani>().ToTable("TANI").HasKey(x => x.TaniID);
        mb.Entity<MuayeneTani>().ToTable("MUAYENE_TANI").HasKey(x => new { x.MuayeneID, x.TaniID });
        mb.Entity<Recete>().ToTable("RECETE").HasKey(x => x.ReceteID);
        mb.Entity<ReceteDetay>().ToTable("RECETE_DETAY").HasKey(x => x.ReceteDetayID);
        mb.Entity<Ilac>().ToTable("ILAC").HasKey(x => x.IlacID);
        mb.Entity<LabTesti>().ToTable("LAB_TESTI").HasKey(x => x.TestID);
        mb.Entity<LabTalebi>().ToTable("LAB_TALEBI").HasKey(x => x.TalepID);
        mb.Entity<LabSonucu>().ToTable("LAB_SONUCU").HasKey(x => x.SonucID);
        mb.Entity<Oda>().ToTable("ODA").HasKey(x => x.OdaID);
        mb.Entity<Yatis>().ToTable("YATIS").HasKey(x => x.YatisID);
        mb.Entity<Fatura>().ToTable("FATURA").HasKey(x => x.FaturaID);
        mb.Entity<Kullanici>().ToTable("KULLANICI").HasKey(x => x.KullaniciID);
        mb.Entity<Rol>().ToTable("ROL").HasKey(x => x.RolID);
        mb.Entity<KullaniciYetki>().ToTable("KULLANICI_YETKI").HasKey(x => x.YetkiID);
        mb.Entity<Ameliyat>().ToTable("AMELIYAT").HasKey(x => x.AmeliyatID);
        mb.Entity<AmeliyatDoktor>().ToTable("AMELIYAT_DOKTOR").HasKey(x => new { x.AmeliyatID, x.DoktorID });
        mb.Entity<FaturaDetay>().ToTable("FATURA_DETAY").HasKey(x => x.FaturaDetayID);
        mb.Entity<Odeme>().ToTable("ODEME").HasKey(x => x.OdemeID);
        // Tutar SQL'de hesaplanan sütun (Adet * BirimFiyat): EF yazmaz, yalnız okur
        mb.Entity<FaturaDetay>().Property(x => x.Tutar).HasComputedColumnSql("[Adet]*[BirimFiyat]").HasPrecision(21, 2);
        mb.Entity<FaturaDetay>().Property(x => x.BirimFiyat).HasPrecision(10, 2);
        mb.Entity<Odeme>().Property(x => x.Tutar).HasPrecision(10, 2);

        // Meltem tablolara trigger ekleyecek. EF Core trigger'lı tabloda kayıt eklerken
        // varsayılan OUTPUT yöntemiyle hata verir; bu ayar her tabloda bunu kapatır.
        foreach (var tur in mb.Model.GetEntityTypes())
            tur.UseSqlOutputClause(false);

        // decimal(10,2) sütunları
        mb.Entity<LabTesti>().Property(x => x.Ucret).HasPrecision(10, 2);
        mb.Entity<Oda>().Property(x => x.GunlukUcret).HasPrecision(10, 2);
        mb.Entity<Fatura>().Property(x => x.ToplamTutar).HasPrecision(10, 2);
        mb.Entity<Fatura>().Property(x => x.SgkPayi).HasPrecision(10, 2);
        mb.Entity<Fatura>().Property(x => x.HastaPayi).HasPrecision(10, 2);
        mb.Entity<Ameliyat>().Property(x => x.Ucret).HasPrecision(10, 2);
    }
}
