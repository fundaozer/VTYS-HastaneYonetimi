/* =====================================================================
   3_yedekleme_proseduru.sql
   Ödev madde 9: "Yedekle" butonu yedeği bu prosedürle alır.
   Hocanın sp_FullBackUp örneğinin projeye uyarlanmış hali.

   - Parametresiz çağrı hocanın örneğiyle aynı çalışır:
       EXEC sp_FullBackUp;
     Yedek SQL Server'ın varsayılan yedek klasöründeki
     HastaneYonetimDBFull.bak dosyasına eklenir (NOINIT).
   - Uygulama her yedek için ayrı dosya adı ve açıklama verir:
       EXEC sp_FullBackUp @Dosya = N'...\HastaneYonetimDB_20261223_101500_ab12cd.bak',
                          @Ad = N'Sunum öncesi';
   Tekrar çalıştırmak zararsızdır (CREATE OR ALTER).
   ===================================================================== */
USE HastaneYonetimDB;
GO

CREATE OR ALTER PROC sp_FullBackUp
    @Dosya NVARCHAR(400) = N'HastaneYonetimDBFull.bak',
    @Ad    NVARCHAR(128) = N'HastaneYonetimDB-Full Database Backup'
AS
BEGIN
    SET NOCOUNT ON;
    BACKUP DATABASE [HastaneYonetimDB]
    TO DISK = @Dosya
    WITH NOFORMAT, NOINIT, NAME = @Ad,
         SKIP, NOREWIND, NOUNLOAD, CHECKSUM, STATS = 10;
END;
GO

-- Örnek: EXEC sp_FullBackUp;
