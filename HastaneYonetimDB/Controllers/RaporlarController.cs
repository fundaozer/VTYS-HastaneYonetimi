using HastaneYonetimDB.Data;
using HastaneYonetimDB.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace HastaneYonetimDB.Controllers;

// Yönetim raporları. Tarih aralığına göre hesaplanır; her tablo CSV (Excel) olarak indirilebilir.
[Yetki(Tablolar.Randevu)]
public class RaporlarController(HastaneDbContext db, HastaneVeri veri, YetkiServisi yetki) : Controller
{
    // Bir rapor tablosu: başlıklar + satırlar (ekranda tablo, indirmede CSV olur)
    public record Tablo(string Ad, string Baslik, string[] Sutunlar, List<object?[]> Satirlar);

    public class Model
    {
        public DateOnly Baslangic, Bitis;
        public int HastaSayisi, Randevu, Muayene, AktifYatis, ToplamYatak, YeniHasta;
        public decimal FaturaToplami, Tahsilat;
        public List<(string Durum, int Sayi)> RandevuDurumlari = new();
        public Dictionary<string, Tablo> Tablolar = new();
        // Ad/Soyad ile arama (stored procedure) raporu
        public string AramaTuru = "hasta-ara";
        public string? Ad, Soyad;
        public Tablo? Arama;
        // Doktor girişi: raporlar yalnız o doktorun hastaları ve kayıtlarıyla hesaplanır;
        // gelir ve oda doluluğu gibi hastane geneli raporlar gösterilmez.
        public bool Doktor;
        // Bölüm sekreteri: raporlar yalnız bu bölümün hastaları ve kayıtlarıyla hesaplanır (diğer roller: null).
        public string? Bolum;
        // Hastane geneli oda doluluğu yalnız süzgeçsiz (yönetici, personel) görünümde vardır
        public bool Suzgecli => Doktor || Bolum != null;
    }

    public IActionResult Index(DateOnly? baslangic, DateOnly? bitis, string? tur, string? ad, string? soyad)
    {
        var m = Hesapla(baslangic, bitis);
        m.AramaTuru = tur == "doktor-ara" ? "doktor-ara" : "hasta-ara";
        m.Ad = ad?.Trim(); m.Soyad = soyad?.Trim();
        if (tur != null) m.Arama = Ara(m.AramaTuru, m.Ad, m.Soyad, m.Baslangic, m.Bitis);
        return View(m);
    }

    // GET /Raporlar/AramaIndir?tur=hasta-ara&ad=Ali&bicim=pdf → SP raporunu dosyaya kaydet
    public IActionResult AramaIndir(string tur, string? ad, string? soyad, DateOnly? baslangic, DateOnly? bitis, string bicim = "xlsx")
    {
        var m = Hesapla(baslangic, bitis);
        tur = tur == "doktor-ara" ? "doktor-ara" : "hasta-ara";
        var t = Ara(tur, ad?.Trim(), soyad?.Trim(), m.Baslangic, m.Bitis);
        var kriter = $"Arama: Ad = \"{ad}\", Soyad = \"{soyad}\"" + (tur == "doktor-ara" ? $" · Dönem: {m.Baslangic:dd.MM.yyyy} – {m.Bitis:dd.MM.yyyy}" : "");
        return Dosya(t, kriter, $"rapor_{tur}_{DateTime.Now:yyyyMMdd-HHmm}", bicim);
    }

