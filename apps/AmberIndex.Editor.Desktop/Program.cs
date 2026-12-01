using AmberIndex.Editor;
using AmberIndex.Editor.Desktop;

var files = new CommandLineFileAccess(args.Length > 0 ? args[0] : null);
using var game = new EditorGame(files, openAtStartup: files.HasStartupFile);
game.Run();
