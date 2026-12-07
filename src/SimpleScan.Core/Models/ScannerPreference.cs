using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SimpleScan.Core.Models;

/// <summary>
/// How one scanner is treated in the list: whether it is offered, where it sits,
/// and whether it is the one that opens with the app.
/// </summary>
public class ScannerPreference : INotifyPropertyChanged
{
    private string _name = string.Empty;
    private bool _enabled = true;
    private bool _isDefault;

    public string Id { get; set; } = string.Empty;

    public string Name
    {
        get => _name;
        set => SetField(ref _name, value);
    }

    public bool Enabled
    {
        get => _enabled;
        set => SetField(ref _enabled, value);
    }

    public bool IsDefault
    {
        get => _isDefault;
        set => SetField(ref _isDefault, value);
    }

    public int Order { get; set; }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
