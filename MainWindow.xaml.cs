using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UnlockVirtualization.Services;
using WinRT.Interop;

namespace UnlockVirtualization
{
    public sealed partial class MainWindow : Window
    {
        private readonly VirtualizationService _service;
        private readonly ObservableCollection<VirtualizationProcess> _processes;
        private bool _isScanning;

        public MainWindow()
        {
            this.InitializeComponent();
            _service = new VirtualizationService();
            _processes = new ObservableCollection<VirtualizationProcess>();
            ProcessListView.ItemsSource = _processes;

            this.Title = "CPU虚拟化解锁工具";
            this.SystemBackdrop = new Microsoft.UI.Xaml.Media.MicaBackdrop();

            var hwnd = WindowNative.GetWindowHandle(this);
            var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
            var appWindow = AppWindow.GetFromWindowId(windowId);

            appWindow.Resize(new Windows.Graphics.SizeInt32(1050, 680));

            var titleBar = appWindow.TitleBar;
            titleBar.ExtendsContentIntoTitleBar = true;
            titleBar.ButtonBackgroundColor = Colors.Transparent;
            titleBar.ButtonInactiveBackgroundColor = Colors.Transparent;

            _ = ScanProcessesAsync();
        }

        private async void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            await ScanProcessesAsync();
        }

        private async Task ScanProcessesAsync()
        {
            if (_isScanning) return;

            bool deepScan = DeepScanCheckBox.IsChecked == true;
            _isScanning = true;
            LoadingRing.IsActive = true;
            LoadingRing.Visibility = Visibility.Visible;
            StatusText.Text = deepScan ? "深度扫描中..." : "正在扫描...";
            RefreshButton.IsEnabled = false;

            try
            {
                var processes = deepScan
                    ? await _service.GetVirtualizationProcessesDeepAsync()
                    : await _service.GetVirtualizationProcessesAsync();

                _processes.Clear();
                foreach (var process in processes)
                {
                    process.PropertyChanged += (s, e) => UpdateSelectedCount();
                    _processes.Add(process);
                }

                var services = _service.GetVirtualizationServices();

                UpdateEmptyState();
                UpdateSelectedCount();

                CountText.Text = $"发现 {_processes.Count} 个占用";
                StatusText.Text = _processes.Count > 0
                    ? (deepScan ? "深度扫描完成" : "正在加载图标...")
                    : (deepScan ? "深度扫描完成，未发现虚拟化占用" : "未发现虚拟化占用");
                LastScanText.Text = $"上次扫描: {DateTime.Now:HH:mm:ss}";
                ServicesCountText.Text = $"虚拟化服务: {services.Count}";

                await LoadIconsAsync();
            }
            catch (Exception ex)
            {
                StatusText.Text = $"扫描失败: {ex.Message}";
            }
            finally
            {
                _isScanning = false;
                LoadingRing.IsActive = false;
                LoadingRing.Visibility = Visibility.Collapsed;
                RefreshButton.IsEnabled = true;
            }
        }

        private async Task LoadIconsAsync()
        {
            foreach (var process in _processes.ToList())
            {
                if (process == null) continue;
                if (!string.IsNullOrEmpty(process.ExecutablePath) && process.ExecutablePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    var iconPath = await _service.GetIconPathForProcess(process.ExecutablePath);
                    if (iconPath != null)
                    {
                        process.IconFilePath = iconPath;
                        process.NotifyIconChanged();
                    }
                }
            }
            bool deepScan = DeepScanCheckBox.IsChecked == true;
            StatusText.Text = _processes.Count > 0
                ? (deepScan ? "深度扫描完成，发现虚拟化占用" : "发现虚拟化占用")
                : (deepScan ? "深度扫描完成，未发现虚拟化占用" : "未发现虚拟化占用");
        }

