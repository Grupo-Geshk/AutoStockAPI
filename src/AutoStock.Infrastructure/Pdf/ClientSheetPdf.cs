using System.Globalization;
using AutoStock.Application.Abstractions;
using AutoStock.Application.Sales;
using AutoStock.Domain.Sales;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AutoStock.Infrastructure.Pdf;

/// <summary>
/// Factura o cotización en PDF con el formato de AutoClient: encabezado del negocio, cliente, tabla
/// Código · Cant. · Descripción · P. unit. · Total, totales con ITBMS y pie. Solo lleva la llave.
/// </summary>
public sealed class ClientSheetPdf : IPdfRenderer
{
    private static readonly CultureInfo Pa = CultureInfo.GetCultureInfo("es-PA");
    private const string Ink = "#1f2937";
    private const string Muted = "#6b7280";
    private const string Rule = "#d1d5db";

    static ClientSheetPdf() => QuestPDF.Settings.License = LicenseType.Community;

    public byte[] RenderClientSheet(ClientSheet s)
    {
        var title = s.Kind == DocKind.Factura ? "FACTURA" : "COTIZACIÓN";
        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.Letter);
            page.Margin(36);
            // Lato viene dentro de QuestPDF: el PDF sale igual en Windows y en Railway, sin depender de fuentes del sistema
            page.DefaultTextStyle(t => t.FontSize(9.5f).FontColor(Ink).FontFamily("Lato"));

            page.Header().Column(col =>
            {
                col.Item().Row(row =>
                {
                    row.RelativeItem().Column(b =>
                    {
                        b.Item().Text(s.Business.TradeName).FontSize(15).Bold();
                        b.Item().Text($"RUC {s.Business.Ruc}{(s.Business.Dv is null ? "" : $"  DV {s.Business.Dv}")}").FontColor(Muted);
                        b.Item().Text(s.Business.Activity).FontColor(Muted);
                        b.Item().Text($"{s.Business.Address}, {s.Business.District}").FontColor(Muted);
                        b.Item().Text($"Tel. {s.Business.Phone}").FontColor(Muted);
                    });
                    row.ConstantItem(190).AlignRight().Column(b =>
                    {
                        b.Item().AlignRight().Text(title).FontSize(15).Bold();
                        b.Item().AlignRight().Text($"N.º {s.Number}").Bold();
                        b.Item().AlignRight().Text($"Fecha: {s.Date:dd/MM/yyyy}");
                        if (s.ValidUntil is { } v) b.Item().AlignRight().Text($"Válida hasta: {v:dd/MM/yyyy}");
                        b.Item().AlignRight().Text(s.Credit ? "Condición: Crédito" : "Condición: Contado").FontColor(Muted);
                    });
                });
                col.Item().PaddingVertical(10).LineHorizontal(1).LineColor(Rule);
                col.Item().Row(row =>
                {
                    row.RelativeItem().Column(c =>
                    {
                        c.Item().Text("CLIENTE").FontSize(8).FontColor(Muted).Bold();
                        c.Item().Text(s.Client.Name).Bold();
                        if (s.Client.Doc is { } d) c.Item().Text($"RUC/Cédula: {d}");
                        if (s.Client.Address is { } a) c.Item().Text(a).FontColor(Muted);
                    });
                    if (s.Vehicle is { } veh)
                        row.ConstantItem(190).AlignRight().Column(c =>
                        {
                            c.Item().AlignRight().Text("VEHÍCULO").FontSize(8).FontColor(Muted).Bold();
                            c.Item().AlignRight().Text(veh);
                        });
                });
                col.Item().PaddingTop(12);
            });

            page.Content().Column(col =>
            {
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(62);
                        c.ConstantColumn(44);
                        c.RelativeColumn();
                        c.ConstantColumn(68);
                        c.ConstantColumn(72);
                    });
                    t.Header(h =>
                    {
                        foreach (var (label, right) in new[] { ("Código", false), ("Cant.", true), ("Descripción", false), ("P. unit.", true), ("Total", true) })
                        {
                            var cell = h.Cell().Background("#f3f4f6").BorderBottom(1).BorderColor(Rule).PaddingVertical(5).PaddingHorizontal(4);
                            (right ? cell.AlignRight() : cell).Text(label).Bold().FontSize(8.5f);
                        }
                    });
                    foreach (var l in s.Lines)
                    {
                        IContainer Cell() => t.Cell().BorderBottom(0.5f).BorderColor(Rule).PaddingVertical(4).PaddingHorizontal(4);
                        Cell().Text(l.Code);
                        Cell().AlignRight().Text(Qty(l.Qty));
                        Cell().Text(l.Description);
                        Cell().AlignRight().Text(Money(l.Price));
                        Cell().AlignRight().Text(Money(l.Total));
                    }
                });

                col.Item().PaddingTop(10).AlignRight().Width(220).Column(tot =>
                {
                    void Line(string label, string value, bool strong = false)
                    {
                        tot.Item().Row(r =>
                        {
                            var a = r.RelativeItem().Text(label);
                            var b = r.ConstantItem(90).AlignRight().Text(value);
                            if (strong) { a.Bold().FontSize(11); b.Bold().FontSize(11); }
                        });
                    }
                    Line("Subtotal", Money(s.Gross));
                    if (s.Discount > 0) Line("Descuento", "-" + Money(s.Discount));
                    Line($"ITBMS {s.ItbmsPct.ToString("0.##", Pa)}%", Money(s.Tax));
                    tot.Item().PaddingVertical(3).LineHorizontal(1).LineColor(Ink);
                    Line("TOTAL", Money(s.Total), strong: true);
                });

                if (!string.IsNullOrWhiteSpace(s.Notes))
                    col.Item().PaddingTop(16).Text(s.Notes).FontColor(Muted);

                if (s.Kind == DocKind.Factura)
                    col.Item().PaddingTop(48).Row(r =>
                    {
                        void Sign(string label) => r.RelativeItem().PaddingHorizontal(20).Column(c =>
                        {
                            c.Item().LineHorizontal(0.75f).LineColor(Ink);
                            c.Item().PaddingTop(3).AlignCenter().Text(label).FontSize(8.5f).FontColor(Muted);
                        });
                        Sign($"Atendió: {s.Seller}");
                        Sign("Recibido por");
                    });

                if (s.Kind == DocKind.Factura)
                    col.Item().PaddingTop(10).Text(s.FiscalCufe is { } cufe
                        ? $"CUFE: {cufe}"
                        : "Documento interno: la factura electrónica se emitirá cuando se configure el proveedor (PAC).").FontSize(8).FontColor(Muted);
            });

            page.Footer().Column(f =>
            {
                f.Item().LineHorizontal(0.5f).LineColor(Rule);
                f.Item().PaddingTop(4).Row(r =>
                {
                    r.RelativeItem().Text(s.Kind == DocKind.Factura ? $"{title} {s.Number}" : $"Atendido por: {s.Seller}").FontSize(8).FontColor(Muted);
                    r.RelativeItem().AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(x => x.FontSize(8).FontColor(Muted));
                        t.Span("Página ");
                        t.CurrentPageNumber();
                        t.Span(" de ");
                        t.TotalPages();
                    });
                });
            });
        })).GeneratePdf();
    }

    private static string Money(decimal v) => "B/. " + v.ToString("#,##0.00", Pa);
    private static string Qty(decimal v) => v.ToString(v == decimal.Truncate(v) ? "0" : "0.###", Pa);
}
