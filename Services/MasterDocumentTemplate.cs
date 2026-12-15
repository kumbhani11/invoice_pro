using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using InvoicePro.Models;
using InvoicePro.Utils;
using System;
using System.Linq;

namespace InvoicePro.Services;

public class MasterDocumentTemplate : IDocument
{
    private readonly PrintDocumentModel _m;
    private string _copyLabel = "Original for Recipient";

    // The three copy labels printed on successive pages
    private static readonly string[] CopyLabels = {
        "Original for Recipient",
        "Duplicate for Transporter",
        "Triplicate for Supplier"
    };

    // Strip common prefixes the DummyDataStore already embeds
    private string RegdOff  => Strip(_m.Company.RegisteredOffice, "Regd.Off:", "Regd. Off:", "Regd Off:");
    private string SalesOff => Strip(_m.Company.SalesOffice,      "Sales Office:", "Sales Off:");
    private string Phone    => Strip(_m.Company.Phone,            "Ph.", "Ph ", "Phone:", "Phone ");

    private static string Strip(string value, params string[] prefixes)
    {
        var v = (value ?? "").Trim();
        foreach (var p in prefixes)
            if (v.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                return v.Substring(p.Length).Trim();
        return v;
    }

    public MasterDocumentTemplate(PrintDocumentModel model) => _m = model;

    public DocumentMetadata GetMetadata() => DocumentMetadata.Default;
    public DocumentSettings GetSettings() => DocumentSettings.Default;

    public void Compose(IDocumentContainer container)
    {
        foreach (var label in CopyLabels)
        {
            _copyLabel = label;
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.MarginHorizontal(13, Unit.Millimetre);
                page.MarginVertical(8,  Unit.Millimetre);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(8f).FontFamily("Noto Sans").FontColor("#000000"));
                page.Content().Element(ComposeAll);
            });
        }
    }

    private void ComposeAll(IContainer c)
    {
        c.Column(col =>
        {
            col.Item().Element(TitleRow);
            col.Item().PaddingTop(3).Element(CompanyAndMeta);
            col.Item().PaddingTop(4).Element(PartiesRow);
            col.Item().PaddingTop(3).Element(TransportStrip);
            col.Item().PaddingTop(4).Element(ProductTable);
            col.Item().PaddingTop(4).Element(GstAndSummary);
            col.Item().PaddingTop(3).Element(AmountInWords);
            col.Item().PaddingTop(5).Element(BottomSection);
        });
    }

    // ── 1. Title ──────────────────────────────────────────────────────────
    private void TitleRow(IContainer c)
    {
        c.Row(row =>
        {
            row.RelativeItem();
            row.RelativeItem().AlignCenter()
               .Text(_m.DocumentType == "TAX_INVOICE" ? "TAX INVOICE" : "CREDIT NOTE")
               .FontSize(14).Bold();
            row.RelativeItem().AlignRight()
               .Text(_copyLabel)
               .FontSize(7.5f).Italic();
        });
    }

    // ── 2. Company + Invoice Metadata ─────────────────────────────────────
    private void CompanyAndMeta(IContainer c)
    {
        c.BorderBottom(0.75f).BorderColor("#000000").PaddingBottom(4).Row(row =>
        {
            row.RelativeItem(3).Column(col =>
            {
                col.Item().Text(_m.Company.Name ?? "").FontSize(12).Bold();
                if (!string.IsNullOrWhiteSpace(RegdOff))
                    col.Item().PaddingTop(1).Text($"Regd. Off: {RegdOff}").FontSize(7.5f);
                if (!string.IsNullOrWhiteSpace(SalesOff))
                    col.Item().Text($"Sales Office: {SalesOff}").FontSize(7.5f);
                col.Item().PaddingTop(2).DefaultTextStyle(x => x.FontSize(8f)).Text(t =>
                {
                    if (!string.IsNullOrWhiteSpace(Phone))
                        t.Span($"Ph. {Phone}   ");
                    if (!string.IsNullOrWhiteSpace(_m.Company.GSTIN))
                    { t.Span("GSTIN: ").Bold(); t.Span(_m.Company.GSTIN).Bold(); }
                });
            });

            row.RelativeItem(2).Column(col =>
            {
                string numLabel = _m.DocumentType == "TAX_INVOICE" ? "INVOICE NO." : "CREDIT Note No.";

                void MRow(string lbl, string val, bool boldVal = false)
                {
                    col.Item().Row(r =>
                    {
                        r.ConstantItem(95).AlignRight().Text(lbl).FontSize(8f);
                        r.ConstantItem(8).AlignCenter().Text(":").FontSize(8f);
                        var vt = r.RelativeItem().AlignLeft().Text(val).FontSize(boldVal ? 10f : 8f);
                        if (boldVal) vt.Bold();
                    });
                }

                MRow(numLabel, _m.DocumentNumber, boldVal: true);
                MRow("DATE",       _m.DocumentDate);
                if (_m.DocumentType == "CREDIT_NOTE" && !string.IsNullOrWhiteSpace(_m.OriginalInvoiceNumber))
                    MRow("Original Inv No.", _m.OriginalInvoiceNumber);
                MRow("State",      _m.Company.State);
                MRow("State Code", _m.Company.StateCode);
            });
        });
    }

    // ── 3. Bill To / Supply To ────────────────────────────────────────────
    private void PartiesRow(IContainer c)
    {
        string billLabel = _m.DocumentType == "TAX_INVOICE" ? "Bill to party" : "Debit to";

        c.BorderBottom(0.75f).BorderColor("#000000").PaddingBottom(4).Row(row =>
        {
            row.RelativeItem().Column(col =>
            {
                col.Item().Row(r =>
                {
                    r.ConstantItem(68).Text(billLabel + " :").FontSize(8f).Medium();
                    r.RelativeItem().Text(_m.Customer.Name).FontSize(9.5f).Bold();
                });
                col.Item().PaddingLeft(68).Text(_m.Customer.Address).FontSize(8f);
                col.Item().PaddingLeft(68).PaddingTop(2).Row(r =>
                {
                    r.ConstantItem(32).Text("GSTIN").FontSize(8f).Medium();
                    r.ConstantItem(8).Text(":").FontSize(8f);
                    r.RelativeItem().Text(_m.Customer.GSTIN).FontSize(8f);
                });
                col.Item().PaddingLeft(68).Row(r =>
                {
                    r.ConstantItem(32).Text("State").FontSize(8f).Medium();
                    r.ConstantItem(8).Text(":").FontSize(8f);
                    r.RelativeItem().Text(_m.Customer.State).FontSize(8f);
                    r.ConstantItem(55).Text("State Code:").FontSize(8f).Medium();
                    r.ConstantItem(20).Text(_m.Customer.StateCode).FontSize(8f);
                });
            });

            row.ConstantItem(1).Background("#AAAAAA");

            row.RelativeItem().PaddingLeft(6).Column(col =>
            {
                col.Item().Row(r =>
                {
                    r.ConstantItem(68).Text("Supply to party :").FontSize(8f).Medium();
                    r.RelativeItem().Text(_m.Supply.Name).FontSize(9.5f).Bold();
                });
                col.Item().PaddingLeft(68).Text(_m.Supply.Address).FontSize(8f);
                col.Item().PaddingLeft(68).PaddingTop(2).Row(r =>
                {
                    r.ConstantItem(32).Text("GSTIN").FontSize(8f).Medium();
                    r.ConstantItem(8).Text(":").FontSize(8f);
                    r.RelativeItem().Text(_m.Supply.GSTIN).FontSize(8f);
                });
                col.Item().PaddingLeft(68).Row(r =>
                {
                    r.ConstantItem(32).Text("State").FontSize(8f).Medium();
                    r.ConstantItem(8).Text(":").FontSize(8f);
                    r.RelativeItem().Text(_m.Supply.State).FontSize(8f);
                    r.ConstantItem(55).Text("State Code:").FontSize(8f).Medium();
                    r.ConstantItem(20).Text(_m.Supply.StateCode).FontSize(8f);
                });
            });
        });
    }

    // ── 4. Transport strip ────────────────────────────────────────────────
    private void TransportStrip(IContainer c)
    {
        c.BorderBottom(0.75f).BorderColor("#000000").PaddingVertical(4).Row(row =>
        {
            void Cell(string label, string value, bool last = false)
            {
                row.RelativeItem().Row(r =>
                {
                    r.AutoItem().Text(label + ": ").FontSize(8f).Medium();
                    r.RelativeItem().Text(value).FontSize(8f).Bold();
                });
                if (!last) row.ConstantItem(1).Background("#AAAAAA");
            }
            Cell("Reverse Charge", _m.ReverseCharge ? "Yes" : "No");
            Cell("Transport",      _m.Transport);
            Cell("Date of Supply", _m.DateOfSupply);
            Cell("Place of Supply", _m.PlaceOfSupply, last: true);
        });
    }

    // ── 5. Product table ──────────────────────────────────────────────────
    private void ProductTable(IContainer c)
    {
        // Minimum rows = max(actual items, 6) — enough for visual weight, won't overflow
        int minRows = Math.Max(_m.Items.Count, 6);

        c.Table(table =>
        {
            table.ColumnsDefinition(cd =>
            {
                cd.ConstantColumn(30);    // S.No — wide enough for "1" centered
                cd.RelativeColumn(4.5f);  // Description
                cd.RelativeColumn(1.6f);  // FIT/DESIGN
                cd.RelativeColumn(1.4f);  // SIZE
                cd.RelativeColumn(1.4f);  // HSN
                cd.RelativeColumn(1.2f);  // QTY
                cd.RelativeColumn(1.2f);  // UOM
                cd.RelativeColumn(1.8f);  // Rate
                cd.RelativeColumn(2.2f);  // Amount — wider so "AMOUNT RS." fits
            });

            table.Header(h =>
            {
                void Hdr(string text, bool right = false, bool left = false)
                {
                    var cell = h.Cell()
                        .Border(0.5f).BorderColor("#000000")
                        .Background("#F5F5F5")
                        .PaddingVertical(5).PaddingHorizontal(3);
                    var tb = right ? cell.AlignRight().Text(text)
                           : left  ? cell.AlignLeft().Text(text)
                           :         cell.AlignCenter().Text(text);
                    tb.FontSize(8f).SemiBold();
                }
                Hdr("S.No");
                Hdr("Product Description", left: true);
                Hdr(_m.ProductAttributeLabel);
                Hdr("SIZE");
                Hdr("HSN");
                Hdr("QTY");
                Hdr("UOM");
                Hdr("Rate", right: true);
                Hdr("AMOUNT RS.", right: true);
            });

            int sno = 1;
            for (int i = 0; i < minRows; i++)
            {
                var item    = i < _m.Items.Count ? _m.Items[i] : null;
                bool isLast = i == minRows - 1;
                float bw    = isLast ? 0.75f : 0.3f;
                string bc   = isLast ? "#000000" : "#CCCCCC";

                void DC(string txt, bool right = false, bool left = false, bool bold = false)
                {
                    var cell = table.Cell()
                        .BorderBottom(bw).BorderColor(bc)
                        .PaddingVertical(6).PaddingHorizontal(2);
                    var tb = right ? cell.AlignRight().Text(txt)
                           : left  ? cell.AlignLeft().Text(txt)
                           :         cell.AlignCenter().Text(txt);
                    tb.FontSize(8.5f);
                    if (bold) tb.SemiBold();
                }

                DC(item != null ? sno++.ToString() : "");
                table.Cell().BorderBottom(bw).BorderColor(bc)
                    .PaddingVertical(6).PaddingHorizontal(2)
                    .AlignLeft().Text(item?.ProductDescription ?? "").FontSize(8.5f);
                DC(item?.ProductAttribute ?? "");
                DC(item?.Size ?? "");
                DC(item?.HSN  ?? "");
                DC(item != null ? item.Quantity.ToString("0.##") : "");
                DC(item?.UOM  ?? "");
                DC(item != null ? item.Rate.ToString("F2")   : "", right: true);
                DC(item != null ? item.Amount.ToString("F2") : "", right: true, bold: item != null);
            }

            // Total row
            decimal tQty = _m.Items.Sum(x => x.Quantity);
            decimal tAmt = _m.Items.Sum(x => x.Amount);

            table.Cell().ColumnSpan(5)
                .BorderTop(0.75f).BorderColor("#000000").PaddingVertical(4).PaddingHorizontal(2)
                .AlignCenter().Text("Total").FontSize(9f).Bold();
            table.Cell()
                .BorderTop(0.75f).BorderColor("#000000").PaddingVertical(4).PaddingHorizontal(2)
                .AlignCenter().Text(tQty.ToString("0.##")).FontSize(9f).Bold();
            table.Cell().BorderTop(0.75f).BorderColor("#000000").PaddingVertical(4).Text("");
            table.Cell().BorderTop(0.75f).BorderColor("#000000").PaddingVertical(4).Text("");
            table.Cell()
                .BorderTop(0.75f).BorderColor("#000000").PaddingVertical(4).PaddingHorizontal(2)
                .AlignRight().Text(tAmt.ToString("F2")).FontSize(9f).Bold();
        });
    }

    // ── 6. GST table + Amounts summary ────────────────────────────────────
    private void GstAndSummary(IContainer c)
    {
        c.Row(row =>
        {
            // GST table — left ~55%
            row.RelativeItem(55).Table(t =>
            {
                t.ColumnsDefinition(cd =>
                {
                    cd.RelativeColumn(2.2f);
                    cd.RelativeColumn(1.1f); cd.RelativeColumn(1.6f);
                    cd.RelativeColumn(1.1f); cd.RelativeColumn(1.6f);
                    cd.RelativeColumn(1.1f); cd.RelativeColumn(1.6f);
                });

                void GH(string txt, int span = 1)
                {
                    t.Cell().ColumnSpan((uint)span)
                        .Border(0.5f).BorderColor("#000000").Background("#F5F5F5")
                        .Padding(3).AlignCenter().Text(txt).FontSize(8f).SemiBold();
                }

                GH("TAX HEAD"); GH("CGST", 2); GH("SGST", 2); GH("IGST", 2);
                GH(""); GH("%"); GH("Amount"); GH("%"); GH("Amount"); GH("%"); GH("Amount");

                decimal gstPct = _m.IGST > 0 ? _m.IgstRate : (_m.CgstRate + _m.SgstRate);
                string Fmt(decimal v) => v == 0 ? "" : v.ToString("0.##");

                t.Cell().Border(0.5f).BorderColor("#000000").Padding(3)
                    .Text($"G.S.T {gstPct:0.#}%").FontSize(8.5f);
                t.Cell().Border(0.5f).BorderColor("#000000").Padding(3).AlignCenter()
                    .Text(Fmt(_m.CgstRate)).FontSize(8.5f);
                t.Cell().Border(0.5f).BorderColor("#000000").Padding(3).AlignRight()
                    .Text(_m.CGST == 0 ? "" : _m.CGST.ToString("F2")).FontSize(8.5f);
                t.Cell().Border(0.5f).BorderColor("#000000").Padding(3).AlignCenter()
                    .Text(Fmt(_m.SgstRate)).FontSize(8.5f);
                t.Cell().Border(0.5f).BorderColor("#000000").Padding(3).AlignRight()
                    .Text(_m.SGST == 0 ? "" : _m.SGST.ToString("F2")).FontSize(8.5f);
                t.Cell().Border(0.5f).BorderColor("#000000").Padding(3).AlignCenter()
                    .Text(Fmt(_m.IgstRate)).FontSize(8.5f);
                t.Cell().Border(0.5f).BorderColor("#000000").Padding(3).AlignRight()
                    .Text(_m.IGST == 0 ? "" : _m.IGST.ToString("F2")).FontSize(8.5f);
            });

            row.ConstantItem(8);

            // Amounts — right ~45%
            row.RelativeItem(45).Column(col =>
            {
                void AR(string lbl, string val, bool bold = false, bool border = false)
                {
                    col.Item().Row(r =>
                    {
                        if (border)
                        {
                            r.RelativeItem().BorderTop(0.75f).BorderColor("#000000")
                                .PaddingTop(2).Text(lbl).FontSize(bold ? 9f : 8.5f).Bold();
                            r.ConstantItem(75).BorderTop(0.75f).BorderColor("#000000")
                                .PaddingTop(2).AlignRight().Text(val).FontSize(bold ? 9f : 8.5f).Bold();
                        }
                        else
                        {
                            var lb = r.RelativeItem().Text(lbl).FontSize(8.5f);
                            var vl = r.ConstantItem(75).AlignRight().Text(val).FontSize(8.5f);
                            if (bold) { lb.Bold(); vl.Bold(); }
                        }
                    });
                }

                decimal gstTotal = _m.CGST + _m.SGST + _m.IGST;
                decimal gstPct   = _m.IGST > 0 ? _m.IgstRate : (_m.CgstRate + _m.SgstRate);

                AR("Discount",        _m.Discount == 0 ? "0.00" : _m.Discount.ToString("F2"));
                AR("Taxable Amount",  _m.TaxableAmount.ToString("F2"));
                AR($"GST {gstPct:0.#}%", gstTotal.ToString("F2"));
                AR("Round Off",       _m.RoundOff.ToString("F2"));
                AR("NET AMOUNT (Rs.)", _m.NetAmount.ToString("F2"), bold: true, border: true);
            });
        });
    }

    // ── 7. Rupees in words ────────────────────────────────────────────────
    private void AmountInWords(IContainer c)
    {
        c.BorderTop(0.75f).BorderColor("#000000")
         .BorderBottom(0.75f).BorderColor("#000000")
         .PaddingVertical(3).Row(row =>
         {
             row.AutoItem().Text("Rupees in words :").FontSize(8.5f).Medium();
             row.ConstantItem(5);
             row.RelativeItem()
                .Text(NumberToWordsConverter.ConvertAmount(_m.NetAmount))
                .FontSize(8.5f).SemiBold();
         });
    }

    // ── 8. Bank + Terms | Signature ───────────────────────────────────────
    private void BottomSection(IContainer c)
    {
        c.Row(row =>
        {
            // Left: Bank + Terms
            row.RelativeItem(3).Column(col =>
            {
                col.Item().Text("Bank Details").FontSize(8.5f).SemiBold();
                col.Item().PaddingTop(2).Table(t =>
                {
                    t.ColumnsDefinition(cd => { cd.ConstantColumn(55); cd.RelativeColumn(); });
                    void BR(string l, string v)
                    {
                        t.Cell().PaddingBottom(1).Text(l).FontSize(8.5f);
                        t.Cell().PaddingBottom(1).Text(v).FontSize(8.5f).SemiBold();
                    }
                    BR("Bank Name :",  _m.Company.BankName);
                    BR("Bank A/C :",   _m.Company.BankAccount);
                    BR("Bank IFSC :",  _m.Company.IFSC);
                    if (!string.IsNullOrWhiteSpace(_m.Company.BankBranch))
                        BR("Branch :", _m.Company.BankBranch);
                });

                col.Item().PaddingTop(5).Text("Terms & conditions :").FontSize(8.5f).SemiBold();
                string tc = string.IsNullOrWhiteSpace(_m.Company.TermsAndConditions)
                    ? "* Payment of will be accepted by Cross Cheque or Order Draft only.\n* Goods once sold will not be taken back.* Payment strictly within 30 days."
                    : _m.Company.TermsAndConditions;
                col.Item().PaddingTop(1).Text(tc).FontSize(8f);
            });

            // Thin rule
            row.ConstantItem(1).Background("#AAAAAA");

            // Right: Signature
            row.RelativeItem(2).PaddingLeft(8).Column(col =>
            {
                col.Item().AlignRight()
                   .Text("Certified that the particulars given\nabove are true and correct.")
                   .FontSize(7.5f).Italic();
                col.Item().PaddingTop(4).AlignRight()
                   .Text($"For {_m.Company.Name}").FontSize(9.5f).Bold();
                col.Item().PaddingTop(28).AlignRight()
                   .Text("Authorised Signatory").FontSize(8.5f);
                col.Item().PaddingTop(8).Row(r =>
                {
                    r.RelativeItem().AlignCenter()
                        .Text("Subject to Mumbai Jurisdiction").FontSize(7.5f).Italic();
                    r.AutoItem().Text("E.& O.E.").FontSize(7.5f);
                });
            });
        });
    }
}