    // Ödev 4c: Ad/Soyad aramalı raporlar stored procedure ile (SQL/2_rapor_prosedurleri.sql)
    private Tablo Ara(string tur, string? ad, string? soyad, DateOnly baslangic, DateOnly bitis)
    {
        var (sp, baslik, sutunlar) = tur == "doktor-ara"
            ? ("sp_DoktorRandevuAra", "Doktora göre randevular",
               new[] { "Doktor", "Bölüm", "Tarih", "Saat", "Hasta", "TC No", "Tür", "Durum" })
            : ("sp_HastaAra", "Hasta arama",
               new[] { "No", "TC No", "Ad", "Soyad", "Yaş", "Telefon", "Sosyal güvence", "Randevu", "Muayene", "Son randevu", "Aktif" });

        var satirlar = new List<object?[]>();
        var baglanti = db.Database.GetDbConnection();
        var acikti = baglanti.State == System.Data.ConnectionState.Open;
        if (!acikti) baglanti.Open();
        try
        {
            using var komut = baglanti.CreateCommand();
            komut.CommandText = sp;
            komut.CommandType = System.Data.CommandType.StoredProcedure;
            komut.Parameters.Add(new SqlParameter("@Ad", (object?)NullIse(ad) ?? DBNull.Value));
            komut.Parameters.Add(new SqlParameter("@Soyad", (object?)NullIse(soyad) ?? DBNull.Value));
            if (sp == "sp_DoktorRandevuAra")
            {
                komut.Parameters.Add(new SqlParameter("@Baslangic", baslangic.ToDateTime(TimeOnly.MinValue)));
                komut.Parameters.Add(new SqlParameter("@Bitis", bitis.ToDateTime(TimeOnly.MinValue)));
            }
            using var okuyucu = komut.ExecuteReader();
            while (okuyucu.Read())
            {
                var satir = new object?[okuyucu.FieldCount];
                for (int i = 0; i < satir.Length; i++)
                    satir[i] = okuyucu.IsDBNull(i) ? null : okuyucu.GetValue(i) switch
                    {
                        string d when d == "Planlandi" || d == "Tamamlandi" || d == "Iptal" || d == "Gelmedi" => Gorunum.Durum(d).Yazi,
                        var d => d,
                    };
                satirlar.Add(satir);
            }
        }
        finally { if (!acikti) baglanti.Close(); }

        // Doktor: SP sonucundan yalnız kendi hastaları / kendi randevuları kalır
        if (yetki.DoktorID is int kendisi)
        {
            if (tur == "doktor-ara")
            {
                var dr = veri.DoktorBul(kendisi);
                var adi = dr == null ? "" : dr.Ad + " " + dr.Soyad;
                satirlar = satirlar.Where(s => Equals(s[0], adi)).ToList();
            }
            else satirlar = satirlar.Where(s => s[0] is int h && veri.Kendisinin(h)).ToList();
        }
        // Sekreter: yalnız bölümünün randevuları / hastaları kalır
        else if (yetki.Sekreter)
            satirlar = tur == "doktor-ara"
                ? satirlar.Where(s => Equals(s[1], yetki.BolumAdi)).ToList()
                : satirlar.Where(s => s[0] is int h && veri.Kendisinin(h)).ToList();
        return new Tablo(tur, baslik, sutunlar, satirlar);
    }

