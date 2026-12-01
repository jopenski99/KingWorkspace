using Workspace.Infrastructure;
using Workspace.Interop;

namespace Workspace.ViewModels;

/// <summary>Header CPU / RAM meter. <see cref="Update"/> is driven by the main window's clock.</summary>
public sealed class SystemMeterViewModel : ObservableObject
{
    private const double Gb = 1024d * 1024 * 1024;
    private readonly SystemUsage _usage = new();
    private double _cpuPercent;
    private double _ramPercent;
    private string _cpuText = "–";
    private string _ramText = "–";
    private string _toolTipText = "";

    public SystemMeterViewModel() => Update();

    public double CpuPercent { get => _cpuPercent; private set => Set(ref _cpuPercent, value); }
    public double RamPercent { get => _ramPercent; private set => Set(ref _ramPercent, value); }
    public string CpuText { get => _cpuText; private set => Set(ref _cpuText, value); }
    public string RamText { get => _ramText; private set => Set(ref _ramText, value); }
    public string ToolTipText { get => _toolTipText; private set => Set(ref _toolTipText, value); }

    public void Update()
    {
        var cpu = _usage.SampleCpu();
        var (used, total) = SystemUsage.SampleMemory();
        var ram = total > 0 ? 100.0 * used / total : 0;

        CpuPercent = cpu;
        RamPercent = ram;
        CpuText = $"{cpu:0}%";
        RamText = $"{ram:0}%";
        ToolTipText = $"CPU {cpu:0}%  ·  RAM {used / Gb:0.0} / {total / Gb:0.0} GB";
    }
}
