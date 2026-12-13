using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using InvoicePro.Data.SQLite;
using InvoicePro.Models;
using InvoicePro.Services;
using InvoicePro.Utils;
using InvoicePro.ViewModels;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;

namespace InvoicePro.UI.NewBill;

public partial class NewBillViewModel : ViewModelBase
{
    private readonly string _defaultCompanyName;
    private decimal _cgst, _sgst, _igst, _roundOff;
    private bool _suppressInvoiceNumberChange;
    private bool _dateOfSupplyWasInitialized;

    // ── Company & Customer ────────────────────────────────────────────────
    [ObservableProperty] private CompanyProfile _selectedCompany = new();
    [ObservableProperty] private string _companyName     = string.Empty;
    [ObservableProperty] private string _companyHsn      = "6203";
    [ObservableProperty] private string _companyAddress1 = string.Empty;
    [ObservableProperty] private string _companyAddress2 = string.Empty;
    [ObservableProperty] private string _companyPhone    = string.Empty;
    [ObservableProperty] private string _companyGstin    = string.Empty;
    [ObservableProperty] private string _companyState    = string.Empty;
    [ObservableProperty] private string _companyStateCode = string.Empty;
    [ObservableProperty] private ObservableCollection<CustomerModel> _customers = new();
    [ObservableProperty] private CustomerModel? _selectedCustomer;
    [ObservableProperty] private CustomerModel? _supplyToCustomer;
    [ObservableProperty] private bool _useSameCustomer;

    [ObservableProperty] private string _billToName = string.Empty;
    [ObservableProperty] private string _billToAddress = string.Empty;
    [ObservableProperty] private string _billToGstin = string.Empty;
    [ObservableProperty] private string _billToState = string.Empty;
    [ObservableProperty] private string _billToStateCode = string.Empty;

    [ObservableProperty] private string _supplyToName = string.Empty;
    [ObservableProperty] private string _supplyToAddress = string.Empty;
    [ObservableProperty] private string _supplyToGstin = string.Empty;
    [ObservableProperty] private string _supplyToState = string.Empty;
    [ObservableProperty] private string _supplyToStateCode = string.Empty;

    // ── Invoice info ──────────────────────────────────────────────────────
    [ObservableProperty] private string _invoiceNumber   = $"INV-{DateTime.Now:yyMMddHHmmss}";
    [ObservableProperty] private DateTimeOffset _invoiceDate = DateTimeOffset.Now;
    [ObservableProperty] private string _invoiceState     = string.Empty;
    [ObservableProperty] private string _invoiceStateCode = string.Empty;

    // Friendly Date-only property for XAML DatePicker binding
    [ObservableProperty] private DateTime _invoiceDateOnly = DateTime.Now;
    // Date string property (dd/MM/yyyy) for plain-text entry binding
    [ObservableProperty] private string _invoiceDateString = DateTime.Now.ToString("dd/MM/yyyy");

    // ── Transport ─────────────────────────────────────────────────────────
    [ObservableProperty] private string _reverseCharge        = "No";
    [ObservableProperty] private string _transportName        = "Mahendra";
    [ObservableProperty] private DateTimeOffset _dateOfSupply = DateTimeOffset.Now;
    [ObservableProperty] private string _dateOfSupplyString   = DateTime.Now.ToString("dd/MM/yyyy");
    [ObservableProperty] private string _placeOfSupply        = "Mumbai";

    // ── Inter-state flag (drives CGST+SGST vs IGST) ──────────────────────
    [ObservableProperty] private bool _isInterState;

    // ── Status text shown in the bottom bar ──────────────────────────────
    [ObservableProperty] private string _statusText = "Ready";

    // ── Print busy guard ─────────────────────────────────────────────────
    [ObservableProperty] private bool _isPrinting;

    // ── Reverse charge options ────────────────────────────────────────────
    public string[] ReverseChargeOptions { get; } = { "No", "Yes" };

    // ── Totals ────────────────────────────────────────────────────────────
    [ObservableProperty] private decimal _discountPercent;      // clamped 0-100
    [ObservableProperty] private string  _discountPercentText = "0"; // raw text input
    [ObservableProperty] private decimal _discountAmount;       // computed flat Rs.
    [ObservableProperty] private decimal _subTotal;
    [ObservableProperty] private decimal _taxTotal;
    [ObservableProperty] private decimal _grandTotal;
    [ObservableProperty] private decimal _totalAmount;
    [ObservableProperty] private decimal _gstPercentage  = 5m;
    [ObservableProperty] private int     _totalQuantity;
    [ObservableProperty] private decimal _taxableAmount;
    [ObservableProperty] private decimal _cgstAmount;
    [ObservableProperty] private decimal _sgstAmount;
    [ObservableProperty] private decimal _roundOffAmount;

