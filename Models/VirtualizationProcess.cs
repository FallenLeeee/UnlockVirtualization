using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;

namespace UnlockVirtualization
{
    public class VirtualizationProcess : INotifyPropertyChanged
    {
        private bool _isSelected;

        public int ProcessId { get; set; }
        public string ProcessName { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public long MemoryUsage { get; set; }
        public bool CanTerminate { get; set; }
        public string Status { get; set; } = "运行中";
        public string VirtualizationType { get; set; } = string.Empty;
        public string ExecutablePath { get; set; } = string.Empty;
        public string IconGlyph { get; set; } = "\uE713";
        public string? IconFilePath { get; set; }
        public bool IsDeepScanResult { get; set; } = false;

        public Visibility AppIconVisibility => !string.IsNullOrEmpty(IconFilePath) ? Visibility.Visible : Visibility.Collapsed;
        public Visibility FontIconVisibility => string.IsNullOrEmpty(IconFilePath) ? Visibility.Visible : Visibility.Collapsed;

        public void NotifyIconChanged()
        {
            OnPropertyChanged(nameof(IconFilePath));
            OnPropertyChanged(nameof(AppIconVisibility));
            OnPropertyChanged(nameof(FontIconVisibility));
        }

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    OnPropertyChanged();
                }
            }
        }

        public string MemoryDisplay
        {
            get
            {
                if (MemoryUsage >= 1024 * 1024 * 1024)
                    return $"{MemoryUsage / (1024.0 * 1024 * 1024):F1} GB";
                if (MemoryUsage >= 1024 * 1024)
                    return $"{MemoryUsage / (1024.0 * 1024):F1} MB";
                if (MemoryUsage >= 1024)
                    return $"{MemoryUsage / 1024.0:F1} KB";
                return $"{MemoryUsage} B";
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
