namespace InvoicePro.Models;

public class CreditNoteItem
{
    public int Id { get; set; }
    public int CreditNoteId { get; set; }
    public CreditNote? CreditNote { get; set; }

    // Product snapshot
    public string ProductCode { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Fit { get; set; } = string.Empty;
    public string Size { get; set; } = string.Empty;
    public string HSN { get; set; } = string.Empty;
    public string UOM { get; set; } = string.Empty;

    // Calculation
    public decimal Quantity { get; set; }
    public decimal Rate { get; set; }
    public decimal TaxRate { get; set; }
    public decimal Amount { get; set; }
}