    // ── Preview — flat properties bound by InvoicePreviewView ─────────────
    [ObservableProperty] private string _previewCompanyName   = string.Empty;
    [ObservableProperty] private string _previewReverseCharge = string.Empty;
    [ObservableProperty] private string _previewTransport     = string.Empty;
    [ObservableProperty] private string _previewDateOfSupply  = string.Empty;
    [ObservableProperty] private string _previewPlaceOfSupply = string.Empty;
    [ObservableProperty] private string _previewCgstRate      = string.Empty;
    [ObservableProperty] private string _previewCgstAmount    = string.Empty;
    [ObservableProperty] private string _previewSgstRate      = string.Empty;
    [ObservableProperty] private string _previewSgstAmount    = string.Empty;
    [ObservableProperty] private string _previewIgstRate      = string.Empty;
    [ObservableProperty] private string _previewIgstAmount    = string.Empty;
    [ObservableProperty] private string _previewAmountInWords = string.Empty;
    [ObservableProperty] private string _previewGstLabel      = string.Empty;

    public string AmountInWords
    {
        get => PreviewAmountInWords;
        set => PreviewAmountInWords = value;
    }

    // Line items
    public ObservableCollection<InvoiceItemModel> InvoiceItems { get; } = new();

    // ── Constructors ──────────────────────────────────────────────────────
    public NewBillViewModel() : this("AVANI ENTERPRISE") { }

    public NewBillViewModel(string selectedCompanyName)
    {
        _defaultCompanyName = selectedCompanyName;
        SelectedCompany = DummyDataStore.GetCompanyProfile(selectedCompanyName);
        PreviewCompanyName = SelectedCompany.CompanyName;
        Customers = new ObservableCollection<CustomerModel>(DummyDataStore.Customers);
        // Reload customers when any other part of the app mutates customers
        SessionContext.CustomersChanged += async () => await LoadCustomersFromDbAsync();
        InvoiceItems.CollectionChanged += OnCollectionChanged;
        // ensure at least one blank row is visible by default for easier data entry
        if (InvoiceItems.Count == 0)
            InvoiceItems.Add(new InvoiceItemModel { Hsn = CompanyHsn, Uom = "Pcs" });
        UseSameCustomer = true;
        // Run both DB loads in parallel for faster startup
        _ = Task.WhenAll(LoadCompanyFromDbAsync(), LoadCustomersFromDbAsync());
    }

    private async Task LoadCustomersFromDbAsync()
    {
        try
        {
            using var db = new BillingDbContext();
            // read-only list — no tracking improves performance
            var list = await db.Customers.AsNoTracking().ToListAsync();
            if (list != null && list.Count > 0)
            {
                Customers = new ObservableCollection<CustomerModel>(
                    list.ConvertAll(c => new CustomerModel
                    {
                        Id = c.Id,
                        CustomerName = c.Name,
                        Address = c.Address,
                        GSTIN = c.GSTIN,
                        State = c.State,
                        StateCode = c.StateCode
                    })
                );
                return;
            }
        }
        catch
        {
            // ignore DB errors and fall back to dummy data
        }

        // Fallback to dummy store if DB empty or unavailable
        Customers = new ObservableCollection<CustomerModel>(DummyDataStore.Customers);
    }