        private void UpdateEmptyState()
        {
            EmptyStatePanel.Visibility = _processes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateSelectedCount()
        {
            int selectedCount = _processes.Count(p => p.IsSelected);
            SelectedCountText.Text = $"已选中: {selectedCount} 个进程";

            EndSelectedButton.IsEnabled = selectedCount > 0;
            EndAllButton.IsEnabled = _processes.Count > 0;

            SelectAllCheckBox.Checked -= SelectAllCheckBox_Checked;
            SelectAllCheckBox.Unchecked -= SelectAllCheckBox_Unchecked;
            SelectAllCheckBox.IsChecked = _processes.Count > 0 && _processes.All(p => p.IsSelected);
            SelectAllCheckBox.Checked += SelectAllCheckBox_Checked;
            SelectAllCheckBox.Unchecked += SelectAllCheckBox_Unchecked;
        }

        private void SelectAllCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            foreach (var process in _processes)
            {
                if (process.CanTerminate)
                    process.IsSelected = true;
            }
        }

        private void SelectAllCheckBox_Unchecked(object sender, RoutedEventArgs e)
        {
            foreach (var process in _processes)
            {
                process.IsSelected = false;
            }
        }

        private async void TerminateButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is int processId)
            {
                var process = _processes.FirstOrDefault(p => p.ProcessId == processId);
                if (process == null) return;

                var dialog = new ContentDialog
                {
                    Title = "确认结束进程",
                    Content = $"确定要结束进程 {process.ProcessName} (PID: {process.ProcessId}) 吗？",
                    PrimaryButtonText = "确定",
                    CloseButtonText = "取消",
                    XamlRoot = this.Content.XamlRoot
                };

                var result = await dialog.ShowAsync();
                if (result == ContentDialogResult.Primary)
                {
                    if (_service.TerminateProcess(processId))
                    {
                        _processes.Remove(process);
                        UpdateEmptyState();
                        UpdateSelectedCount();
                    }
                    else
                    {
                        await ShowErrorDialog("无法结束该进程，可能权限不足或进程已退出。");
                    }
                }
            }
        }

        private async void EndSelectedButton_Click(object sender, RoutedEventArgs e)
        {
            var selectedProcesses = _processes.Where(p => p.IsSelected && p.CanTerminate).ToList();
            if (selectedProcesses.Count == 0) return;

            var dialog = new ContentDialog
            {
                Title = "确认结束选中进程",
                Content = $"确定要结束选中的 {selectedProcesses.Count} 个进程吗？",
                PrimaryButtonText = "确定",
                CloseButtonText = "取消",
                XamlRoot = this.Content.XamlRoot
            };

            var result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary)
            {
                await TerminateProcessesAsync(selectedProcesses);
            }
        }

        private async void EndAllButton_Click(object sender, RoutedEventArgs e)
        {
            var allProcesses = _processes.Where(p => p.CanTerminate).ToList();
            if (allProcesses.Count == 0) return;

            var dialog = new ContentDialog
            {
                Title = "确认结束所有进程",
                Content = $"确定要结束所有 {allProcesses.Count} 个虚拟化进程吗？",
                PrimaryButtonText = "确定结束",
                CloseButtonText = "取消",
                XamlRoot = this.Content.XamlRoot
            };

            var result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary)
            {
                await TerminateProcessesAsync(allProcesses);
            }
        }

        private async Task TerminateProcessesAsync(List<VirtualizationProcess> processes)
        {
            StatusText.Text = "正在结束进程...";
            RefreshButton.IsEnabled = false;

            var processIds = processes.Select(p => p.ProcessId).ToList();
            int terminatedCount = await _service.TerminateAllProcesses(processIds);

            foreach (var process in processes)
            {
                _processes.Remove(process);
            }

            UpdateEmptyState();
            UpdateSelectedCount();

            StatusText.Text = $"已结束 {terminatedCount} 个进程";
            CountText.Text = $"发现 {_processes.Count} 个占用";

            RefreshButton.IsEnabled = true;

            if (terminatedCount < processes.Count)
            {
                await ShowErrorDialog($"部分进程无法结束，可能是权限不足。成功结束: {terminatedCount}/{processes.Count}");
            }
        }

        private async Task ShowErrorDialog(string message)
        {
            var dialog = new ContentDialog
            {
                Title = "错误",
                Content = message,
                CloseButtonText = "确定",
                XamlRoot = this.Content.XamlRoot
            };

            await dialog.ShowAsync();
        }
    }
}
