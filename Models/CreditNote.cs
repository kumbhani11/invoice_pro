using System;
using System.Collections.Generic;

namespace InvoicePro.Models;

public class CreditNote
{
    public int Id { get; set; }
    public string CreditNoteNumber { get; set; } = string.Empty;
    public DateTime CreditNoteDate { get; set; } = DateTime.Now;

    // Customer snapshot
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerGSTIN { get; set; } = string.Empty;
    public string CustomerPhone { get; set; } = string.Empty;
    public string CustomerAddress { get; set; } = string.Empty;
    public string CustomerState { get; set; } = string.Empty;
    public string CustomerStateCode { get; set; } = string.Empty;

    // Shipping snapshot
    public string ShippingName { get; set; } = string.Empty;
    public string ShippingAddress { get; set; } = string.Empty;
    public string ShippingGSTIN { get; set; } = string.Empty;
    public string ShippingState { get; set; } = string.Empty;
    public string ShippingStateCode { get; set; } = string.Empty;

    // Totals
    public int TotalQuantity { get; set; }
    public decimal GrossAmount { get; set; }
    public decimal Discount { get; set; }
    public decimal TaxableAmount { get; set; }
    public decimal CGST { get; set; }
    public decimal SGST { get; set; }
    public decimal IGST { get; set; }
    public decimal RoundOff { get; set; }
    public decimal NetAmount { get; set; }

    // State/Status
    public bool IsCancelled { get; set; }
    public string PrintedAmountInWords { get; set; } = string.Empty;

    // Additional details
    public string ReverseCharge { get; set; } = "No";
    public string TransportName { get; set; } = string.Empty;
    public DateTime DateOfSupply { get; set; } = DateTime.Now;
    public string PlaceOfSupply { get; set; } = string.Empty;
    public string OriginalInvNo { get; set; } = string.Empty;

    public List<CreditNoteItem> Items { get; set; } = new();
}
