using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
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

namespace InvoicePro.UI.CreditNote;

public partial class CreditNotesListViewModel : ViewModelBase
{
    [ObservableProperty] private ObservableCollection<Models.CreditNote> _creditNotesList = new();
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private DateTimeOffset? _searchDate;
    [ObservableProperty] private Models.CreditNote? _selectedCreditNote;

    // Wired by code-behind for confirmation dialogs
    public Func<string, string, Task<bool>>? ConfirmAsync { get; set; }

    public bool CanCancelSelected => SelectedCreditNote != null && !SelectedCreditNote.IsCancelled;
    public bool CanDeleteSelected => SelectedCreditNote != null;

    public CreditNotesListViewModel()
    {
        _ = LoadCreditNotesAsync();
    }

    [RelayCommand]
    private async Task LoadCreditNotesAsync()
    {
        using var db = new BillingDbContext();
        var query = db.CreditNotes.AsQueryable();

        if (!string.IsNullOrWhiteSpace(SearchText))
            query = query.Where(c => c.CreditNoteNumber.Contains(SearchText) || c.CustomerName.Contains(SearchText));

        if (SearchDate.HasValue)
        {
            var date = SearchDate.Value.Date;
            query = query.Where(c => c.CreditNoteDate.Date == date);
        }

        var result = await query.OrderByDescending(c => c.CreditNoteDate).ThenByDescending(c => c.Id).ToListAsync();
        CreditNotesList = new ObservableCollection<Models.CreditNote>(result);
    }

    partial void OnSelectedCreditNoteChanged(Models.CreditNote? value)
    {
        OnPropertyChanged(nameof(CanCancelSelected));
        OnPropertyChanged(nameof(CanDeleteSelected));
    }

