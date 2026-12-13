using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace InvoicePro.UI.NewBill;

public class InvoiceItemModel : INotifyPropertyChanged
{
    private string _productDescription = string.Empty;
    private string _fit  = string.Empty;
    private string _size = string.Empty;
    private string _hsn  = string.Empty;
    private decimal _qty = 1;
    private string _uom  = "Pcs";
    private decimal _rate;
    private decimal _taxRate;
    private string _productCode = string.Empty;

    // Text intermediaries — these are what the editing TextBoxes bind to.
    // Parsing happens here so an empty or invalid string never crashes the binding.
    private string _qtyText  = "1";
    private string _rateText = "0";

    // Row index — set by ViewModel after collection changes
    public int SNo { get; set; }

    public string ProductDescription { get => _productDescription; set => Set(ref _productDescription, value); }
    public string Fit  { get => _fit;  set => Set(ref _fit,  value); }
    public string Size { get => _size; set => Set(ref _size, value); }
    public string Hsn  { get => _hsn;  set => Set(ref _hsn,  value); }
    public string Uom  { get => _uom;  set => Set(ref _uom,  value); }

    public string ProductCode
    {
        get => _productCode;
        set => Set(ref _productCode, value);
    }

    // ── QtyText ─────────────────────────────────────────────────────────
    // The DataGrid editing TextBox binds here. Empty or invalid input → 0.
    public string QtyText
    {
        get => _qtyText;
        set
        {
            if (_qtyText == value) return;
            _qtyText = value ?? string.Empty;
            OnPropertyChanged(nameof(QtyText));

            var parsed = ParseDecimal(value);
            if (_qty != parsed)
            {
                _qty = parsed;
                OnPropertyChanged(nameof(Qty));
                Recalculate();
            }
        }
    }

    // ── RateText ─────────────────────────────────────────────────────────
    // The DataGrid editing TextBox binds here. Empty or invalid input → 0.
    public string RateText
    {
        get => _rateText;
        set
        {
            if (_rateText == value) return;
            _rateText = value ?? string.Empty;
            OnPropertyChanged(nameof(RateText));

            var parsed = ParseDecimal(value);
            if (_rate != parsed)
            {
                _rate = parsed;
                OnPropertyChanged(nameof(Rate));
                Recalculate();
            }
        }
    }

    // ── Decimal backing properties ───────────────────────────────────────
    // Read by ViewModel for calculations and by read-only cell templates.
    // Setters keep the text intermediaries in sync (used when ViewModel
    // stamps a value programmatically, e.g. from a loaded invoice).
    public decimal Qty
    {
        get => _qty;
        set
        {
            if (_qty == value) return;
            _qty = value;
            _qtyText = value == 0 ? string.Empty : value.ToString("G29", CultureInfo.InvariantCulture);
            OnPropertyChanged(nameof(Qty));
            OnPropertyChanged(nameof(QtyText));
            Recalculate();
        }
    }

    public decimal Rate
    {
        get => _rate;
        set
        {
            if (_rate == value) return;
            _rate = value;
            _rateText = value == 0 ? string.Empty : value.ToString("G29", CultureInfo.InvariantCulture);
            OnPropertyChanged(nameof(Rate));
            OnPropertyChanged(nameof(RateText));
            Recalculate();
        }
    }

    public decimal TaxRate
    {
        get => _taxRate;
        set => Set(ref _taxRate, value);
    }

    // Read-only — Qty * Rate
    public decimal Amount { get; private set; }

    private void Recalculate()
    {
        Amount = System.Math.Round(_qty * _rate, 2);
        OnPropertyChanged(nameof(Amount));
    }

    // ── Helpers ──────────────────────────────────────────────────────────
    private static decimal ParseDecimal(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0m;
        return decimal.TryParse(text.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out var result)
            ? result
            : 0m;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (Equals(field, value)) return;
        field = value;
        OnPropertyChanged(name);
    }

    private void OnPropertyChanged(string? name) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
