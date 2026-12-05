using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace GameBooster.Helpers;

/// <summary>
/// Değeri değişince arayüze haber veren sınıfların temeli.
/// (WPF, ekrandaki bağlantıları bu PropertyChanged olayı sayesinde günceller.)
/// </summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