    async partial void OnSearchTextChanged(string value) => await LoadCreditNotesAsync();
    async partial void OnSearchDateChanged(DateTimeOffset? value) => await LoadCreditNotesAsync();

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = string.Empty;
        SearchDate = null;
    }

    [RelayCommand]
    private async Task PrintSelectedAsync()
    {
        if (SelectedCreditNote == null) return;

        using var db = new BillingDbContext();
        var full = await db.CreditNotes.Include(c => c.Items)
                           .FirstOrDefaultAsync(c => c.Id == SelectedCreditNote.Id);
        var company = await db.Companies.FirstOrDefaultAsync() ?? new Company { Name = "COMPANY NAME" };

        if (full == null) return;

        try
        {
            decimal taxable  = full.TaxableAmount;
            decimal cgstRate = 0m, sgstRate = 0m, igstRate = 0m;
            if (taxable > 0)
            {
                if (full.IGST > 0)
                    igstRate = Math.Round(full.IGST / taxable * 100m, 4);
                else
                {
                    cgstRate = Math.Round(full.CGST / taxable * 100m, 4);
                    sgstRate = Math.Round(full.SGST / taxable * 100m, 4);
                }
            }

            var printModel = new PrintDocumentModel
            {
                DocumentType          = "CREDIT_NOTE",
                DocumentNumber        = full.CreditNoteNumber,
                DocumentDate          = full.CreditNoteDate.ToString("dd/MM/yyyy"),
                OriginalInvoiceNumber = full.OriginalInvNo ?? "",
                Company        = company,
                Customer = new PrintCustomerModel
                {
                    Name      = full.CustomerName      ?? "",
                    Address   = full.CustomerAddress   ?? "",
                    Phone     = full.CustomerPhone     ?? "",
                    GSTIN     = full.CustomerGSTIN     ?? "",
                    City      = "",
                    State     = full.CustomerState     ?? "",
                    StateCode = full.CustomerStateCode ?? ""
                },
                Supply = new PrintCustomerModel
                {
                    Name      = !string.IsNullOrWhiteSpace(full.ShippingName)      ? full.ShippingName      : full.CustomerName      ?? "",
                    Address   = !string.IsNullOrWhiteSpace(full.ShippingAddress)   ? full.ShippingAddress   : full.CustomerAddress   ?? "",
                    Phone     = full.CustomerPhone ?? "",
                    GSTIN     = !string.IsNullOrWhiteSpace(full.ShippingGSTIN)     ? full.ShippingGSTIN     : full.CustomerGSTIN     ?? "",
                    City      = "",
                    State     = !string.IsNullOrWhiteSpace(full.ShippingState)     ? full.ShippingState     : full.CustomerState     ?? "",
                    StateCode = !string.IsNullOrWhiteSpace(full.ShippingStateCode) ? full.ShippingStateCode : full.CustomerStateCode ?? ""
                },
                GrossAmount   = full.GrossAmount,
                Discount      = full.Discount,
                TaxableAmount = full.TaxableAmount,
                CGST          = full.CGST,
                SGST          = full.SGST,
                IGST          = full.IGST,
                RoundOff      = full.RoundOff,
                NetAmount     = full.NetAmount,
                CgstRate      = cgstRate,
                SgstRate      = sgstRate,
                IgstRate      = igstRate,
                Transport     = !string.IsNullOrWhiteSpace(full.TransportName) ? full.TransportName : "",
                ReverseCharge = string.Equals(full.ReverseCharge, "Yes", StringComparison.OrdinalIgnoreCase),
                DateOfSupply  = full.DateOfSupply == default
                    ? full.CreditNoteDate.ToString("dd/MM/yyyy")
                    : full.DateOfSupply.ToString("dd/MM/yyyy"),
                PlaceOfSupply = !string.IsNullOrWhiteSpace(full.PlaceOfSupply) ? full.PlaceOfSupply : "",
                Items = full.Items.Select(x => new PrintItemModel
                {
                    ProductDescription = x.Description ?? "",
                    ProductAttribute   = x.Fit         ?? "",
                    Size               = x.Size        ?? "",
                    HSN                = x.HSN         ?? "",
                    Quantity           = x.Quantity,
                    UOM                = x.UOM         ?? "Pcs",
                    Rate               = x.Rate,
                    Amount             = x.Amount
                }).ToList()
            };

            var doc  = new MasterDocumentTemplate(printModel);
            var path = Path.Combine(Path.GetTempPath(), $"CreditNote_{full.CreditNoteNumber.Replace(" ", "_")}.pdf");
            doc.GeneratePdf(path);
            PdfLauncher.Open(path);
        }
        catch (Exception ex)
        {
            Console.WriteLine("Error printing credit note: " + ex.Message);
        }
    }

    [RelayCommand]
    private async Task EditSelectedAsync()
    {
        if (SelectedCreditNote == null) return;

        using var db = new BillingDbContext();
        var full = await db.CreditNotes.Include(c => c.Items)
                           .FirstOrDefaultAsync(c => c.Id == SelectedCreditNote.Id);

        if (full != null && NavigationService.EditCreditNote != null)
            await NavigationService.EditCreditNote(full);
    }

    [RelayCommand]
    private async Task CancelSelectedAsync()
    {
        if (SelectedCreditNote == null || SelectedCreditNote.IsCancelled) return;

        if (ConfirmAsync != null)
        {
            bool ok = await ConfirmAsync(
                "Cancel Credit Note",
                $"Cancel credit note {SelectedCreditNote.CreditNoteNumber}? This cannot be undone.");
            if (!ok) return;
        }

        using var db = new BillingDbContext();
        var cn = await db.CreditNotes.FindAsync(SelectedCreditNote.Id);
        if (cn != null)
        {
            cn.IsCancelled = true;
            await db.SaveChangesAsync();
            await LoadCreditNotesAsync();
        }
    }

    [RelayCommand]
    private async Task DeleteSelectedAsync()
    {
        if (SelectedCreditNote == null) return;

        if (ConfirmAsync != null)
        {
            bool ok = await ConfirmAsync(
                "Delete Credit Note",
                $"Permanently delete credit note {SelectedCreditNote.CreditNoteNumber}? This cannot be undone.");
            if (!ok) return;
        }

        try
        {
            using var db = new BillingDbContext();
            var cn = await db.CreditNotes
                .Include(c => c.Items)
                .FirstOrDefaultAsync(c => c.Id == SelectedCreditNote.Id);
            if (cn != null)
            {
                db.CreditNoteItems.RemoveRange(cn.Items);
                db.CreditNotes.Remove(cn);
                await db.SaveChangesAsync();
                SelectedCreditNote = null;
                await LoadCreditNotesAsync();
            }
        }
        catch (Exception ex)
        {
            NavigationService.SetStatus?.Invoke($"Delete failed: {ex.Message}");
        }
    }
}
