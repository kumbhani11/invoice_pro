using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using InvoicePro.Data.SQLite;
using InvoicePro.Models;
using InvoicePro.Services;
using InvoicePro.UI;
using InvoicePro.UI.NewBill;
using InvoicePro.Utils;
using InvoicePro.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace InvoicePro.UI.CreditNote;

public partial class CreditNoteViewModel : ViewModelBase
{
    private readonly string _defaultCompanyName;
    private decimal _cgst, _sgst, _igst, _roundOff;
    private bool _suppressNumberChange;
    private bool _dateOfSupplyWasInitialized;

    // ── Company & Customer ────────────────────────────────────────────────
    [ObservableProperty] private CompanyProfile _selectedCompany = new();
    [ObservableProperty] private string _companyName      = string.Empty;
    [ObservableProperty] private string _companyHsn       = "6203";
    [ObservableProperty] private string _companyAddress1  = string.Empty;
    [ObservableProperty] private string _companyAddress2  = string.Empty;
    [ObservableProperty] private string _companyPhone     = string.Empty;
    [ObservableProperty] private string _companyGstin     = string.Empty;
    [ObservableProperty] private string _companyState     = string.Empty;
    [ObservableProperty] private string _companyStateCode = string.Empty;
    [ObservableProperty] private ObservableCollection<CustomerModel> _customers = new();
    [ObservableProperty] private CustomerModel? _selectedCustomer;
    [ObservableProperty] private CustomerModel? _supplyToCustomer;
    [ObservableProperty] private bool _useSameCustomer;

    [ObservableProperty] private string _billToName      = string.Empty;
    [ObservableProperty] private string _billToAddress   = string.Empty;
    [ObservableProperty] private string _billToGstin     = string.Empty;
    [ObservableProperty] private string _billToState     = string.Empty;
    [ObservableProperty] private string _billToStateCode = string.Empty;

    [ObservableProperty] private string _supplyToName      = string.Empty;
    [ObservableProperty] private string _supplyToAddress   = string.Empty;
    [ObservableProperty] private string _supplyToGstin     = string.Empty;
    [ObservableProperty] private string _supplyToState     = string.Empty;
    [ObservableProperty] private string _supplyToStateCode = string.Empty;

    // ── Credit note header ────────────────────────────────────────────────
    [ObservableProperty] private string _invoiceNumber    = $"CN-{DateTime.Now:yyMMddHHmmss}";
    [ObservableProperty] private DateTimeOffset _invoiceDate = DateTimeOffset.Now;
    [ObservableProperty] private string _invoiceState     = string.Empty;
    [ObservableProperty] private string _invoiceStateCode = string.Empty;
    [ObservableProperty] private DateTime _invoiceDateOnly   = DateTime.Now;
    [ObservableProperty] private string _invoiceDateString   = DateTime.Now.ToString("dd/MM/yyyy");
    [ObservableProperty] private string _originalInvNo       = string.Empty;

    // ── Transport ─────────────────────────────────────────────────────────
    [ObservableProperty] private string _reverseCharge       = "No";
    [ObservableProperty] private string _transportName       = string.Empty;
    [ObservableProperty] private DateTimeOffset _dateOfSupply = DateTimeOffset.Now;
    [ObservableProperty] private string _dateOfSupplyString   = DateTime.Now.ToString("dd/MM/yyyy");
    [ObservableProperty] private string _placeOfSupply        = string.Empty;

    [ObservableProperty] private bool _isInterState;
    [ObservableProperty] private string _statusText = "Ready";
    [ObservableProperty] private bool _isPrinting;

    public string[] ReverseChargeOptions { get; } = { "No", "Yes" };

    // ── Totals ────────────────────────────────────────────────────────────
    [ObservableProperty] private decimal _discountPercent;
    [ObservableProperty] private string  _discountPercentText = "0";
    [ObservableProperty] private decimal _discountAmount;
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

    // ── Preview ───────────────────────────────────────────────────────────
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

    public ObservableCollection<InvoiceItemModel> InvoiceItems { get; } = new();

    // ── Constructors ──────────────────────────────────────────────────────
    public CreditNoteViewModel() : this("AVANI ENTERPRISE") { }

