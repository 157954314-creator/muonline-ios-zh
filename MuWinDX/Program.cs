using System.Windows.Forms;
using Client.Main;

#if DEBUG
Constants.DataPath = @"D:\MU_OpenSource_Lab\MuMono_Data\S20\Data";
#endif
if (System.Environment.GetEnvironmentVariable("MU_DATA_PATH") is { Length: > 0 } dataPath)
    Constants.DataPath = dataPath;

Application.SetHighDpiMode(HighDpiMode.SystemAware);
if (MuWinDX.WindowsAutoUpdater.TryRunAutoUpdate(args))
    return;
PerformanceRuntimeTuning.Apply();

using var game = new MuGame();
game.Run();
