using ClosedXML.Excel;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HastaneYonetimDB.Services;

// Ekranda listelenen raporu dosyaya kaydeder (ödev 4d): Excel (.xlsx) ve PDF.
// Excel için ClosedXML, PDF için QuestPDF (Community lisansı, ücretsiz) kullanılır.
public static class RaporDosyasi
{
    static RaporDosyasi() => QuestPDF.Settings.License = LicenseType.Community;

    public static byte[] Excel(string baslik, string altBaslik, string[] sutunlar, IEnumerable<object?[]> satirlar)
    {
        using var kitap = new XLWorkbook();
        var sayfa = kitap.Worksheets.Add(SayfaAdi(baslik));
        sayfa.Cell(1, 1).Value = baslik;
        sayfa.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(14);
        sayfa.Cell(2, 1).Value = altBaslik;
        sayfa.Cell(2, 1).Style.Font.SetItalic();

        for (int i = 0; i < sutunlar.Length; i++)
            sayfa.Cell(4, i + 1).Value = sutunlar[i];
        var baslikSatiri = sayfa.Range(4, 1, 4, sutunlar.Length);
        baslikSatiri.Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#E9ECEF"));

        int r = 5;
        foreach (var s in satirlar)
        {
            for (int i = 0; i < s.Length; i++)
            {
                var hucre = sayfa.Cell(r, i + 1);
                switch (s[i])
                {
                    case null or DBNull: break;
                    case int n: hucre.Value = n; break;
                    case long n: hucre.Value = n; break;
                    case decimal m: hucre.Value = m; hucre.Style.NumberFormat.Format = "#,##0.00"; break;
                    case double d: hucre.Value = d; break;
                    case DateTime t: hucre.Value = t; hucre.Style.DateFormat.Format = t.TimeOfDay == TimeSpan.Zero ? "dd.mm.yyyy" : "dd.mm.yyyy hh:mm"; break;
                    case DateOnly t: hucre.Value = t.ToDateTime(TimeOnly.MinValue); hucre.Style.DateFormat.Format = "dd.mm.yyyy"; break;
                    case bool b: hucre.Value = b ? "Evet" : "Hayır"; break;
                    default: hucre.Value = Metin(s[i]); break;
                }
            }
            r++;
        }
        if (r > 5) sayfa.Range(4, 1, r - 1, sutunlar.Length).Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetInsideBorder(XLBorderStyleValues.Hair);
        sayfa.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        kitap.SaveAs(ms);
        return ms.ToArray();
    }

    public static byte[] Pdf(string baslik, string altBaslik, string[] sutunlar, IEnumerable<object?[]> satirlar)
    {
        var liste = satirlar.ToList();
        bool yatay = sutunlar.Length > 5;
        return Document.Create(belge => belge.Page(sayfa =>
        {
            sayfa.Size(yatay ? PageSizes.A4.Landscape() : PageSizes.A4);
            sayfa.Margin(30);
            sayfa.DefaultTextStyle(x => x.FontSize(9));

            sayfa.Header().Column(c =>
            {
                c.Item().Text("Hastane Yönetim Sistemi").FontSize(9).FontColor(Colors.Grey.Darken1);
                c.Item().Text(baslik).FontSize(16).Bold();
                c.Item().PaddingBottom(8).Text(altBaslik).FontColor(Colors.Grey.Darken2);
            });

            sayfa.Content().Table(t =>
            {
                t.ColumnsDefinition(c => { foreach (var _ in sutunlar) c.RelativeColumn(); });
                t.Header(h =>
                {
                    foreach (var s in sutunlar)
                        h.Cell().Background(Colors.Grey.Lighten3).BorderBottom(1).Padding(4).Text(s).Bold();
                });
                if (liste.Count == 0)
                    t.Cell().ColumnSpan((uint)sutunlar.Length).Padding(6).AlignCenter().Text("Kayıt yok").FontColor(Colors.Grey.Darken1);
                foreach (var satir in liste)
                    foreach (var d in satir)
                    {
                        var hucre = t.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4);
                        (d is int or long or decimal or double ? hucre.AlignRight() : hucre).Text(Metin(d));
                    }
            });

            sayfa.Footer().Row(r =>
            {
                r.RelativeItem().Text($"Oluşturma: {DateTime.Now:dd.MM.yyyy HH:mm}").FontSize(8).FontColor(Colors.Grey.Darken1);
                r.RelativeItem().AlignRight().Text(x => { x.Span("Sayfa ").FontSize(8); x.CurrentPageNumber().FontSize(8); x.Span(" / ").FontSize(8); x.TotalPages().FontSize(8); });
            });
        })).GeneratePdf();
    }

    // Ekrandaki biçimle aynı: para tr-TR, tarih gg.aa.yyyy
    public static string Metin(object? d) => d switch
    {
        null or DBNull => "",
        decimal m => m.ToString("N2", Csv.Tr) + " ₺",
        DateTime t => t.TimeOfDay == TimeSpan.Zero ? t.ToString("dd.MM.yyyy") : t.ToString("dd.MM.yyyy HH:mm"),
        DateOnly t => t.ToString("dd.MM.yyyy"),
        TimeOnly t => t.ToString("HH:mm"),
        TimeSpan t => t.ToString(@"hh\:mm"),
        bool b => b ? "Evet" : "Hayır",
        IFormattable f => f.ToString(null, Csv.Tr),
        _ => d.ToString() ?? "",
    };

    // Excel sayfa adı en fazla 31 karakter ve : \ / ? * [ ] içeremez
    private static string SayfaAdi(string ad)
    {
        var temiz = new string(ad.Where(c => !":\\/?*[]".Contains(c)).ToArray());
        return temiz.Length > 31 ? temiz[..31] : temiz;
    }
}