    public CreditNoteViewModel(string selectedCompanyName)
    {
        _defaultCompanyName = selectedCompanyName;
        SelectedCompany     = DummyDataStore.GetCompanyProfile(selectedCompanyName);
        PreviewCompanyName  = SelectedCompany.CompanyName;
        Customers           = new ObservableCollection<CustomerModel>(DummyDataStore.Customers);

        // Only reload customers when non-company data changes (e.g. a new customer was added).
        // Company changes are handled by MainViewModel which creates a fresh CreditNoteViewModel.
        SessionContext.CustomersChanged += async () => await LoadCustomersFromDbAsync();

        InvoiceItems.CollectionChanged += OnCollectionChanged;
        if (InvoiceItems.Count == 0)
            InvoiceItems.Add(new InvoiceItemModel { Hsn = CompanyHsn, Uom = "Pcs" });

        UseSameCustomer = true;
        _ = Task.WhenAll(LoadCompanyFromDbAsync(), LoadCustomersFromDbAsync());
    }

    // ── DB loaders ────────────────────────────────────────────────────────
    private async Task LoadCustomersFromDbAsync()
    {
        try
        {
            using var db = new BillingDbContext();
            var list = await db.Customers.AsNoTracking().ToListAsync();
            if (list != null && list.Count > 0)
            {
                Customers = new ObservableCollection<CustomerModel>(
                    list.ConvertAll(c => new CustomerModel
                    {
                        Id = c.Id, CustomerName = c.Name, Address = c.Address,
                        GSTIN = c.GSTIN, State = c.State, StateCode = c.StateCode
                    }));
                return;
            }
        }
        catch { }
        Customers = new ObservableCollection<CustomerModel>(DummyDataStore.Customers);
    }

