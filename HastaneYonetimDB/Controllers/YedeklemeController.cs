using HastaneYonetimDB.Data;
using HastaneYonetimDB.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace HastaneYonetimDB.Controllers;

// Veritabanı yedekleme ve geri yükleme (yalnız yönetici).
// Yedek, SQL Server'ın varsayılan yedek klasörüne .bak olarak alınır (BACKUP DATABASE).
// Geri yükleme yalnız bu sistemle alınmış yedeklerden yapılır; önce mevcut durumun güvenlik yedeği alınır.
[Authorize(Roles = Roller.Yonetici)]
public class YedeklemeController(HastaneDbContext db, IConfiguration ayar) : Controller
{
    public record Yedek(int SetID, string Ad, DateTime Tarih, decimal BoyutMB, string Dosya);

    private string VeritabaniAdi => new SqlConnectionStringBuilder(ayar.GetConnectionString("HastaneDB")).InitialCatalog;

    public IActionResult Index()
    {
        ViewBag.Veritabani = VeritabaniAdi;
        ViewBag.Klasor = Tek<string>("SELECT CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS nvarchar(400))");
        return View(Yedekler());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Al(string? aciklama)
    {
        try
        {
            var dosya = YedekAl(string.IsNullOrWhiteSpace(aciklama) ? "Elle alınan yedek" : aciklama.Trim());
            TempData["Mesaj"] = "Yedek alındı: " + dosya;
        }
        catch (SqlException ex) { TempData["Hata"] = "Yedek alınamadı: " + ex.Message; }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult GeriYukle(int setId, string onay)
    {
        var vt = VeritabaniAdi;
        var yedek = Yedekler().FirstOrDefault(y => y.SetID == setId);
        if (yedek == null) { TempData["Hata"] = "Yedek bulunamadı."; return RedirectToAction(nameof(Index)); }
        if (onay != vt) { TempData["Hata"] = $"Onay için veritabanı adını ({vt}) aynen yazın."; return RedirectToAction(nameof(Index)); }

        string guvenlik;
        try { guvenlik = YedekAl("Geri yükleme öncesi otomatik yedek"); }
        catch (SqlException ex) { TempData["Hata"] = "Güvenlik yedeği alınamadığı için geri yükleme yapılmadı: " + ex.Message; return RedirectToAction(nameof(Index)); }

        // Uygulamanın kendi bağlantıları da kapanmalı: master'a bağlanıp veritabanını tek kullanıcıya alırız
        var b = new SqlConnectionStringBuilder(ayar.GetConnectionString("HastaneDB")) { InitialCatalog = "master", Pooling = false };
        var ad = "[" + vt.Replace("]", "]]") + "]";
        using var baglanti = new SqlConnection(b.ConnectionString);
        baglanti.Open();
        try
        {
            Calistir(baglanti, $"ALTER DATABASE {ad} SET SINGLE_USER WITH ROLLBACK IMMEDIATE");
            Calistir(baglanti, "RESTORE DATABASE @vt FROM DISK = @dosya WITH REPLACE", ("@vt", vt), ("@dosya", yedek.Dosya));
            TempData["Mesaj"] = $"{yedek.Tarih:dd.MM.yyyy HH:mm} tarihli yedek geri yüklendi. Önceki durumun yedeği: {guvenlik}";
        }
        catch (SqlException ex)
        {
            TempData["Hata"] = "Geri yükleme başarısız: " + ex.Message;
        }
        finally
        {
            try { Calistir(baglanti, $"ALTER DATABASE {ad} SET MULTI_USER"); } catch (SqlException) { }
            SqlConnection.ClearAllPools();
        }
        return RedirectToAction(nameof(Index));
    }

    private string YedekAl(string aciklama)
    {
        var klasor = Tek<string>("SELECT CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS nvarchar(400))");
        // Dosya adı benzersiz olmalı: aynı saniyede iki yedek (ör. geri yükleme öncesi otomatik yedek)
        // eski dosyanın üzerine yazmasın. FORMAT yerine yeni dosya, mevcut dosyaya asla dokunulmaz.
        var dosya = Path.Combine(klasor, $"{VeritabaniAdi}_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..6]}.bak");
        db.Database.SetCommandTimeout(600);
        db.Database.ExecuteSqlRaw("BACKUP DATABASE @vt TO DISK = @dosya WITH NOINIT, CHECKSUM, NAME = @ad",
            new SqlParameter("@vt", VeritabaniAdi), new SqlParameter("@dosya", dosya), new SqlParameter("@ad", aciklama));
        return dosya;
    }

    // msdb'deki yedek geçmişi: yalnız bu veritabanının tam yedekleri
    private List<Yedek> Yedekler()
    {
        var liste = new List<Yedek>();
        var baglanti = (SqlConnection)db.Database.GetDbConnection();
        db.Database.OpenConnection();
        try
        {
            using var k = new SqlCommand(@"SELECT TOP 30 s.backup_set_id, ISNULL(s.name, ''), s.backup_finish_date,
                       CAST(s.backup_size / 1048576.0 AS decimal(10,2)), m.physical_device_name
                FROM msdb.dbo.backupset s JOIN msdb.dbo.backupmediafamily m ON m.media_set_id = s.media_set_id
                WHERE s.database_name = @vt AND s.type = 'D' AND m.device_type = 2
                ORDER BY s.backup_finish_date DESC", baglanti);
            k.Parameters.AddWithValue("@vt", VeritabaniAdi);
            using var r = k.ExecuteReader();
            while (r.Read()) liste.Add(new Yedek(r.GetInt32(0), r.GetString(1), r.GetDateTime(2), r.GetDecimal(3), r.GetString(4)));
        }
        finally { db.Database.CloseConnection(); }
        return liste;
    }

    private T Tek<T>(string sql)
    {
        var baglanti = db.Database.GetDbConnection();
        db.Database.OpenConnection();
        try
        {
            using var k = baglanti.CreateCommand();
            k.CommandText = sql;
            return (T)k.ExecuteScalar()!;
        }
        finally { db.Database.CloseConnection(); }
    }

    private static void Calistir(SqlConnection b, string sql, params (string Ad, object Deger)[] p)
    {
        using var k = new SqlCommand(sql, b) { CommandTimeout = 600 };
        foreach (var (ad, deger) in p) k.Parameters.AddWithValue(ad, deger);
        k.ExecuteNonQuery();
    }
}
