using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using InvoicePro.Models;
using InvoicePro.Services;
using InvoicePro.UI;
using QuestPDF.Fluent;

namespace InvoicePro.UI.CreditNote;

public partial class CreditNoteView : UserControl
{
    private CreditNoteViewModel? _hookedVm;

    public CreditNoteView()
    {
        InitializeComponent();
        this.DataContextChanged += (_, __) =>
        {
            // Unhook old VM so PrintRequested doesn't point at a stale view
            if (_hookedVm != null)
            {
                _hookedVm.PrintRequested = null;
                _hookedVm = null;
            }
            HookViewModel(this.DataContext as CreditNoteViewModel);
        };
        // DataContext may already be set synchronously by ViewLocator
        HookViewModel(this.DataContext as CreditNoteViewModel);

        var switchBtn = this.FindControl<Button>("SwitchCompanyBtn");
        if (switchBtn != null)
            switchBtn.Click += OnSwitchCompanyClick;
    }

    private void OnSwitchCompanyClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var win = this.VisualRoot as Avalonia.Controls.Window;
        if (win?.DataContext is InvoicePro.ViewModels.MainViewModel mvm &&
            mvm.SwitchCompanyCommand.CanExecute(null))
            mvm.SwitchCompanyCommand.Execute(null);
    }

    private void HookViewModel(CreditNoteViewModel? vm)
    {
        if (vm == null || ReferenceEquals(vm, _hookedVm)) return;
        _hookedVm = vm;

        vm.PrintRequested = async () =>
        {
            await Task.Run(() =>
            {
                var pdfPath = GenerateCreditNotePdf(vm);
                Process.Start(new ProcessStartInfo(pdfPath) { UseShellExecute = true });
            });
            vm.StatusText = "Ready";
            NavigationService.SetStatus?.Invoke($"Credit note {vm.InvoiceNumber} printed.");
        };

        var grid = this.FindControl<DataGrid>("ItemsGrid");
        if (grid == null) return;

        grid.SelectionChanged += (s, e) =>
        {
            try { if (grid.SelectedItem != null) { grid.Focus(); grid.BeginEdit(); } }
            catch { }
        };

        vm.InvoiceItems.CollectionChanged += (s, e) =>
        {
            try
            {
                if (e.NewItems != null && e.NewItems.Count > 0)
                {
                    var newItem = e.NewItems[0];
                    grid.ScrollIntoView(newItem, grid.Columns.Count > 0 ? grid.Columns[0] : null);
                    grid.SelectedItem = newItem;
                    grid.Focus();
                    grid.BeginEdit();
                }
            }
            catch { }
        };
    }

    private static string BuildSafeFileName(string value)
    {
        foreach (var ch in Path.GetInvalidFileNameChars())
            value = value.Replace(ch, '_');
        return string.IsNullOrWhiteSpace(value) ? "CreditNote" : value.Trim();
    }

    private static string GenerateCreditNotePdf(CreditNoteViewModel vm)
    {
        var company = vm.SelectedCompany ?? new CompanyProfile();
        var printModel = new PrintDocumentModel
        {
            DocumentType          = "CREDIT_NOTE",
            DocumentNumber        = vm.InvoiceNumber,
            DocumentDate          = vm.InvoiceDate.DateTime.ToString("dd-MMM-yyyy"),
            OriginalInvoiceNumber = vm.OriginalInvNo ?? string.Empty,
            Company = new Company
            {
                Name             = company.CompanyName,
                RegisteredOffice = company.AddressLine1,
                SalesOffice      = company.AddressLine2,
                Phone            = company.Contact,
                GSTIN            = company.GSTIN,
                State            = vm.InvoiceState,
                StateCode        = vm.InvoiceStateCode,
                BankName         = company.BankName,
                BankBranch       = company.BankBranch,
                BankAccount      = company.BankAccountNo,
                IFSC             = company.BankIFSC
            },
            Customer = new PrintCustomerModel
            {
                Name      = vm.BillToName,
                Address   = vm.BillToAddress,
                Phone     = string.Empty,
                GSTIN     = vm.BillToGstin,
                State     = vm.BillToState,
                StateCode = vm.BillToStateCode
            },
            Supply = new PrintCustomerModel
            {
                Name      = vm.SupplyToName,
                Address   = vm.SupplyToAddress,
                Phone     = string.Empty,
                GSTIN     = vm.SupplyToGstin,
                State     = vm.SupplyToState,
                StateCode = vm.SupplyToStateCode
            },
            ProductAttributeLabel = "DESIGN",
            Transport             = vm.TransportName,
            ReverseCharge         = vm.ReverseCharge.Equals("Yes", StringComparison.OrdinalIgnoreCase),
            DateOfSupply          = vm.DateOfSupply.DateTime.ToString("dd-MMM-yyyy"),
            PlaceOfSupply         = vm.PlaceOfSupply,
            GrossAmount           = vm.SubTotal,
            Discount              = vm.DiscountAmount,
            TaxableAmount         = vm.TaxableAmount,
            CGST                  = vm.IsInterState ? 0m : vm.CgstAmount,
            SGST                  = vm.IsInterState ? 0m : vm.SgstAmount,
            IGST                  = vm.IsInterState ? vm.GrandTotal - vm.TaxableAmount - vm.RoundOffAmount : 0m,
            RoundOff              = vm.RoundOffAmount,
            NetAmount             = vm.GrandTotal,
            CgstRate              = vm.IsInterState ? 0m : vm.GstPercentage / 2m,
            SgstRate              = vm.IsInterState ? 0m : vm.GstPercentage / 2m,
            IgstRate              = vm.IsInterState ? vm.GstPercentage : 0m,
            Items = vm.InvoiceItems.Select((row, _) => new PrintItemModel
            {
                ProductDescription = row.ProductDescription,
                ProductAttribute   = row.Fit,
                Size               = row.Size,
                HSN                = row.Hsn,
                Quantity           = row.Qty,
                UOM                = row.Uom,
                Rate               = row.Rate,
                Amount             = row.Amount
            }).ToList()
        };

        var fileName = BuildSafeFileName(vm.InvoiceNumber).Replace(" ", "_");
        var pdfPath  = Path.Combine(Path.GetTempPath(), $"CreditNote_{fileName}.pdf");
        var doc      = new MasterDocumentTemplate(printModel);
        doc.GeneratePdf(pdfPath);
        return pdfPath;
    }
}
