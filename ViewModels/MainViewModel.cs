using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using InvoicePro.UI;
using InvoicePro.Services;
using InvoicePro.UI.Backup;
using InvoicePro.UI.Bills;
using InvoicePro.UI.CreditNote;
using InvoicePro.UI.Customers;
using InvoicePro.UI.NewBill;
using InvoicePro.UI.Reports;
using InvoicePro.UI.Settings;

namespace InvoicePro.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    [ObservableProperty] private ViewModelBase _currentPage;
    [ObservableProperty] private string _statusText = "Ready";
    [ObservableProperty] private string _companyName = "—";
    [ObservableProperty] private string _invoiceCountText = string.Empty;

    // Tab active states
    [ObservableProperty] private bool _isNewBillActive;
    [ObservableProperty] private bool _isBillsActive;
    [ObservableProperty] private bool _isCustomersActive;
    [ObservableProperty] private bool _isCreditNoteActive;
    [ObservableProperty] private bool _isCreditNotesListActive;
    [ObservableProperty] private bool _isReportsActive;
    [ObservableProperty] private bool _isCompanyActive;

    // Shell status bar is hidden when tabs that have their own built-in status bar are active
    public bool IsShellStatusBarVisible => !IsNewBillActive && !IsCreditNoteActive;

    public MainViewModel(string companyName = "AVANI ENTERPRISE")
    {
        _selectedCompanyName = companyName;
        _companyName = companyName;
        // Start with a lightweight placeholder — NewBillViewModel loads async in background
        _currentPage = new LoadingViewModel();
        NavigationService.NavigateTo      = Navigate;
        NavigationService.SetStatus       = text => StatusText = text;
        NavigationService.SetCompany      = name => CompanyName = name;
        NavigationService.SetInvoiceCount = text => InvoiceCountText = text;
        NavigationService.EditInvoice     = EditInvoiceAsync;
        NavigationService.EditCreditNote  = EditCreditNoteAsync;
        IsNewBillActive = true;

        // React to global company changes — always marshal to UI thread
        SessionContext.CurrentCompanyChanged += company =>
        {
            Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                var name = company?.Name ?? _companyName;
                _selectedCompanyName = name;
                CompanyName = name;
                if (CurrentPage is CreditNoteViewModel)
                    Navigate(new CreditNoteViewModel(name));
                else
                    Navigate(new NewBillViewModel(name));
            });
        };

        // Load NewBillViewModel in background, then swap in
        _ = InitNewBillAsync(companyName);
    }

    private async Task InitNewBillAsync(string companyName)
    {
        await Task.Yield(); // let the window render the placeholder first
        Navigate(new NewBillViewModel(companyName));
    }

    // Allow switching company via the NavigationService (MainWindow wires the UI)
    [RelayCommand]
    private async Task SwitchCompany()
    {
        if (NavigationService.OpenCompanySelection != null)
        {
            await NavigationService.OpenCompanySelection();
        }
    }

    private async Task EditCreditNoteAsync(InvoicePro.Models.CreditNote cn)
    {
        var vm = new CreditNoteViewModel(_selectedCompanyName);
        Navigate(vm);
        await Task.Delay(300);
        await vm.LoadForEditAsync(cn);
    }

    private async Task EditInvoiceAsync(InvoicePro.Models.Invoice invoice)
    {
        // Always create a fresh NewBillViewModel so the company loads correctly
        var vm = new NewBillViewModel(_selectedCompanyName);
        Navigate(vm);

        // Give the VM a moment to finish its async DB load before we overwrite fields
        await Task.Delay(300);
        await vm.LoadForEditAsync(invoice);
    }

    

    private string _selectedCompanyName = "AVANI ENTERPRISE";

    private void Navigate(ViewModelBase page)
    {
        CurrentPage            = page;
        IsNewBillActive        = page is NewBillViewModel;
        IsBillsActive          = page is BillsViewModel;
        IsCustomersActive      = page is CustomersViewModel;
        IsCreditNoteActive     = page is CreditNoteViewModel;
        IsCreditNotesListActive = page is CreditNotesListViewModel;
        IsReportsActive        = page is ReportsViewModel;
        IsCompanyActive        = page is SettingsViewModel;
        OnPropertyChanged(nameof(IsShellStatusBarVisible));
    }

    [RelayCommand] private void NewBill()         => Navigate(new NewBillViewModel(_selectedCompanyName));
    [RelayCommand] private void AllBills()         => Navigate(new BillsViewModel());
    [RelayCommand] private void Customers()        => Navigate(new CustomersViewModel());
    [RelayCommand] private void CreditNote()       => Navigate(new CreditNoteViewModel(_selectedCompanyName));
    [RelayCommand] private void AllCreditNotes()   => Navigate(new CreditNotesListViewModel());
    [RelayCommand] private void Reports()          => Navigate(new ReportsViewModel());
    [RelayCommand] private void Company()          => Navigate(new SettingsViewModel());
    [RelayCommand] private void Backup()           => Navigate(new BackupViewModel());
    [RelayCommand] private void Settings()         => Navigate(new SettingsViewModel());
    [RelayCommand] private void Exit()             => Environment.Exit(0);
}
