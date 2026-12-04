using Client.Main;
using Client.Main.Core.Logging;

if (MuWinGL.WindowsAutoUpdater.TryRunAutoUpdate(args))
    return;

using var fileLogger = new FileLoggerProvider();
fileLogger.HookGlobalExceptionHandlers();
MuGame.PlatformLoggerProvider = fileLogger;

// Enable native Windows/OS IME candidate UI in SDL2 BEFORE SDL_Init so Chinese Pinyin/Wubi
// input works seamlessly in MU Helper, Chat, Guild, Letter, and all in-game text fields.
System.Environment.SetEnvironmentVariable("SDL_IME_SHOW_UI", "1");
System.Environment.SetEnvironmentVariable("SDL_HINT_IME_SHOW_UI", "1");
System.Environment.SetEnvironmentVariable("SDL_IME_INTERNAL_EDITING", "0");
System.Environment.SetEnvironmentVariable("SDL_IME_SUPPORT_EXTENDED_TEXT", "1");

#if DEBUG
Constants.DataPath = @"D:\MU_OpenSource_Lab\MuMono_Data\S20\Data";
#endif
if (System.Environment.GetEnvironmentVariable("MU_DATA_PATH") is { Length: > 0 } dataPath)
    Constants.DataPath = dataPath;

using var game = new MuGame();
game.Run();
