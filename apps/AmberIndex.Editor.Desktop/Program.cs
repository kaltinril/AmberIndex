using AmberIndex.Editor;
using AmberIndex.Editor.Desktop;

using var game = new EditorGame(new CommandLineFileAccess(args.Length > 0 ? args[0] : null));
game.Run();
