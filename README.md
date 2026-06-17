# CPU 虚拟化解锁工具

检测并管理占用 CPU 虚拟化的应用程序和服务。支持 VMware、VirtualBox、Hyper-V、WSL2、Docker、QEMU/KVM 及主流 Android 模拟器。

## 功能

- 扫描所有虚拟化相关进程并分类展示
- 显示进程 PID、内存占用、类型、可执行路径
- 支持单个/批量/全部结束选中的虚拟化进程
- 展示 Windows 虚拟化相关服务状态
- 自动提取并显示进程图标
- WinUI 3 现代界面，支持 Mica 背景

## 系统要求

- Windows 10 (build 17763+) / Windows 11
- [Windows App SDK](https://learn.microsoft.com/windows/apps/windows-app-sdk/) 运行时（首次运行自动安装）
- .NET 8 运行时

## 构建

```bash
git clone https://github.com/FallenLeeee/UnlockVirtualization
cd UnlockVirtualization
dotnet restore
dotnet build -c Release
```

发布单文件：

```bash
dotnet publish -c Release -f net8.0-windows10.0.22621.0 -p:Platform=x64
```

输出位于 `bin/x64/Release/publish/`。

## 技术栈

- .NET 8 + WinUI 3 (Windows App SDK)
- System.Management (WMI 服务查询)
- System.Drawing.Common (图标提取)

## 许可

MIT
