using HastaneYonetimDB.Data;
using HastaneYonetimDB.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HastaneYonetimDB.Controllers;

// Yönetim raporları. Tarih aralığına göre hesaplanır; her tablo CSV (Excel) olarak indirilebilir.
[Yetki(Tablolar.Randevu)]
public class RaporlarController(HastaneDbContext db, HastaneVeri veri) : Controller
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
    }

    public IActionResult Index(DateOnly? baslangic, DateOnly? bitis) => View(Hesapla(baslangic, bitis));

    // GET /Raporlar/Indir?rapor=gelir → CSV
    public IActionResult Indir(string rapor, DateOnly? baslangic, DateOnly? bitis)
    {
        var m = Hesapla(baslangic, bitis);
        if (!m.Tablolar.TryGetValue(rapor, out var t)) return NotFound();
        var dosya = $"rapor_{t.Ad}_{m.Baslangic:yyyyMMdd}-{m.Bitis:yyyyMMdd}.csv";
        return File(Csv.Olustur(t.Sutunlar, t.Satirlar), "text/csv; charset=utf-8", dosya);
    }

    private Model Hesapla(DateOnly? baslangic, DateOnly? bitis)
    {
        var bugun = DateOnly.FromDateTime(DateTime.Today);
        var m = new Model { Bitis = bitis ?? bugun, Baslangic = baslangic ?? bugun.AddDays(-90) };
        if (m.Baslangic > m.Bitis) (m.Baslangic, m.Bitis) = (m.Bitis, m.Baslangic);
        var bas = m.Baslangic.ToDateTime(TimeOnly.MinValue);
        var son = m.Bitis.ToDateTime(TimeOnly.MaxValue);

        var randevular = veri.Randevular.Where(r => r.RandevuTarihi >= m.Baslangic && r.RandevuTarihi <= m.Bitis).ToList();
        var muayeneler = veri.Muayeneler.Where(x => x.MuayeneTarihi >= bas && x.MuayeneTarihi <= son).ToList();
        var faturalar = veri.Faturalar.Where(f => f.Durum != "Iptal" && f.FaturaTarihi >= m.Baslangic && f.FaturaTarihi <= m.Bitis).ToList();
        var odemeler = db.Odemeler.AsNoTracking().Where(o => o.OdemeTarihi >= bas && o.OdemeTarihi <= son).ToList();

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
            veri.Bolumler.Select(b =>
            {
                var rb = randevular.Where(r => veri.DoktorBul(r.DoktorID)?.BolumID == b.BolumID).ToList();
                return new object?[] { b.BolumAdi, rb.Count, rb.Count(r => r.Durum == "Tamamlandi"), rb.Count(r => r.Durum == "Gelmedi"), rb.Count(r => r.Durum == "Iptal") };
            }).OrderByDescending(s => (int)s[1]!).ToList());

        // 2) Aylık gelir: fatura (kesilen) ve tahsilat (ödeme)
        var aylar = faturalar.Select(f => new DateOnly(f.FaturaTarihi.Year, f.FaturaTarihi.Month, 1))
            .Concat(odemeler.Select(o => new DateOnly(o.OdemeTarihi.Year, o.OdemeTarihi.Month, 1))).Distinct().OrderBy(a => a);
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
        m.Tablolar["doktor"] = new Tablo("doktor", "Doktor performansı", ["Doktor", "Bölüm", "Randevu", "Muayene", "Ameliyat", "Yatan hasta (şu an)"],
            veri.Doktorlar.Select(d => new object?[]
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
        m.Tablolar["oda"] = new Tablo("oda", "Oda türlerine göre doluluk", ["Oda türü", "Oda", "Yatak", "Dolu yatak", "Doluluk %"],
            veri.Odalar.Where(o => o.OdaTuru != "Ameliyathane").GroupBy(o => o.OdaTuru).Select(g =>
            {
                int yatak = g.Sum(o => o.Kapasite), dolu = g.Sum(o => aktif.GetValueOrDefault(o.OdaID));
                return new object?[] { Gorunum.OdaTuru(g.Key), g.Count(), yatak, dolu, yatak == 0 ? 0 : 100 * dolu / yatak };
            }).ToList());

        return m;
    }
}
