using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using InvoicePro.Data.SQLite;
using InvoicePro.Models;
using InvoicePro.Services;
using InvoicePro.Utils;
using InvoicePro.ViewModels;

namespace InvoicePro.UI.Bills;

public partial class BillsViewModel : ViewModelBase
{
    [ObservableProperty] private ObservableCollection<Invoice> _invoicesList = new();
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private DateTimeOffset? _searchDate;
    [ObservableProperty] private Invoice? _selectedInvoice;

    // Set from code-behind to show confirmation dialogs
    public Func<string, string, Task<bool>>? ConfirmAsync { get; set; }

    public bool CanCancelSelected => SelectedInvoice != null && !SelectedInvoice.IsCancelled;
    public bool CanDeleteSelected => SelectedInvoice != null;

    public BillsViewModel()
    {
        _ = LoadInvoicesAsync();
    }

    [RelayCommand]
    private async Task LoadInvoicesAsync()
    {
        using var db = new BillingDbContext();
        var query = db.Invoices.AsQueryable();

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            query = query.Where(i => i.InvoiceNumber.Contains(SearchText) || i.CustomerName.Contains(SearchText));
        }

        if (SearchDate.HasValue)
        {
            var date = SearchDate.Value.Date;
            query = query.Where(i => i.InvoiceDate.Date == date);
        }

