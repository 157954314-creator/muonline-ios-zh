using System.Windows.Forms;
using Client.Main;
using Client.Main.Core.Logging;

#if DEBUG
Constants.DataPath = @"D:\MU_OpenSource_Lab\MuMono_Data\S20\Data";
#endif
if (System.Environment.GetEnvironmentVariable("MU_DATA_PATH") is { Length: > 0 } dataPath)
    Constants.DataPath = dataPath;

Application.SetHighDpiMode(HighDpiMode.SystemAware);
if (MuWinDX.WindowsAutoUpdater.TryRunAutoUpdate(args))
    return;
PerformanceRuntimeTuning.Apply();

using var fileLogger = new FileLoggerProvider();
fileLogger.HookGlobalExceptionHandlers();
MuGame.PlatformLoggerProvider = fileLogger;

using var game = new MuGame();
game.Run();
