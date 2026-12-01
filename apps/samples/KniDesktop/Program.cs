using System;
using System.IO;
using AmberIndex.Samples.KniDesktop;

// The folder holding tuning.tokens.json: the Content folder next to the program, or a folder given on the command line
// (for example the sample's own Content folder in the repository, so saving the source file reloads it).
var folder = args.Length > 0 ? Path.GetFullPath(args[0]) : Path.Combine(AppContext.BaseDirectory, "Content");
using var game = new SampleGame(folder);
game.Run();
