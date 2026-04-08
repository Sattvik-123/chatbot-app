using OfficeOpenXml;
using OfficeOpenXml.Style;
using iText.Kernel.Pdf;
using iText.Kernel.Colors;
using iText.Kernel.Font;
using iText.IO.Font.Constants;
using iText.Layout;
using iText.Layout.Element;
using iText.Layout.Properties;

namespace ETMS.Web.Controllers
{
    public class ReportGeneratorService
    {
        private readonly string _reportsPath;

        public ReportGeneratorService(IWebHostEnvironment env)
        {
            _reportsPath = Path.Combine(env.WebRootPath, "reports");
            Directory.CreateDirectory(_reportsPath);
        }

        public string GeneratePdf(
            string title,
            List<string> headers,
            List<List<string>> rows,
            Dictionary<string, string> summary)
        {
            var fileName = $"ETMS_{title.Replace(" ", "_")}" +
                           $"_{DateTime.Now:yyyyMMdd_HHmmss}.pdf";
            var filePath = Path.Combine(_reportsPath, fileName);

            var writer = new PdfWriter(filePath);
            var pdf = new PdfDocument(writer);
            var document = new Document(pdf);

            var boldFont = PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD);
            var regularFont = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
            var blueColor = new DeviceRgb(26, 86, 219);

            document.Add(
                new Paragraph("ETMS — " + title)
                .SetFont(boldFont)
                .SetFontSize(18)
                .SetFontColor(blueColor)
                .SetTextAlignment(TextAlignment.CENTER));

            document.Add(
                new Paragraph(
                    "Generated: " + DateTime.Now.ToString("dd MMM yyyy HH:mm"))
                .SetFont(regularFont)
                .SetFontSize(10)
                .SetFontColor(ColorConstants.GRAY)
                .SetTextAlignment(TextAlignment.CENTER));

            document.Add(new Paragraph(" "));

            if (summary.Any())
            {
                document.Add(
                    new Paragraph("Summary")
                    .SetFont(boldFont)
                    .SetFontSize(13));

                foreach (var item in summary)
                    document.Add(
                        new Paragraph($"• {item.Key}: {item.Value}")
                        .SetFont(regularFont)
                        .SetFontSize(11));

                document.Add(new Paragraph(" "));
            }

            if (rows.Any())
            {
                document.Add(
                    new Paragraph("Details")
                    .SetFont(boldFont)
                    .SetFontSize(13));

                var table = new Table(headers.Count)
                    .UseAllAvailableWidth();

                foreach (var h in headers)
                    table.AddHeaderCell(
                        new Cell()
                        .Add(new Paragraph(h).SetFont(boldFont))
                        .SetBackgroundColor(blueColor)
                        .SetFontColor(ColorConstants.WHITE));

                foreach (var row in rows)
                    foreach (var cell in row)
                        table.AddCell(
                            new Cell()
                            .Add(new Paragraph(cell ?? "")
                            .SetFont(regularFont)));

                document.Add(table);
            }

            document.Add(new Paragraph(" "));
            document.Add(
                new Paragraph("ETMS Platform · etms.company.com")
                .SetFont(regularFont)
                .SetFontSize(9)
                .SetFontColor(ColorConstants.GRAY)
                .SetTextAlignment(TextAlignment.CENTER));

            document.Close();
            return "/reports/" + fileName;
        }

        public string GenerateExcel(
            string title,
            List<string> headers,
            List<List<string>> rows,
            Dictionary<string, string> summary)
        {
            ExcelPackage.License.SetNonCommercialPersonal("ETMS");

            var fileName = $"ETMS_{title.Replace(" ", "_")}" +
                           $"_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx";
            var filePath = Path.Combine(_reportsPath, fileName);

            using var package = new ExcelPackage();

            var ws1 = package.Workbook.Worksheets.Add("Summary");
            ws1.Cells[1, 1].Value = "ETMS — " + title;
            ws1.Cells[1, 1].Style.Font.Size = 16;
            ws1.Cells[1, 1].Style.Font.Bold = true;
            ws1.Cells[2, 1].Value =
                "Generated: " + DateTime.Now.ToString("dd MMM yyyy HH:mm");

            int r = 4;
            ws1.Cells[r, 1].Value = "Metric";
            ws1.Cells[r, 2].Value = "Value";
            ws1.Cells[r, 1].Style.Font.Bold = true;
            ws1.Cells[r, 2].Style.Font.Bold = true;
            r++;

            foreach (var item in summary)
            {
                ws1.Cells[r, 1].Value = item.Key;
                ws1.Cells[r, 2].Value = item.Value;
                r++;
            }
            ws1.Columns.AutoFit();

            if (rows.Any())
            {
                var ws2 = package.Workbook.Worksheets.Add("Data");

                for (int col = 0; col < headers.Count; col++)
                {
                    ws2.Cells[1, col + 1].Value = headers[col];
                    ws2.Cells[1, col + 1].Style.Font.Bold = true;
                    ws2.Cells[1, col + 1].Style.Fill
                       .PatternType = ExcelFillStyle.Solid;
                    ws2.Cells[1, col + 1].Style.Fill
                       .BackgroundColor
                       .SetColor(System.Drawing.Color.FromArgb(26, 86, 219));
                    ws2.Cells[1, col + 1].Style.Font.Color
                       .SetColor(System.Drawing.Color.White);
                }

                for (int row = 0; row < rows.Count; row++)
                    for (int col = 0; col < rows[row].Count; col++)
                        ws2.Cells[row + 2, col + 1].Value =
                            rows[row][col] ?? "";

                ws2.Columns.AutoFit();
            }

            package.SaveAs(new FileInfo(filePath));
            return "/reports/" + fileName;
        }
    }
}