    private async Task LoadCompanyFromDbAsync()
    {
        try
        {
            var company = SessionContext.CurrentCompany;
            using var db = new BillingDbContext();

            if (company == null)
            {
                company = await db.Companies.AsNoTracking().FirstOrDefaultAsync();
                if (company != null) SessionContext.CurrentCompany = company;
            }

            if (company != null)
            {
                var profile = DummyDataStore.GetCompanyProfile(company.Name ?? _defaultCompanyName);

                company.Name             = string.IsNullOrWhiteSpace(company.Name)             ? _defaultCompanyName  : company.Name;
                company.RegisteredOffice = string.IsNullOrWhiteSpace(company.RegisteredOffice) ? profile.AddressLine1 : company.RegisteredOffice;
                company.SalesOffice      = string.IsNullOrWhiteSpace(company.SalesOffice)      ? profile.AddressLine2 : company.SalesOffice;
                company.Phone            = string.IsNullOrWhiteSpace(company.Phone)            ? profile.Contact      : company.Phone;
                company.GSTIN            = string.IsNullOrWhiteSpace(company.GSTIN)            ? profile.GSTIN        : company.GSTIN;
                company.State            = string.IsNullOrWhiteSpace(company.State)            ? profile.State        : company.State;
                company.StateCode        = string.IsNullOrWhiteSpace(company.StateCode)        ? profile.StateCode    : company.StateCode;

                CompanyName      = company.Name;
                CompanyAddress1  = company.RegisteredOffice;
                CompanyAddress2  = company.SalesOffice;
                CompanyPhone     = company.Phone;
                CompanyGstin     = company.GSTIN;
                CompanyState     = company.State;
                CompanyStateCode = company.StateCode;
                CompanyHsn       = string.IsNullOrWhiteSpace(company.HSN) ? "6203" : company.HSN;
                foreach (var row in InvoiceItems) row.Hsn = CompanyHsn;

                InvoiceState     = company.State ?? string.Empty;
                InvoiceStateCode = company.StateCode ?? string.Empty;
                InvoiceDate      = DateTimeOffset.Now;
                InvoiceDateOnly  = InvoiceDate.DateTime;

                // CN- prefix + next number from CreditNotes table
                try
                {
                    var prefixSetting = await db.ApplicationSettings.AsNoTracking()
                        .FirstOrDefaultAsync(s => s.Key == "CreditNotePrefix");
                    string prefix = !string.IsNullOrWhiteSpace(prefixSetting?.Value)
                        ? prefixSetting.Value.Trim().ToUpperInvariant()
                        : "CN";

                    var last = await db.CreditNotes.AsNoTracking()
                        .OrderByDescending(c => c.Id).FirstOrDefaultAsync();
                    var next = (last?.Id ?? 0) + 1;
                    _suppressNumberChange = true;
                    InvoiceNumber = $"{prefix}-{next}";
                    _suppressNumberChange = false;
                }
                catch { }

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
        catch { }
    }

    // ── Customer change handlers ──────────────────────────────────────────
    partial void OnSelectedCustomerChanged(CustomerModel? value)
    {
        if (value is null)
        {
            BillToName = BillToAddress = BillToGstin = BillToState = BillToStateCode = string.Empty;
            return;
        }
        BillToName = value.CustomerName; BillToAddress = value.Address;
        BillToGstin = value.GSTIN; BillToState = value.State; BillToStateCode = value.StateCode;
        if (UseSameCustomer || SupplyToCustomer is null) SupplyToCustomer = value;
        PlaceOfSupply = value.State;
    }

    partial void OnSupplyToCustomerChanged(CustomerModel? value)
    {
        if (value is null)
        {
            SupplyToName = SupplyToAddress = SupplyToGstin = SupplyToState = SupplyToStateCode = string.Empty;
            return;
        }
        SupplyToName = value.CustomerName; SupplyToAddress = value.Address;
        SupplyToGstin = value.GSTIN; SupplyToState = value.State; SupplyToStateCode = value.StateCode;
    }

    partial void OnUseSameCustomerChanged(bool value)
    {
        if (value && SelectedCustomer is not null) SupplyToCustomer = SelectedCustomer;
    }

    // ── Collection wiring ─────────────────────────────────────────────────
    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems != null)
            foreach (InvoiceItemModel row in e.NewItems) row.PropertyChanged += OnRowChanged;
        if (e.OldItems != null)
            foreach (InvoiceItemModel row in e.OldItems) row.PropertyChanged -= OnRowChanged;
        ReindexRows();
        CalculateTotals();
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(InvoiceItemModel.Amount)) CalculateTotals();
    }

    // ── Date sync ─────────────────────────────────────────────────────────
    partial void OnInvoiceDateChanged(DateTimeOffset value)
    {
        if (InvoiceDateOnly.Date != value.DateTime.Date) InvoiceDateOnly = value.DateTime;
        if (!_dateOfSupplyWasInitialized) DateOfSupply = value;
    }

    partial void OnInvoiceDateOnlyChanged(DateTime value)
    {
        var dto = new DateTimeOffset(value.Date);
        if (InvoiceDate.Date != dto.Date) InvoiceDate = dto;
    }

    partial void OnInvoiceDateStringChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        if (DateTime.TryParseExact(value.Trim(), "dd/MM/yyyy", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var dt))
        {
            var dto = new DateTimeOffset(dt.Date);
            if (InvoiceDate.Date != dto.Date) InvoiceDate = dto;
            if (InvoiceDateOnly.Date != dt.Date) InvoiceDateOnly = dt.Date;
        }
        else NavigationService.SetStatus?.Invoke("Invalid date format. Use dd/MM/yyyy.");
    }

    partial void OnDateOfSupplyStringChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        if (DateTime.TryParseExact(value.Trim(), "dd/MM/yyyy", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var dt))
        {
            var dto = new DateTimeOffset(dt.Date);
            if (DateOfSupply.Date != dto.Date) { _dateOfSupplyWasInitialized = true; DateOfSupply = dto; }
        }
        else NavigationService.SetStatus?.Invoke("Invalid date of supply format. Use dd/MM/yyyy.");
    }

    partial void OnDateOfSupplyChanged(DateTimeOffset value)
    {
        var fmt = value.DateTime.ToString("dd/MM/yyyy");
        if (DateOfSupplyString != fmt) DateOfSupplyString = fmt;
    }

    partial void OnInvoiceNumberChanged(string value)
    {
        if (_suppressNumberChange) return;
        if (string.IsNullOrWhiteSpace(value)) return;
        var txt = value.Trim();
        var parts = txt.Split(',');
        var normalized = new System.Collections.Generic.List<string>();
        var pattern = new Regex("^([A-Za-z]+)-(\\d+)$");
        foreach (var p in parts)
        {
            var m = pattern.Match(p.Trim());
            if (m.Success)
                normalized.Add($"{m.Groups[1].Value.ToUpperInvariant()}-{m.Groups[2].Value}");
            else
            {
                NavigationService.SetStatus?.Invoke("Credit note number should be like CN-1 or CN-1, CN-2");
                return;
            }
        }
        var result = string.Join(", ", normalized);
        if (result != value)
        {
            _suppressNumberChange = true;
            InvoiceNumber = result;
            _suppressNumberChange = false;
        }
    }

    private void ReindexRows()
    {
        for (int i = 0; i < InvoiceItems.Count; i++) InvoiceItems[i].SNo = i + 1;
    }

    // ── Totals ────────────────────────────────────────────────────────────
    partial void OnDiscountPercentTextChanged(string value)
    {
        if (!decimal.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
            parsed = 0m;
        DiscountPercent = Math.Max(0m, Math.Min(100m, parsed));
        CalculateTotals();
    }

    partial void OnDiscountPercentChanged(decimal value) { }
    partial void OnDiscountAmountChanged(decimal value)  { }
    partial void OnGstPercentageChanged(decimal value)   => CalculateTotals();
    partial void OnIsInterStateChanged(bool value)       => CalculateTotals();

    private void CalculateTotals()
    {
        try
        {
            var rawSub = InvoiceItems.Count > 0 ? InvoiceItems.Sum(r => r.Qty * r.Rate) : 0m;
            var flat   = rawSub > 0m ? Math.Round(rawSub * DiscountPercent / 100m, 2) : 0m;
            DiscountAmount = flat;

            var result = InvoiceCalculationService.Calculate(
                InvoiceItems.Select(r => new InvoiceLineItemInput { Quantity = r.Qty, Rate = r.Rate }),
                flat, GstPercentage, isInterState: IsInterState);

            SubTotal      = result.SubTotal;
            TotalQuantity = (int)InvoiceItems.Sum(r => r.Qty);
            TaxableAmount = result.TaxableAmount;
            CgstAmount    = result.CgstAmount;
            SgstAmount    = result.SgstAmount;
            _cgst         = result.CgstAmount;
            _sgst         = result.SgstAmount;
            _igst         = result.IgstAmount;
            _roundOff     = result.RoundOffAmount;
            TaxTotal      = result.TaxTotal;
            GrandTotal    = result.GrandTotal;
            RoundOffAmount = result.RoundOffAmount;
            TotalAmount   = result.GrandTotal;

            if (IsInterState)
            {
                PreviewCgstRate = PreviewCgstAmount = PreviewSgstRate = PreviewSgstAmount = string.Empty;
                PreviewIgstRate   = GstPercentage.ToString("0.#");
                PreviewIgstAmount = result.IgstAmount.ToString("F2");
            }
            else
            {
                PreviewCgstRate   = (GstPercentage / 2m).ToString("0.#");
                PreviewCgstAmount = result.CgstAmount.ToString("F2");
                PreviewSgstRate   = (GstPercentage / 2m).ToString("0.#");
                PreviewSgstAmount = result.SgstAmount.ToString("F2");
                PreviewIgstRate = PreviewIgstAmount = string.Empty;
            }
            PreviewGstLabel      = $"GST {GstPercentage:0.#}%";
            PreviewAmountInWords = NumberToWordsConverter.ConvertAmount(result.GrandTotal);
            AmountInWords        = PreviewAmountInWords;
        }
        catch { }
    }

    partial void OnGrandTotalChanged(decimal value)
    {
        TotalAmount          = value;
        PreviewAmountInWords = NumberToWordsConverter.ConvertAmount(value);
    }

    // ── Preview toggle ────────────────────────────────────────────────────
    [ObservableProperty] private bool _isPreviewVisible = false;
    [RelayCommand] private void TogglePreview() => IsPreviewVisible = !IsPreviewVisible;

    // ── Row commands ──────────────────────────────────────────────────────
    [RelayCommand] private void AddRow()    => InvoiceItems.Add(new InvoiceItemModel { Hsn = CompanyHsn, Uom = "Pcs" });
    [RelayCommand] private void RemoveRow() { if (InvoiceItems.Count > 0) InvoiceItems.RemoveAt(InvoiceItems.Count - 1); }

    [RelayCommand]
    private void DeleteRow(InvoiceItemModel? row) { if (row != null) InvoiceItems.Remove(row); }

    // ── Print ─────────────────────────────────────────────────────────────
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
            await SaveCreditNoteAsync();
            StatusText = "Preparing PDF…";
            if (PrintRequested != null) await PrintRequested.Invoke();
            StatusText = "Printing…";
        }
        catch (Exception ex) { StatusText = $"Error: {ex.Message}"; }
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
        if (filled.Count == 0) { StatusText = "Add at least one product row before printing."; return false; }
        if (string.IsNullOrWhiteSpace(InvoiceNumber)) { StatusText = "Credit note number is required."; return false; }
        return true;
    }

    // ── Save ──────────────────────────────────────────────────────────────
    [RelayCommand]
    private async Task SaveCreditNoteAsync()
    {
        if (InvoiceItems.Count == 0) return;

        using var db = new BillingDbContext();
        using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            decimal taxable = Math.Max(SubTotal - DiscountAmount, 0);
            var note = new Models.CreditNote
            {
                CreditNoteNumber  = InvoiceNumber,
                CreditNoteDate    = InvoiceDate.DateTime,
                CustomerName      = string.IsNullOrWhiteSpace(BillToName)      ? (SelectedCustomer?.CustomerName ?? "Cash Customer") : BillToName,
                CustomerGSTIN     = string.IsNullOrWhiteSpace(BillToGstin)     ? (SelectedCustomer?.GSTIN ?? "")    : BillToGstin,
                CustomerPhone     = "",
                CustomerAddress   = string.IsNullOrWhiteSpace(BillToAddress)   ? (SelectedCustomer?.Address ?? "")  : BillToAddress,
                CustomerState     = string.IsNullOrWhiteSpace(BillToState)     ? (SelectedCustomer?.State ?? "")    : BillToState,
                CustomerStateCode = string.IsNullOrWhiteSpace(BillToStateCode) ? (SelectedCustomer?.StateCode ?? "") : BillToStateCode,
                ShippingName      = string.IsNullOrWhiteSpace(SupplyToName)      ? (SupplyToCustomer?.CustomerName ?? "") : SupplyToName,
                ShippingAddress   = string.IsNullOrWhiteSpace(SupplyToAddress)   ? (SupplyToCustomer?.Address ?? "")     : SupplyToAddress,
                ShippingGSTIN     = string.IsNullOrWhiteSpace(SupplyToGstin)     ? (SupplyToCustomer?.GSTIN ?? "")        : SupplyToGstin,
                ShippingState     = string.IsNullOrWhiteSpace(SupplyToState)     ? (SupplyToCustomer?.State ?? "")         : SupplyToState,
                ShippingStateCode = string.IsNullOrWhiteSpace(SupplyToStateCode) ? (SupplyToCustomer?.StateCode ?? "")     : SupplyToStateCode,
                ReverseCharge     = string.IsNullOrWhiteSpace(ReverseCharge) ? "No" : ReverseCharge,
                TransportName     = TransportName?.Trim() ?? "",
                DateOfSupply      = DateOfSupply.DateTime,
                PlaceOfSupply     = PlaceOfSupply?.Trim() ?? "",
                OriginalInvNo     = OriginalInvNo?.Trim() ?? "",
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

            var existing = await db.CreditNotes
                .Include(c => c.Items)
                .FirstOrDefaultAsync(c => c.CreditNoteNumber == InvoiceNumber);

            if (existing == null)
            {
                db.CreditNotes.Add(note);
                await db.SaveChangesAsync();
            }
            else
            {
                note = existing;
                note.CreditNoteDate    = InvoiceDate.DateTime;
                note.CustomerName      = string.IsNullOrWhiteSpace(BillToName)      ? (SelectedCustomer?.CustomerName ?? "Cash Customer") : BillToName;
                note.CustomerGSTIN     = string.IsNullOrWhiteSpace(BillToGstin)     ? (SelectedCustomer?.GSTIN ?? "")    : BillToGstin;
                note.CustomerPhone     = "";
                note.CustomerAddress   = string.IsNullOrWhiteSpace(BillToAddress)   ? (SelectedCustomer?.Address ?? "")  : BillToAddress;
                note.CustomerState     = string.IsNullOrWhiteSpace(BillToState)     ? (SelectedCustomer?.State ?? "")    : BillToState;
                note.CustomerStateCode = string.IsNullOrWhiteSpace(BillToStateCode) ? (SelectedCustomer?.StateCode ?? "") : BillToStateCode;
                note.ShippingName      = string.IsNullOrWhiteSpace(SupplyToName)      ? (SupplyToCustomer?.CustomerName ?? "") : SupplyToName;
                note.ShippingAddress   = string.IsNullOrWhiteSpace(SupplyToAddress)   ? (SupplyToCustomer?.Address ?? "")     : SupplyToAddress;
                note.ShippingGSTIN     = string.IsNullOrWhiteSpace(SupplyToGstin)     ? (SupplyToCustomer?.GSTIN ?? "")        : SupplyToGstin;
                note.ShippingState     = string.IsNullOrWhiteSpace(SupplyToState)     ? (SupplyToCustomer?.State ?? "")         : SupplyToState;
                note.ShippingStateCode = string.IsNullOrWhiteSpace(SupplyToStateCode) ? (SupplyToCustomer?.StateCode ?? "")     : SupplyToStateCode;
                note.ReverseCharge     = string.IsNullOrWhiteSpace(ReverseCharge) ? "No" : ReverseCharge;
                note.TransportName     = TransportName?.Trim() ?? "";
                note.DateOfSupply      = DateOfSupply.DateTime;
                note.PlaceOfSupply     = PlaceOfSupply?.Trim() ?? "";
                note.OriginalInvNo     = OriginalInvNo?.Trim() ?? "";
                note.TotalQuantity     = (int)InvoiceItems.Sum(r => r.Qty);
                note.GrossAmount       = SubTotal;
                note.Discount          = DiscountAmount;
                note.TaxableAmount     = taxable;
                note.CGST              = _cgst;
                note.SGST              = _sgst;
                note.IGST              = _igst;
                note.RoundOff          = _roundOff;
                note.NetAmount         = GrandTotal;
                note.PrintedAmountInWords = PreviewAmountInWords;
                db.CreditNoteItems.RemoveRange(existing.Items);
                await db.SaveChangesAsync();
            }

            foreach (var row in InvoiceItems)
            {
                db.CreditNoteItems.Add(new Models.CreditNoteItem
                {
                    CreditNoteId = note.Id,
                    Description  = row.ProductDescription ?? "",
                    Fit          = row.Fit   ?? "",
                    Size         = row.Size  ?? "",
                    HSN          = row.Hsn   ?? "",
                    UOM          = row.Uom,
                    ProductCode  = row.ProductCode?.Trim() ?? "",
                    Quantity     = row.Qty,
                    Rate         = row.Rate,
                    TaxRate      = row.TaxRate > 0 ? row.TaxRate : GstPercentage,
                    Amount       = row.Amount
                });
            }

            await db.SaveChangesAsync();
            await tx.CommitAsync();
            NavigationService.SetStatus?.Invoke($"Credit note {note.CreditNoteNumber} saved.");
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // ── Load for edit ─────────────────────────────────────────────────────
    public async Task LoadForEditAsync(Models.CreditNote cn)
    {
        Models.CreditNote full = cn;
        if (cn.Items.Count == 0)
        {
            try
            {
                using var db = new BillingDbContext();
                full = await db.CreditNotes.Include(c => c.Items)
                           .FirstOrDefaultAsync(c => c.Id == cn.Id) ?? cn;
            }
            catch { }
        }

        _suppressNumberChange = true;
        InvoiceNumber = full.CreditNoteNumber;
        _suppressNumberChange = false;

        var d = new DateTimeOffset(full.CreditNoteDate);
        InvoiceDate = d; InvoiceDateOnly = full.CreditNoteDate;
        InvoiceDateString = full.CreditNoteDate.ToString("dd/MM/yyyy");

        ReverseCharge = string.IsNullOrWhiteSpace(full.ReverseCharge) ? "No" : full.ReverseCharge;
        TransportName = full.TransportName ?? string.Empty;
        PlaceOfSupply = full.PlaceOfSupply ?? string.Empty;
        OriginalInvNo = full.OriginalInvNo ?? string.Empty;
        _dateOfSupplyWasInitialized = true;
        DateOfSupply = full.DateOfSupply == default ? d : new DateTimeOffset(full.DateOfSupply);
        DateOfSupplyString = (full.DateOfSupply == default ? full.CreditNoteDate : full.DateOfSupply).ToString("dd/MM/yyyy");

        var matched = Customers.FirstOrDefault(c =>
            string.Equals(c.CustomerName, full.CustomerName, StringComparison.OrdinalIgnoreCase));
        if (matched != null)
        {
            SelectedCustomer = matched;
        }
        else
        {
            SelectedCustomer = null;
            BillToName = full.CustomerName ?? string.Empty; BillToAddress = full.CustomerAddress ?? string.Empty;
            BillToGstin = full.CustomerGSTIN ?? string.Empty; BillToState = full.CustomerState ?? string.Empty;
            BillToStateCode = full.CustomerStateCode ?? string.Empty;
        }

        SupplyToName = full.ShippingName ?? string.Empty; SupplyToAddress = full.ShippingAddress ?? string.Empty;
        SupplyToGstin = full.ShippingGSTIN ?? string.Empty; SupplyToState = full.ShippingState ?? string.Empty;
        SupplyToStateCode = full.ShippingStateCode ?? string.Empty;
        UseSameCustomer = string.Equals(full.CustomerName, full.ShippingName, StringComparison.OrdinalIgnoreCase);

        if (full.GrossAmount > 0 && full.Discount > 0)
            DiscountPercentText = Math.Round(full.Discount / full.GrossAmount * 100m, 4)
                .ToString("0.####", CultureInfo.InvariantCulture);
        else
            DiscountPercentText = "0";

        if (full.TaxableAmount > 0)
        {
            if (full.IGST > 0) { IsInterState = true;  GstPercentage = Math.Round(full.IGST / full.TaxableAmount * 100m, 1); }
            else                { IsInterState = false; GstPercentage = Math.Round((full.CGST + full.SGST) / full.TaxableAmount * 100m, 1); }
        }

        InvoiceItems.Clear();
        foreach (var item in full.Items)
            InvoiceItems.Add(new InvoiceItemModel
            {
                ProductDescription = item.Description ?? string.Empty,
                ProductCode        = item.ProductCode  ?? string.Empty,
                Fit                = item.Fit   ?? string.Empty,
                Size               = item.Size  ?? string.Empty,
                Hsn                = item.HSN   ?? CompanyHsn,
                Uom                = item.UOM   ?? "Pcs",
                TaxRate            = item.TaxRate,
                Qty                = item.Quantity,
                Rate               = item.Rate,
            });
        if (InvoiceItems.Count == 0)
            InvoiceItems.Add(new InvoiceItemModel { Hsn = CompanyHsn, Uom = "Pcs" });

        StatusText = $"Editing credit note {full.CreditNoteNumber}";
    }

    // ── Reset ─────────────────────────────────────────────────────────────
    [RelayCommand]
    private async Task ClearForm()
    {
        _dateOfSupplyWasInitialized = false;
        SelectedCustomer    = null;
        DiscountPercent     = 0; DiscountPercentText = "0"; DiscountAmount = 0;
        GstPercentage       = 5m;
        InvoiceItems.Clear();
        InvoiceItems.Add(new InvoiceItemModel { Hsn = CompanyHsn, Uom = "Pcs" });
        InvoiceDate         = DateTimeOffset.Now;
        InvoiceDateString   = DateTime.Now.ToString("dd/MM/yyyy");
        InvoiceState        = CompanyState;
        InvoiceStateCode    = CompanyStateCode;
        ReverseCharge       = "No";
        TransportName       = string.Empty;
        DateOfSupply        = DateTimeOffset.Now;
        DateOfSupplyString  = DateTime.Now.ToString("dd/MM/yyyy");
        PlaceOfSupply       = string.Empty;
        OriginalInvNo       = string.Empty;
        StatusText          = "Ready";

        try
        {
            using var db = new BillingDbContext();
            var prefixSetting = await db.ApplicationSettings.AsNoTracking()
                .FirstOrDefaultAsync(s => s.Key == "CreditNotePrefix");
            string prefix = !string.IsNullOrWhiteSpace(prefixSetting?.Value)
                ? prefixSetting.Value.Trim().ToUpperInvariant() : "CN";
            var last = await db.CreditNotes.AsNoTracking().OrderByDescending(c => c.Id).FirstOrDefaultAsync();
            var next = (last?.Id ?? 0) + 1;
            _suppressNumberChange = true;
            InvoiceNumber = $"{prefix}-{next}";
            _suppressNumberChange = false;
        }
        catch { InvoiceNumber = $"CN-{DateTime.Now:yyMMddHHmmss}"; }
    }
}
