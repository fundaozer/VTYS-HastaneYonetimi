# VTYS - Hastane Yönetim Sistemi

ASP.NET Core MVC (.NET 10) ile yazılmış arayüz. SQL Server'daki `HastaneYonetimDB` veritabanına
Entity Framework Core 10 ile bağlanır. Veritabanı şeması ve ER diyagramı (`.drawio`) ekibin ortak tasarımıdır.

## Çalıştırma

1. `HastaneYonetimDB` veritabanını SQL Server'a yükleyin (ekipteki `.bak` yedeğinden).
2. `HastaneYonetimDB/appsettings.json` içindeki bağlantı cümlesini kendi bilgisayarınıza göre düzenleyin (aşağıya bakın).
3. Visual Studio'da `HastaneYonetimDB.slnx` dosyasını açıp çalıştırın, ya da:

```
cd HastaneYonetimDB
dotnet run
```

## Bağlantı cümlesi (önemli)

```json
"ConnectionStrings": {
  "HastaneDB": "Server=localhost;Database=HastaneYonetimDB;Trusted_Connection=True;TrustServerCertificate=True"
}
```

`Server=localhost`, SQL Server'ın varsayılan örneğine (MSSQLSERVER) göre yazıldı. Her bilgisayarda farklı olabilir:

- SQL Express kullanıyorsanız: `Server=localhost\SQLEXPRESS`
- Başka bir örnek adı varsa: `Server=BILGISAYARADI\ORNEKADI`
- Windows girişi yerine SQL kullanıcısıyla bağlanıyorsanız `Trusted_Connection=True` yerine `User Id=...;Password=...` yazın.
  **Şifreli bağlantı cümlesini repoya göndermeyin.**

## Giriş

- Roller: Yönetici (ROL: Admin), Doktor, Personel (ROL: Sekreter/Personel). Hasta girişi yoktur.
- Kullanıcılar `KULLANICI` tablosundan okunur. Şifre sütunu düz şifre değil, şu biçimde bir özet bekler:
  `PBKDF2$100000$<tuz base64>$<özet base64>` (PBKDF2-SHA256, 100.000 tur). Yöntem: `Services/Sifre.cs`.
  Tabloya SQL ile düz şifre yazılırsa giriş çalışmaz; backend aynı yöntemi kullanmalı.
- Veritabanında aktif Admin yokken geçici kurulum girişi açıktır: Yönetici + `admin` / `admin123`.
  İlk Admin hesabı açılınca bu giriş kendiliğinden kapanır.
- Giriş ekranında basit bir güvenlik sorusu vardır; 5 hatalı denemede hesap 5 dakika kilitlenir.
- Sayfa yetkileri `KULLANICI_YETKI` tablosundan okunur (Kullanıcılar → Yetkiler ekranı).

## Sayfalar

Hastalar, Randevular, Muayeneler (tanı), Reçeteler, Laboratuvar, Yatışlar, Faturalar (ödeme),
Doktorlar, Ameliyatlar, Personel, Bölümler, İlaçlar, Tanılar, Raporlar (Excel/PDF/CSV), Kullanıcılar ve Yetkiler,
Veri Aktarımı (CSV dışa/içe), Yedekleme (BACKUP/RESTORE).

## Raporlar

- Her rapor ekranda listelenir ve o anki hali **Excel (.xlsx)**, **PDF** veya **CSV** olarak indirilebilir
  (ClosedXML ve QuestPDF paketleri; `dotnet restore` ile gelir).
- **Ad / Soyad ile arama raporu** stored procedure ile çalışır: `sp_HastaAra` ve `sp_DoktorRandevuAra`.
  Veritabanında yoksa `SQL/2_rapor_prosedurleri.sql` betiğini bir kez çalıştırın (`CREATE OR ALTER`, veriyi değiştirmez).

## Yedekleme

- **Yedekle** butonu yedeği `sp_FullBackUp` prosedürüyle alır (her yedek ayrı dosya, açıklamasıyla).
  Prosedür veritabanında yoksa `SQL/3_yedekleme_proseduru.sql` betiğini bir kez çalıştırın.
  SSMS'ten parametresiz `EXEC sp_FullBackUp;` hocanın örneğindeki gibi `HastaneYonetimDBFull.bak` dosyasına yedek ekler.
- **Yedekten Dön** seçilen yedeği geri yükler; önce mevcut durumun güvenlik yedeği alınır.
  Aynı dosyada birden çok yedek varsa doğru olanı (`FILE = sıra`) seçer.