        var result = await query.OrderByDescending(i => i.InvoiceDate).ThenByDescending(i => i.Id).ToListAsync();
        InvoicesList = new ObservableCollection<Invoice>(result);
    }

    partial void OnSelectedInvoiceChanged(Invoice? value)
    {
        OnPropertyChanged(nameof(CanCancelSelected));
        OnPropertyChanged(nameof(CanDeleteSelected));
    }

    async partial void OnSearchTextChanged(string value)
    {
        await LoadInvoicesAsync();
    }
    
    async partial void OnSearchDateChanged(DateTimeOffset? value)
    {
        await LoadInvoicesAsync();
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = string.Empty;
        SearchDate = null;
    }

    [RelayCommand]
    private async Task PrintSelectedAsync()
    {
        if (SelectedInvoice == null) return;
        
        using var db = new BillingDbContext();
        var fullInvoice = await db.Invoices
            .Include(i => i.Items)
            .FirstOrDefaultAsync(i => i.Id == SelectedInvoice.Id);
            
        var company = await db.Companies.FirstOrDefaultAsync() ?? new Company { Name = "COMPANY NAME" };

        if (fullInvoice != null)
        {
            try
            {
                // Derive GST rates from saved amounts and taxable base — never hardcode
                decimal taxable = fullInvoice.TaxableAmount;
                decimal cgstRate = 0m, sgstRate = 0m, igstRate = 0m;
                if (taxable > 0)
                {
                    if (fullInvoice.IGST > 0)
                        igstRate = Math.Round(fullInvoice.IGST / taxable * 100m, 4);
                    else
                    {
                        cgstRate = Math.Round(fullInvoice.CGST / taxable * 100m, 4);
                        sgstRate = Math.Round(fullInvoice.SGST / taxable * 100m, 4);
                    }
                }

                var printModel = new PrintDocumentModel
                {
                    DocumentType = "TAX_INVOICE",
                    DocumentNumber = fullInvoice.InvoiceNumber,
                    DocumentDate = fullInvoice.InvoiceDate.ToString("dd/MM/yyyy"),
                    Company = company,
                    Customer = new PrintCustomerModel 
                    { 
                        Name = fullInvoice.CustomerName ?? "", 
                        Address = fullInvoice.CustomerAddress ?? "",
                        Phone = fullInvoice.CustomerPhone ?? "",
                        GSTIN = fullInvoice.CustomerGSTIN ?? "",
                        City = "",
                        State = fullInvoice.CustomerState ?? "",
                        StateCode = fullInvoice.CustomerStateCode ?? ""
                    },
                    Supply = new PrintCustomerModel 
                    { 
                        Name = !string.IsNullOrWhiteSpace(fullInvoice.ShippingName) ? fullInvoice.ShippingName : fullInvoice.CustomerName ?? "",
                        Address = !string.IsNullOrWhiteSpace(fullInvoice.ShippingAddress) ? fullInvoice.ShippingAddress : fullInvoice.CustomerAddress ?? "",
                        Phone = fullInvoice.CustomerPhone ?? "",
                        GSTIN = !string.IsNullOrWhiteSpace(fullInvoice.ShippingGSTIN) ? fullInvoice.ShippingGSTIN : fullInvoice.CustomerGSTIN ?? "",
                        City = "",
                        State = !string.IsNullOrWhiteSpace(fullInvoice.ShippingState) ? fullInvoice.ShippingState : fullInvoice.CustomerState ?? "",
                        StateCode = !string.IsNullOrWhiteSpace(fullInvoice.ShippingStateCode) ? fullInvoice.ShippingStateCode : fullInvoice.CustomerStateCode ?? ""
                    },
                    GrossAmount = fullInvoice.GrossAmount,
                    Discount = fullInvoice.Discount,
                    TaxableAmount = fullInvoice.TaxableAmount,
                    CGST = fullInvoice.CGST,
                    SGST = fullInvoice.SGST,
                    IGST = fullInvoice.IGST,
                    RoundOff = fullInvoice.RoundOff,
                    NetAmount = fullInvoice.NetAmount,
                    CgstRate = cgstRate,
                    SgstRate = sgstRate,
                    IgstRate = igstRate,
                    Items = fullInvoice.Items.Select(x => new PrintItemModel 
                    {
                        ProductDescription = x.Description ?? "",
                        ProductAttribute = x.Fit ?? "",
                        Size = x.Size ?? "",
                        HSN = x.HSN ?? "",
                        Quantity = x.Quantity,
                        UOM = x.UOM ?? "Pcs",
                        Rate = x.Rate,
                        Amount = x.Amount
                    }).ToList(),
                    Transport = !string.IsNullOrWhiteSpace(fullInvoice.TransportName) ? fullInvoice.TransportName : "Mahendra",
                    ReverseCharge = string.Equals(fullInvoice.ReverseCharge, "Yes", StringComparison.OrdinalIgnoreCase),
                    DateOfSupply = fullInvoice.DateOfSupply == default ? fullInvoice.InvoiceDate.ToString("dd/MM/yyyy") : fullInvoice.DateOfSupply.ToString("dd/MM/yyyy"),
                    PlaceOfSupply = !string.IsNullOrWhiteSpace(fullInvoice.PlaceOfSupply) ? fullInvoice.PlaceOfSupply : "Mumbai",
                };

                var doc = new MasterDocumentTemplate(printModel);
                string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"Invoice_{fullInvoice.InvoiceNumber}.pdf");
                doc.GeneratePdf(path);
                
                PdfLauncher.Open(path);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Error printing: " + ex.Message);
            }
        }
    }

    [RelayCommand]
    private async Task CancelSelectedAsync()
    {
        if (SelectedInvoice == null || SelectedInvoice.IsCancelled) return;

        if (ConfirmAsync != null)
        {
            bool ok = await ConfirmAsync(
                "Cancel Invoice",
                $"Cancel invoice {SelectedInvoice.InvoiceNumber}? This cannot be undone.");
            if (!ok) return;
        }

        try
        {
            using var db = new BillingDbContext();
            var invoice = await db.Invoices.FindAsync(SelectedInvoice.Id);
            if (invoice != null)
            {
                invoice.IsCancelled = true;
                await db.SaveChangesAsync();
                await LoadInvoicesAsync();
            }
        }
        catch (Exception ex)
        {
            NavigationService.SetStatus?.Invoke($"Cancel failed: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task DeleteSelectedAsync()
    {
        if (SelectedInvoice == null) return;

        if (ConfirmAsync != null)
        {
            bool ok = await ConfirmAsync(
                "Delete Invoice",
                $"Permanently delete invoice {SelectedInvoice.InvoiceNumber}? This cannot be undone.");
            if (!ok) return;
        }

        try
        {
            using var db = new BillingDbContext();
            // Load with items so EF cascade-deletes children before the parent
            var invoice = await db.Invoices
                .Include(i => i.Items)
                .FirstOrDefaultAsync(i => i.Id == SelectedInvoice.Id);
            if (invoice != null)
            {
                db.InvoiceItems.RemoveRange(invoice.Items);
                db.Invoices.Remove(invoice);
                await db.SaveChangesAsync();
                SelectedInvoice = null;
                await LoadInvoicesAsync();
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Delete failed: {ex.Message}");
            NavigationService.SetStatus?.Invoke($"Delete failed: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task EditSelectedAsync()
    {
        if (SelectedInvoice == null) return;

        // Load full invoice with line items before handing off
        using var db = new BillingDbContext();
        var full = await db.Invoices
            .Include(i => i.Items)
            .FirstOrDefaultAsync(i => i.Id == SelectedInvoice.Id);

        if (full != null && NavigationService.EditInvoice != null)
            await NavigationService.EditInvoice(full);
    }
}