    private static string? NullIse(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    // GET /Raporlar/Indir?rapor=gelir&bicim=xlsx → ekrandaki rapor CSV, Excel (.xlsx) veya PDF olarak
    public IActionResult Indir(string rapor, DateOnly? baslangic, DateOnly? bitis, string bicim = "csv")
    {
        var m = Hesapla(baslangic, bitis);
        if (!m.Tablolar.TryGetValue(rapor, out var t)) return NotFound();
        return Dosya(t, $"Dönem: {m.Baslangic:dd.MM.yyyy} – {m.Bitis:dd.MM.yyyy}", $"rapor_{t.Ad}_{m.Baslangic:yyyyMMdd}-{m.Bitis:yyyyMMdd}", bicim);
    }

    // Rapor tablosunu istenen biçimde dosya olarak döndürür
    private IActionResult Dosya(Tablo t, string altBaslik, string ad, string bicim) => bicim switch
    {
        "xlsx" => File(RaporDosyasi.Excel(t.Baslik, altBaslik, t.Sutunlar, t.Satirlar),
                       "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", ad + ".xlsx"),
        "pdf" => File(RaporDosyasi.Pdf(t.Baslik, altBaslik, t.Sutunlar, t.Satirlar), "application/pdf", ad + ".pdf"),
        _ => File(Csv.Olustur(t.Sutunlar, t.Satirlar), "text/csv; charset=utf-8", ad + ".csv"),
    };

    private Model Hesapla(DateOnly? baslangic, DateOnly? bitis)
    {
        var bugun = DateOnly.FromDateTime(DateTime.Today);
        var m = new Model { Bitis = bitis ?? bugun, Baslangic = baslangic ?? bugun.AddDays(-90), Doktor = yetki.DoktorID != null,
            Bolum = yetki.Sekreter ? yetki.BolumAdi ?? "-" : null };
        // HastaneVeri doktor (sekreter) girişinde zaten yalnız o doktorun (bölümün) randevu, muayene, reçete, tahlil,
        // yatış ve hastalarını verir; aşağıdaki raporlar bu listelerden hesaplanır.
        var kendisi = yetki.DoktorID is int dId ? veri.DoktorBul(dId) : null;
        if (m.Baslangic > m.Bitis) (m.Baslangic, m.Bitis) = (m.Bitis, m.Baslangic);
        var bas = m.Baslangic.ToDateTime(TimeOnly.MinValue);
        var son = m.Bitis.ToDateTime(TimeOnly.MaxValue);

        var randevular = veri.Randevular.Where(r => r.RandevuTarihi >= m.Baslangic && r.RandevuTarihi <= m.Bitis).ToList();
        var muayeneler = veri.Muayeneler.Where(x => x.MuayeneTarihi >= bas && x.MuayeneTarihi <= son).ToList();
        var faturalar = veri.Faturalar.Where(f => f.Durum != "Iptal" && f.FaturaTarihi >= m.Baslangic && f.FaturaTarihi <= m.Bitis).ToList();
        var odemeler = db.Odemeler.AsNoTracking().Where(o => o.OdemeTarihi >= bas && o.OdemeTarihi <= son).ToList();
        if (m.Suzgecli)
        {
            var faturaIdleri = veri.Faturalar.Select(f => f.FaturaID).ToHashSet();
            odemeler = odemeler.Where(o => faturaIdleri.Contains(o.FaturaID)).ToList();
        }

        m.HastaSayisi = veri.Hastalar.Count(h => h.AktifMi);
        m.YeniHasta = veri.Hastalar.Count(h => h.KayitTarihi >= bas && h.KayitTarihi <= son);
        m.Randevu = randevular.Count;
        m.Muayene = muayeneler.Count;
        m.FaturaToplami = faturalar.Sum(f => f.ToplamTutar);
        m.Tahsilat = odemeler.Sum(o => o.Tutar);
        m.AktifYatis = veri.Yatislar.Count(y => y.TaburcuTarihi == null);
        m.ToplamYatak = veri.Odalar.Where(o => o.OdaTuru != "Ameliyathane").Sum(o => o.Kapasite);
        m.RandevuDurumlari = randevular.GroupBy(r => r.Durum).Select(g => (g.Key, g.Count())).OrderByDescending(x => x.Item2).ToList();

        // 1) Bölümlere göre randevu ve muayene
        m.Tablolar["bolum"] = new Tablo("bolum", "Bölümlere göre randevu", ["Bölüm", "Randevu", "Gelen (tamamlanan)", "Gelmedi", "İptal"],
            veri.Bolumler.Where(b => !m.Suzgecli || b.BolumID == (m.Doktor ? kendisi?.BolumID : yetki.SekreterBolumID)).Select(b =>
            {
                var rb = randevular.Where(r => veri.DoktorBul(r.DoktorID)?.BolumID == b.BolumID).ToList();
                return new object?[] { b.BolumAdi, rb.Count, rb.Count(r => r.Durum == "Tamamlandi"), rb.Count(r => r.Durum == "Gelmedi"), rb.Count(r => r.Durum == "Iptal") };
            }).OrderByDescending(s => (int)s[1]!).ToList());

        // 2) Aylık gelir: fatura (kesilen) ve tahsilat (ödeme)
        var aylar = faturalar.Select(f => new DateOnly(f.FaturaTarihi.Year, f.FaturaTarihi.Month, 1))
            .Concat(odemeler.Select(o => new DateOnly(o.OdemeTarihi.Year, o.OdemeTarihi.Month, 1))).Distinct().OrderBy(a => a);
        if (!m.Doktor)
        m.Tablolar["gelir"] = new Tablo("gelir", "Aylık gelir", ["Ay", "Fatura sayısı", "Toplam", "SGK payı", "Hasta payı", "Tahsil edilen"],
            aylar.Select(a =>
            {
                var fa = faturalar.Where(f => f.FaturaTarihi.Year == a.Year && f.FaturaTarihi.Month == a.Month).ToList();
                var od = odemeler.Where(o => o.OdemeTarihi.Year == a.Year && o.OdemeTarihi.Month == a.Month).Sum(o => o.Tutar);
                return new object?[] { a.ToString("MMMM yyyy", Csv.Tr), fa.Count, fa.Sum(f => f.ToplamTutar), fa.Sum(f => f.SgkPayi), fa.Sum(f => f.HastaPayi), od };
            }).ToList());

        // 3) Doktor performansı
        var ameliyatDr = (from ad in db.AmeliyatDoktorlari
                          join a in db.Ameliyatlar on ad.AmeliyatID equals a.AmeliyatID
                          where a.AmeliyatTarihi >= bas && a.AmeliyatTarihi <= son
                          select ad.DoktorID).ToList();
        m.Tablolar["doktor"] = new Tablo("doktor", m.Doktor ? "Performansım" : "Doktor performansı", ["Doktor", "Bölüm", "Randevu", "Muayene", "Ameliyat", "Yatan hasta (şu an)"],
            veri.GorunenDoktorlar.Where(d => !m.Doktor || d.DoktorID == kendisi?.DoktorID).Select(d => new object?[]
            {
                d.TamAd, veri.BolumAdi(d.BolumID),
                randevular.Count(r => r.DoktorID == d.DoktorID),
                muayeneler.Count(x => veri.RandevuBul(x.RandevuID)?.DoktorID == d.DoktorID),
                ameliyatDr.Count(x => x == d.DoktorID),
                veri.Yatislar.Count(y => y.DoktorID == d.DoktorID && y.TaburcuTarihi == null),
            }).OrderByDescending(s => (int)s[2]! + (int)s[3]! + (int)s[4]!).ToList());

        // 4) En sık konulan tanılar
        var muayeneIdleri = muayeneler.Select(x => x.MuayeneID).ToList();
        m.Tablolar["tani"] = new Tablo("tani", "En sık konulan tanılar", ["Kod", "Tanı", "Sayı"],
            (from mt in db.MuayeneTanilari
             join t in db.Tanilar on mt.TaniID equals t.TaniID
             where muayeneIdleri.Contains(mt.MuayeneID)
             group t by new { t.TaniKodu, t.TaniAdi } into g
             orderby g.Count() descending
             select new { g.Key.TaniKodu, g.Key.TaniAdi, Sayi = g.Count() }).Take(10).ToList()
             .Select(x => new object?[] { x.TaniKodu, x.TaniAdi, x.Sayi }).ToList());

        // 5) En çok reçete edilen ilaçlar
        var receteIdleri = veri.Receteler.Where(r => r.ReceteTarihi >= m.Baslangic && r.ReceteTarihi <= m.Bitis).Select(r => r.ReceteID).ToList();
        m.Tablolar["ilac"] = new Tablo("ilac", "En çok reçete edilen ilaçlar", ["İlaç", "Reçete sayısı", "Toplam kutu"],
            (from rd in db.ReceteDetaylari
             join i in db.Ilaclar on rd.IlacID equals i.IlacID
             where receteIdleri.Contains(rd.ReceteID)
             group rd by i.IlacAdi into g
             orderby g.Count() descending
             select new { Ad = g.Key, Sayi = g.Count(), Kutu = g.Sum(x => x.KutuAdedi) }).Take(10).ToList()
             .Select(x => new object?[] { x.Ad, x.Sayi, x.Kutu }).ToList());

        // 6) Laboratuvar testleri
        var talepler = veri.LabTalepleri.Where(t => t.TalepTarihi >= bas && t.TalepTarihi <= son && t.Durum != "Iptal").ToList();
        m.Tablolar["lab"] = new Tablo("lab", "Laboratuvar testleri", ["Test", "Tür", "İstenen", "Sonuçlanan", "Tutar"],
            veri.LabTestleri.Select(t =>
            {
                var tt = talepler.Where(x => x.TestID == t.TestID).ToList();
                return new object?[] { t.TestAdi, t.TestTuru, tt.Count, tt.Count(x => x.Durum == "Sonuclandi"), tt.Count * t.Ucret };
            }).Where(s => (int)s[2]! > 0).OrderByDescending(s => (int)s[2]!).ToList());

        // 7) Oda doluluğu (yatak bazında)
        var aktif = veri.Yatislar.Where(y => y.TaburcuTarihi == null).GroupBy(y => y.OdaID).ToDictionary(g => g.Key, g => g.Count());
        if (!m.Suzgecli)
        m.Tablolar["oda"] = new Tablo("oda", "Oda türlerine göre doluluk", ["Oda türü", "Oda", "Yatak", "Dolu yatak", "Doluluk %"],
            veri.Odalar.Where(o => o.OdaTuru != "Ameliyathane").GroupBy(o => o.OdaTuru).Select(g =>
            {
                int yatak = g.Sum(o => o.Kapasite), dolu = g.Sum(o => aktif.GetValueOrDefault(o.OdaID));
                return new object?[] { Gorunum.OdaTuru(g.Key), g.Count(), yatak, dolu, yatak == 0 ? 0 : 100 * dolu / yatak };
            }).ToList());

        return m;
    }
}