    private async Task LoadCompanyFromDbAsync()
    {
        try
        {
            Company? company = SessionContext.CurrentCompany;

            // Single DB open for both company + invoice prefix queries
            using var db = new BillingDbContext();

            if (company == null)
            {
                company = await db.Companies.AsNoTracking().FirstOrDefaultAsync();
                if (company != null)
                    SessionContext.CurrentCompany = company;
            }

            if (company != null)
            {
                var profile = DummyDataStore.GetCompanyProfile(company.Name ?? _defaultCompanyName);

                company.Name             = string.IsNullOrWhiteSpace(company.Name)             ? _defaultCompanyName      : company.Name;
                company.RegisteredOffice = string.IsNullOrWhiteSpace(company.RegisteredOffice) ? profile.AddressLine1     : company.RegisteredOffice;
                company.SalesOffice      = string.IsNullOrWhiteSpace(company.SalesOffice)      ? profile.AddressLine2     : company.SalesOffice;
                company.Phone            = string.IsNullOrWhiteSpace(company.Phone)            ? profile.Contact          : company.Phone;
                company.GSTIN            = string.IsNullOrWhiteSpace(company.GSTIN)            ? profile.GSTIN            : company.GSTIN;
                company.State            = string.IsNullOrWhiteSpace(company.State)            ? profile.State            : company.State;
                company.StateCode        = string.IsNullOrWhiteSpace(company.StateCode)        ? profile.StateCode        : company.StateCode;
                company.BankName         = string.IsNullOrWhiteSpace(company.BankName)         ? profile.BankName         : company.BankName;
                company.BankBranch       = string.IsNullOrWhiteSpace(company.BankBranch)       ? profile.BankBranch       : company.BankBranch;
                company.BankAccount      = string.IsNullOrWhiteSpace(company.BankAccount)      ? profile.BankAccountNo    : company.BankAccount;
                company.IFSC             = string.IsNullOrWhiteSpace(company.IFSC)             ? profile.BankIFSC         : company.IFSC;

                CompanyName      = company.Name;
                CompanyAddress1  = company.RegisteredOffice;
                CompanyAddress2  = company.SalesOffice;
                CompanyPhone     = company.Phone;
                CompanyGstin     = company.GSTIN;
                CompanyState     = company.State;
                CompanyStateCode = company.StateCode;
                CompanyHsn       = string.IsNullOrWhiteSpace(company.HSN) ? "6203" : company.HSN;
                // Stamp HSN on any rows that were added before the DB load completed
                foreach (var row in InvoiceItems)
                    row.Hsn = CompanyHsn;
                InvoiceState     = company.State ?? string.Empty;
                InvoiceStateCode = company.StateCode ?? string.Empty;
                InvoiceDate      = DateTimeOffset.Now;
                InvoiceDateOnly  = InvoiceDate.DateTime;

                // Invoice prefix + last invoice number — same DB connection
                try
                {
                    var prefixSetting = await db.ApplicationSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == "InvoicePrefix");
                    string prefix = !string.IsNullOrWhiteSpace(prefixSetting?.Value)
                        ? prefixSetting.Value.Trim().ToUpperInvariant()
                        : (!string.IsNullOrWhiteSpace(company.Name) ? company.Name[0].ToString().ToUpperInvariant() : "INV");

                    var lastInvoice = await db.Invoices.AsNoTracking().OrderByDescending(i => i.Id).FirstOrDefaultAsync();
                    var nextNumber = (lastInvoice?.Id ?? 0) + 1;
                    _suppressInvoiceNumberChange = true;
                    InvoiceNumber = $"{prefix}-{nextNumber}";
                    _suppressInvoiceNumberChange = false;
                }
                catch { /* ignore settings fetch failures */ }

                PreviewCompanyName = company.Name;
                SelectedCompany = new CompanyProfile
                {
                    Id            = company.Id,
                    CompanyName   = company.Name ?? string.Empty,
                    AddressLine1  = company.RegisteredOffice ?? string.Empty,
                    AddressLine2  = company.SalesOffice ?? string.Empty,
                    Contact       = company.Phone ?? string.Empty,
                    GSTIN         = company.GSTIN ?? string.Empty,
                    BankName      = company.BankName ?? string.Empty,
                    BankBranch    = company.BankBranch ?? string.Empty,
                    BankAccountNo = company.BankAccount ?? string.Empty,
                    BankIFSC      = company.IFSC ?? string.Empty,
                    State         = company.State ?? string.Empty,
                    StateCode     = company.StateCode ?? string.Empty
                };
                return;
            }

            CompanyName        = SelectedCompany.CompanyName;
            CompanyAddress1    = SelectedCompany.AddressLine1;
            CompanyAddress2    = SelectedCompany.AddressLine2;
            CompanyPhone       = SelectedCompany.Contact;
            CompanyGstin       = SelectedCompany.GSTIN;
            CompanyState       = string.Empty;
            CompanyStateCode   = string.Empty;
            PreviewCompanyName = SelectedCompany.CompanyName;
        }
        catch { /* fall back to DummyDataStore values already set */ }
    }

    // ── Auto-fill when customer is selected ───────────────────────────────
    partial void OnSelectedCustomerChanged(CustomerModel? value)
    {
        if (value is null)
        {
            BillToName = string.Empty;
            BillToAddress = string.Empty;
            BillToGstin = string.Empty;
            BillToState = string.Empty;
            BillToStateCode = string.Empty;
            return;
        }

        BillToName = value.CustomerName;
        BillToAddress = value.Address;
        BillToGstin = value.GSTIN;
        BillToState = value.State;
        BillToStateCode = value.StateCode;

        if (UseSameCustomer || SupplyToCustomer is null)
            SupplyToCustomer = value;

        PlaceOfSupply = value.State;
    }

    partial void OnSupplyToCustomerChanged(CustomerModel? value)
    {
        if (value is null)
        {
            SupplyToName = string.Empty;
            SupplyToAddress = string.Empty;
            SupplyToGstin = string.Empty;
            SupplyToState = string.Empty;
            SupplyToStateCode = string.Empty;
            return;
        }

        SupplyToName = value.CustomerName;
        SupplyToAddress = value.Address;
        SupplyToGstin = value.GSTIN;
        SupplyToState = value.State;
        SupplyToStateCode = value.StateCode;
    }

    partial void OnUseSameCustomerChanged(bool value)
    {
        if (value && SelectedCustomer is not null)
        {
            SupplyToCustomer = SelectedCustomer;
        }
    }

    // ── Collection wiring ─────────────────────────────────────────────────
    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems != null)
            foreach (InvoiceItemModel row in e.NewItems)
                row.PropertyChanged += OnRowChanged;
        if (e.OldItems != null)
            foreach (InvoiceItemModel row in e.OldItems)
                row.PropertyChanged -= OnRowChanged;
        ReindexRows();
        CalculateTotals();
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(InvoiceItemModel.Amount))
            CalculateTotals();
    }

    // Keep InvoiceDateOnly and InvoiceDate in sync
    partial void OnInvoiceDateChanged(DateTimeOffset value)
    {
        if (InvoiceDateOnly.Date != value.DateTime.Date)
            InvoiceDateOnly = value.DateTime;

        if (!_dateOfSupplyWasInitialized)
            DateOfSupply = value;
    }

    partial void OnInvoiceDateOnlyChanged(DateTime value)
    {
        var dto = new DateTimeOffset(value.Date);
        if (InvoiceDate.Date != dto.Date)
            InvoiceDate = dto;
    }

    partial void OnInvoiceDateStringChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        var txt = value.Trim();
        // Accept only dd/MM/yyyy numeric format
        if (DateTime.TryParseExact(txt, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        {
            var dto = new DateTimeOffset(dt.Date);
            if (InvoiceDate.Date != dto.Date)
                InvoiceDate = dto;
            if (InvoiceDateOnly.Date != dt.Date)
                InvoiceDateOnly = dt.Date;
        }
        else
        {
            NavigationService.SetStatus?.Invoke("Invalid date format. Use dd/MM/yyyy (e.g. 12/08/2005).");
        }
    }

    // Keep DateOfSupply (DateTimeOffset) in sync with the plain-text string field
    partial void OnDateOfSupplyStringChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        var txt = value.Trim();
        if (DateTime.TryParseExact(txt, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        {
            var dto = new DateTimeOffset(dt.Date);
            if (DateOfSupply.Date != dto.Date)
            {
                _dateOfSupplyWasInitialized = true;
                DateOfSupply = dto;
            }
        }
        else
        {
            NavigationService.SetStatus?.Invoke("Invalid date of supply format. Use dd/MM/yyyy (e.g. 15/08/2026).");
        }
    }

    // Keep DateOfSupplyString in sync when DateOfSupply changes programmatically
    partial void OnDateOfSupplyChanged(DateTimeOffset value)
    {
        var formatted = value.DateTime.ToString("dd/MM/yyyy");
        if (DateOfSupplyString != formatted)
            DateOfSupplyString = formatted;
    }

    // Validate and normalize invoice number format like "H-425" or comma-separated "H-425, A-876"
    partial void OnInvoiceNumberChanged(string value)
    {
        if (_suppressInvoiceNumberChange) return;
        if (string.IsNullOrWhiteSpace(value)) return;
        var txt = value.Trim();
        var parts = txt.Split(',');
        var normalizedParts = new System.Collections.Generic.List<string>();
        var pattern = new Regex("^([A-Za-z]+)-(\\d+)$");
        foreach (var p in parts)
        {
            var t = p.Trim();
            var m = pattern.Match(t);
            if (m.Success)
            {
                var letters = m.Groups[1].Value.ToUpperInvariant();
                var numbers = m.Groups[2].Value;
                normalizedParts.Add($"{letters}-{numbers}");
            }
            else
            {
                NavigationService.SetStatus?.Invoke("Invoice number should be like H-425 or multiple: H-425, A-876");
                return;
            }
        }

        var normalized = string.Join(", ", normalizedParts);
        if (normalized != value)
        {
            _suppressInvoiceNumberChange = true;
            InvoiceNumber = normalized; // reassign to normalized form
            _suppressInvoiceNumberChange = false;
        }
    }

    private void ReindexRows()
    {
        for (int i = 0; i < InvoiceItems.Count; i++)
            InvoiceItems[i].SNo = i + 1;
    }

    // ── Totals ────────────────────────────────────────────────────────────
    partial void OnDiscountPercentTextChanged(string value)
    {
        // Parse safely — empty/invalid input = 0, no cast exception possible
        if (!decimal.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
            parsed = 0m;
        // Clamp strictly to [0, 100]
        var clamped = Math.Max(0m, Math.Min(100m, parsed));
        DiscountPercent = clamped;
        CalculateTotals();
    }

    partial void OnDiscountPercentChanged(decimal value) { /* driven by OnDiscountPercentTextChanged */ }
    partial void OnDiscountAmountChanged(decimal value)  { /* computed in CalculateTotals */ }
    partial void OnGstPercentageChanged(decimal value)   => CalculateTotals();
    partial void OnIsInterStateChanged(bool value)       => CalculateTotals();

    private void CalculateTotals()
    {
        try
        {
        // Compute subtotal first so discount % is applied to the correct base
        var rawSubTotal = InvoiceItems.Count > 0
            ? InvoiceItems.Sum(item => item.Qty * item.Rate)
            : 0m;
        var flatDiscount = rawSubTotal > 0m
            ? Math.Round(rawSubTotal * DiscountPercent / 100m, 2)
            : 0m;
        DiscountAmount = flatDiscount;

        var result = InvoiceCalculationService.Calculate(
            InvoiceItems.Select(item => new InvoiceLineItemInput { Quantity = item.Qty, Rate = item.Rate }),
            flatDiscount,
            GstPercentage,
            isInterState: IsInterState);

        SubTotal = result.SubTotal;
        TotalQuantity = (int)InvoiceItems.Sum(r => r.Qty);
        TaxableAmount = result.TaxableAmount;
        CgstAmount = result.CgstAmount;
        SgstAmount = result.SgstAmount;
        _cgst = result.CgstAmount;
        _sgst = result.SgstAmount;
        _igst = result.IgstAmount;
        _roundOff = result.RoundOffAmount;
        TaxTotal = result.TaxTotal;
        GrandTotal = result.GrandTotal;
        RoundOffAmount = result.RoundOffAmount;
        TotalAmount = result.GrandTotal;

        if (IsInterState)
        {
            PreviewCgstRate   = string.Empty;
            PreviewCgstAmount = string.Empty;
            PreviewSgstRate   = string.Empty;
            PreviewSgstAmount = string.Empty;
            PreviewIgstRate   = GstPercentage.ToString("0.#");
            PreviewIgstAmount = result.IgstAmount.ToString("F2");
        }
        else
        {
            PreviewCgstRate   = (GstPercentage / 2m).ToString("0.#");
            PreviewCgstAmount = result.CgstAmount.ToString("F2");
            PreviewSgstRate   = (GstPercentage / 2m).ToString("0.#");
            PreviewSgstAmount = result.SgstAmount.ToString("F2");
            PreviewIgstRate   = string.Empty;
            PreviewIgstAmount = string.Empty;
        }
        PreviewGstLabel = $"GST {GstPercentage:0.#}%";
        PreviewAmountInWords = NumberToWordsConverter.ConvertAmount(result.GrandTotal);
        AmountInWords = PreviewAmountInWords;
        }
        catch { /* swallow any unexpected calculation error — UI stays stable */ }
    }

    partial void OnGrandTotalChanged(decimal value)
    {
        TotalAmount = value;
        PreviewAmountInWords = NumberToWordsConverter.ConvertAmount(value);
    }

    // ── Preview toggle ─────────────────────────────────────────────────────
    [ObservableProperty] private bool _isPreviewVisible = false;
    [RelayCommand] private void TogglePreview() => IsPreviewVisible = !IsPreviewVisible;

    // ── Row commands ──────────────────────────────────────────────────────
    [RelayCommand] private void AddRow() => InvoiceItems.Add(new InvoiceItemModel { Hsn = CompanyHsn, Uom = "Pcs" });
    [RelayCommand] private void RemoveRow() { if (InvoiceItems.Count > 0) InvoiceItems.RemoveAt(InvoiceItems.Count - 1); }

    [RelayCommand]
    private void DeleteRow(InvoiceItemModel? row)
    {
        if (row != null) InvoiceItems.Remove(row);
    }

    // ── Print (validate → save → PDF → print) ────────────────────────────
    // The code-behind wires the actual PDF/print step via PrintRequested.
    public Func<Task>? PrintRequested { get; set; }

    [RelayCommand]
    private async Task SwitchCompany() =>
        await (NavigationService.OpenCompanySelection?.Invoke() ?? Task.CompletedTask);

    [RelayCommand(CanExecute = nameof(CanPrint))]
    private async Task PrintAsync()
    {
        if (!ValidateForPrint()) return;
        IsPrinting = true;
        PrintCommand.NotifyCanExecuteChanged();
        try
        {
            StatusText = "Saving…";
            await SaveInvoiceAsync();
            StatusText = "Preparing PDF…";
            if (PrintRequested != null)
                await PrintRequested.Invoke();
            StatusText = "Printing…";
        }
        catch (Exception ex)
        {
            StatusText = $"Error: {ex.Message}";
        }
        finally
        {
            IsPrinting = false;
            PrintCommand.NotifyCanExecuteChanged();
            if (StatusText == "Printing…") StatusText = "Ready";
        }
    }

    private bool CanPrint() => !IsPrinting;

    private bool ValidateForPrint()
    {
        var filled = InvoiceItems.Where(r => r.Rate > 0 || !string.IsNullOrWhiteSpace(r.ProductDescription)).ToList();
        if (filled.Count == 0)
        {
            StatusText = "Add at least one product row before printing.";
            return false;
        }
        if (string.IsNullOrWhiteSpace(InvoiceNumber))
        {
            StatusText = "Invoice number is required.";
            return false;
        }
        return true;
    }

    // ── Save & Print ──────────────────────────────────────────────────────
    [RelayCommand]
    private async Task SaveInvoiceAsync()
    {
        if (InvoiceItems.Count == 0) return;

        using var db = new BillingDbContext();
        using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            decimal taxable = Math.Max(SubTotal - DiscountAmount, 0);
            var invoice = new Invoice
            {
                InvoiceNumber     = InvoiceNumber,
                InvoiceDate       = InvoiceDate.DateTime,
                CustomerName      = string.IsNullOrWhiteSpace(BillToName) ? (SelectedCustomer?.CustomerName ?? "Cash Customer") : BillToName,
                CustomerGSTIN     = string.IsNullOrWhiteSpace(BillToGstin) ? (SelectedCustomer?.GSTIN ?? "") : BillToGstin,
                CustomerPhone     = "",
                CustomerAddress   = string.IsNullOrWhiteSpace(BillToAddress) ? (SelectedCustomer?.Address ?? "") : BillToAddress,
                CustomerState     = string.IsNullOrWhiteSpace(BillToState) ? (SelectedCustomer?.State ?? "") : BillToState,
                CustomerStateCode = string.IsNullOrWhiteSpace(BillToStateCode) ? (SelectedCustomer?.StateCode ?? "") : BillToStateCode,
                ShippingName      = string.IsNullOrWhiteSpace(SupplyToName) ? (SupplyToCustomer?.CustomerName ?? "") : SupplyToName,
                ShippingAddress   = string.IsNullOrWhiteSpace(SupplyToAddress) ? (SupplyToCustomer?.Address ?? "") : SupplyToAddress,
                ShippingGSTIN     = string.IsNullOrWhiteSpace(SupplyToGstin) ? (SupplyToCustomer?.GSTIN ?? "") : SupplyToGstin,
                ShippingState     = string.IsNullOrWhiteSpace(SupplyToState) ? (SupplyToCustomer?.State ?? "") : SupplyToState,
                ShippingStateCode = string.IsNullOrWhiteSpace(SupplyToStateCode) ? (SupplyToCustomer?.StateCode ?? "") : SupplyToStateCode,
                ReverseCharge     = string.IsNullOrWhiteSpace(ReverseCharge) ? "No" : ReverseCharge,
                TransportName     = TransportName?.Trim() ?? "",
                DateOfSupply      = DateOfSupply.DateTime,
                PlaceOfSupply     = PlaceOfSupply?.Trim() ?? "",
                TotalQuantity     = (int)InvoiceItems.Sum(r => r.Qty),
                GrossAmount       = SubTotal,
                Discount          = DiscountAmount,
                TaxableAmount     = taxable,
                CGST              = _cgst,
                SGST              = _sgst,
                IGST              = _igst,
                RoundOff          = _roundOff,
                NetAmount         = GrandTotal,
                PrintedAmountInWords = PreviewAmountInWords,
                IsCancelled       = false
            };

            var existing = await db.Invoices
                .Include(i => i.Items)
                .FirstOrDefaultAsync(i => i.InvoiceNumber == InvoiceNumber);

            if (existing == null)
            {
                db.Invoices.Add(invoice);
                await db.SaveChangesAsync();
            }
            else
            {
                invoice = existing;

                invoice.InvoiceDate = InvoiceDate.DateTime;
                invoice.CustomerName = string.IsNullOrWhiteSpace(BillToName) ? (SelectedCustomer?.CustomerName ?? "Cash Customer") : BillToName;
                invoice.CustomerGSTIN = string.IsNullOrWhiteSpace(BillToGstin) ? (SelectedCustomer?.GSTIN ?? "") : BillToGstin;
                invoice.CustomerPhone = "";
                invoice.CustomerAddress = string.IsNullOrWhiteSpace(BillToAddress) ? (SelectedCustomer?.Address ?? "") : BillToAddress;
                invoice.CustomerState = string.IsNullOrWhiteSpace(BillToState) ? (SelectedCustomer?.State ?? "") : BillToState;
                invoice.CustomerStateCode = string.IsNullOrWhiteSpace(BillToStateCode) ? (SelectedCustomer?.StateCode ?? "") : BillToStateCode;
                invoice.ShippingName = string.IsNullOrWhiteSpace(SupplyToName) ? (SupplyToCustomer?.CustomerName ?? "") : SupplyToName;
                invoice.ShippingAddress = string.IsNullOrWhiteSpace(SupplyToAddress) ? (SupplyToCustomer?.Address ?? "") : SupplyToAddress;
                invoice.ShippingGSTIN = string.IsNullOrWhiteSpace(SupplyToGstin) ? (SupplyToCustomer?.GSTIN ?? "") : SupplyToGstin;
                invoice.ShippingState = string.IsNullOrWhiteSpace(SupplyToState) ? (SupplyToCustomer?.State ?? "") : SupplyToState;
                invoice.ShippingStateCode = string.IsNullOrWhiteSpace(SupplyToStateCode) ? (SupplyToCustomer?.StateCode ?? "") : SupplyToStateCode;
                invoice.ReverseCharge = string.IsNullOrWhiteSpace(ReverseCharge) ? "No" : ReverseCharge;
                invoice.TransportName = TransportName?.Trim() ?? "";
                invoice.DateOfSupply = DateOfSupply.DateTime;
                invoice.PlaceOfSupply = PlaceOfSupply?.Trim() ?? "";
                invoice.TotalQuantity = (int)InvoiceItems.Sum(r => r.Qty);
                invoice.GrossAmount = SubTotal;
                invoice.Discount = DiscountAmount;
                invoice.TaxableAmount = taxable;
                invoice.CGST = _cgst;
                invoice.SGST = _sgst;
                invoice.IGST = _igst;
                invoice.RoundOff = _roundOff;
                invoice.NetAmount = GrandTotal;
                invoice.PrintedAmountInWords = PreviewAmountInWords;

                db.InvoiceItems.RemoveRange(existing.Items);
                await db.SaveChangesAsync();
            }

            foreach (var row in InvoiceItems)
            {
                var productCode = row.ProductCode?.Trim() ?? "";
                var taxRate = row.TaxRate;

                if (string.IsNullOrWhiteSpace(productCode) || taxRate == 0m)
                {
                    var description = row.ProductDescription?.Trim() ?? "";
                    var hsn = row.Hsn?.Trim() ?? "";

                    var product = await db.Products.AsNoTracking()
                        .FirstOrDefaultAsync(p =>
                            (!string.IsNullOrEmpty(description) && p.Description == description)
                            || (!string.IsNullOrEmpty(hsn) && p.HSN == hsn));

                    if (string.IsNullOrWhiteSpace(productCode) && product != null)
                        productCode = product.ProductCode ?? "";

                    if (taxRate == 0m)
                        taxRate = product?.TaxPercentage > 0m
                            ? product.TaxPercentage
                            : GstPercentage;
                }

                db.InvoiceItems.Add(new InvoiceItem
                {
                    InvoiceId   = invoice.Id,
                    Description = row.ProductDescription ?? "",
                    Fit         = row.Fit ?? "",
                    Size        = row.Size ?? "",
                    HSN         = row.Hsn ?? "",
                    UOM         = row.Uom,
                    ProductCode = productCode,
                    Quantity    = row.Qty,
                    Rate        = row.Rate,
                    TaxRate     = taxRate,
                    Amount      = row.Amount
                });
            }

            await db.SaveChangesAsync();
            await tx.CommitAsync();

            NavigationService.SetStatus?.Invoke($"Invoice {invoice.InvoiceNumber} saved.");
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    private void GenerateAndSavePdf(string invoiceNumber)
    {
        try
        {
            var model = DummyDataStore.GetDummyInvoice(SelectedCompany.CompanyName);
            model.InvoiceNo = invoiceNumber;
            if (SelectedCustomer is not null)
            {
                var party = new PartyModel
                {
                    Name      = SelectedCustomer.CustomerName,
                    Address   = SelectedCustomer.Address,
                    GSTIN     = SelectedCustomer.GSTIN,
                    State     = SelectedCustomer.State,
                    StateCode = SelectedCustomer.StateCode
                };
                model.BillingParty  = party;
                model.ShippingParty = party;
            }
            var doc  = new InvoiceDocument(model);
            var path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                $"Invoice_{invoiceNumber}.pdf");
            doc.GeneratePdf(path);
            NavigationService.SetStatus?.Invoke($"PDF saved: {path}");
        }
        catch { /* PDF failure must not block the save */ }
    }

    // ── Load existing invoice for editing ─────────────────────────────────
    public async Task LoadForEditAsync(Invoice invoice)
    {
        // Reload from DB with items if caller didn't include them
        Invoice full = invoice;
        if (invoice.Items.Count == 0)
        {
            try
            {
                using var db = new BillingDbContext();
                full = await db.Invoices.Include(i => i.Items)
                               .FirstOrDefaultAsync(i => i.Id == invoice.Id) ?? invoice;
            }
            catch { /* use what we have */ }
        }

        // ── Invoice header ────────────────────────────────────────────────
        _suppressInvoiceNumberChange = true;
        InvoiceNumber = full.InvoiceNumber;
        _suppressInvoiceNumberChange = false;

        var invDate = new DateTimeOffset(full.InvoiceDate);
        InvoiceDate       = invDate;
        InvoiceDateOnly   = full.InvoiceDate;
        InvoiceDateString = full.InvoiceDate.ToString("dd/MM/yyyy");

        // ── Transport / supply details ────────────────────────────────────
        ReverseCharge      = string.IsNullOrWhiteSpace(full.ReverseCharge) ? "No" : full.ReverseCharge;
        TransportName      = full.TransportName ?? string.Empty;
        PlaceOfSupply      = full.PlaceOfSupply ?? string.Empty;
        _dateOfSupplyWasInitialized = true;
        DateOfSupply       = full.DateOfSupply == default ? invDate : new DateTimeOffset(full.DateOfSupply);
        DateOfSupplyString = (full.DateOfSupply == default ? full.InvoiceDate : full.DateOfSupply).ToString("dd/MM/yyyy");

        // ── Bill-to party (snapshot from saved invoice) ───────────────────
        // Try to match against the loaded customer list first; fall back to raw snapshot
        var matchedCustomer = Customers.FirstOrDefault(c =>
            string.Equals(c.CustomerName, full.CustomerName, StringComparison.OrdinalIgnoreCase));

        if (matchedCustomer != null)
        {
            SelectedCustomer = matchedCustomer;   // triggers OnSelectedCustomerChanged auto-fill
        }
        else
        {
            // No DB match — populate display fields directly from snapshot
            SelectedCustomer = null;
            BillToName      = full.CustomerName      ?? string.Empty;
            BillToAddress   = full.CustomerAddress   ?? string.Empty;
            BillToGstin     = full.CustomerGSTIN     ?? string.Empty;
            BillToState     = full.CustomerState     ?? string.Empty;
            BillToStateCode = full.CustomerStateCode ?? string.Empty;
        }

        // ── Supply-to party ───────────────────────────────────────────────
        SupplyToName      = full.ShippingName      ?? string.Empty;
        SupplyToAddress   = full.ShippingAddress   ?? string.Empty;
        SupplyToGstin     = full.ShippingGSTIN     ?? string.Empty;
        SupplyToState     = full.ShippingState     ?? string.Empty;
        SupplyToStateCode = full.ShippingStateCode ?? string.Empty;
        // Prevent OnSelectedCustomerChanged from overwriting supply-to fields
        UseSameCustomer = string.Equals(full.CustomerName, full.ShippingName, StringComparison.OrdinalIgnoreCase);

        // ── Discount ──────────────────────────────────────────────────────
        // Derive discount % from saved gross/discount amounts
        if (full.GrossAmount > 0 && full.Discount > 0)
        {
            var pct = Math.Round(full.Discount / full.GrossAmount * 100m, 4);
            DiscountPercentText = pct.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
        }
        else
        {
            DiscountPercentText = "0";
        }

        // ── GST rate ──────────────────────────────────────────────────────
        if (full.TaxableAmount > 0)
        {
            if (full.IGST > 0)
            {
                IsInterState  = true;
                GstPercentage = Math.Round(full.IGST / full.TaxableAmount * 100m, 1);
            }
            else if (full.CGST > 0 || full.SGST > 0)
            {
                IsInterState  = false;
                GstPercentage = Math.Round((full.CGST + full.SGST) / full.TaxableAmount * 100m, 1);
            }
        }

        // ── Line items ────────────────────────────────────────────────────
        InvoiceItems.Clear();
        foreach (var item in full.Items)
        {
            InvoiceItems.Add(new InvoiceItemModel
            {
                ProductDescription = item.Description ?? string.Empty,
                ProductCode        = item.ProductCode  ?? string.Empty,
                Fit                = item.Fit           ?? string.Empty,
                Size               = item.Size          ?? string.Empty,
                Hsn                = item.HSN           ?? CompanyHsn,
                Uom                = item.UOM           ?? "Pcs",
                TaxRate            = item.TaxRate,
                Qty                = item.Quantity,
                Rate               = item.Rate,
            });
        }
        if (InvoiceItems.Count == 0)
            InvoiceItems.Add(new InvoiceItemModel { Hsn = CompanyHsn, Uom = "Pcs" });

        StatusText = $"Editing invoice {full.InvoiceNumber}";
    }

    // ── Clear ─────────────────────────────────────────────────────────────
    [RelayCommand]
    private async Task ClearForm()
    {
        _dateOfSupplyWasInitialized = false;
        SelectedCustomer = null;
        DiscountPercent     = 0;
        DiscountPercentText = "0";
        DiscountAmount      = 0;
        GstPercentage    = 5m;
        InvoiceItems.Clear();
        InvoiceItems.Add(new InvoiceItemModel { Hsn = CompanyHsn, Uom = "Pcs" });
        InvoiceDate      = DateTimeOffset.Now;
        InvoiceDateString = DateTime.Now.ToString("dd/MM/yyyy");
        InvoiceState     = CompanyState;
        InvoiceStateCode = CompanyStateCode;
        ReverseCharge    = "No";
        TransportName    = "Mahendra";
        DateOfSupply     = DateTimeOffset.Now;
        DateOfSupplyString = DateTime.Now.ToString("dd/MM/yyyy");
        PlaceOfSupply    = "Mumbai";
        StatusText       = "Ready";

        // Fetch the next invoice number from DB (same logic as initial load)
        try
        {
            using var db = new BillingDbContext();
            var prefixSetting = await db.ApplicationSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == "InvoicePrefix");
            string prefix = !string.IsNullOrWhiteSpace(prefixSetting?.Value)
                ? prefixSetting.Value.Trim().ToUpperInvariant()
                : (!string.IsNullOrWhiteSpace(CompanyName) ? CompanyName[0].ToString().ToUpperInvariant() : "INV");
            var lastInvoice = await db.Invoices.AsNoTracking().OrderByDescending(i => i.Id).FirstOrDefaultAsync();
            var nextNumber = (lastInvoice?.Id ?? 0) + 1;
            _suppressInvoiceNumberChange = true;
            InvoiceNumber = $"{prefix}-{nextNumber}";
            _suppressInvoiceNumberChange = false;
        }
        catch
        {
            InvoiceNumber = $"INV-{DateTime.Now:yyMMddHHmmss}";
        }
    }
}
