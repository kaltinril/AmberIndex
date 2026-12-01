namespace AmberIndex.Samples.KniDesktop;

using System;
using System.IO;
using AmberIndex;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

/// <summary>
/// A box crossing the window, its size, speed and colors read from a token file. Saving the file while the game runs
/// changes the box at once: a <see cref="TokenFileWatcher"/> flags the file, and <see cref="TokenSet.ApplyPendingChanges"/>
/// in <see cref="Update"/> reads it on the game thread, updates the handles and raises the events there.
/// </summary>
public sealed class SampleGame : Game
{
    private const int Width = 960;
    private const int Height = 540;

    private readonly GraphicsDeviceManager _graphics;
    private readonly string _folder;
    private readonly TokenSet _tokens = new();
    private TokenFileWatcher? _watcher;
    private SingleTokenHandle _size = null!;
    private SingleTokenHandle _speed = null!;
    private Color _boxColor;
    private Color _background;
    private SpriteBatch? _batch;
    private Texture2D? _pixel;
    private float _x;

    public SampleGame(string folder)
    {
        _folder = folder;
        _graphics = new GraphicsDeviceManager(this) { PreferredBackBufferWidth = Width, PreferredBackBufferHeight = Height };
        IsMouseVisible = true;
    }

    protected override void Initialize()
    {
        // Startup: a missing file or path throws here, so a typo fails at once; content problems never throw.
        _tokens.AddLayer(TokenDocument.LoadFile(Path.Combine(_folder, "tuning.tokens.json")));
        _size = _tokens.Single("Box.Size");
        _speed = _tokens.Single("Box.Speed");
        ReadColors();

        // Events fire inside ApplyPendingChanges, on this thread, for exactly what changed.
        _tokens.Changed += e =>
        {
            foreach (TokenChange change in e.Changes)
            {
                Console.WriteLine($"Reloaded {change.Path}");
            }

            ReadColors();
            ShowState();
        };
        _tokens.ErrorsChanged += e =>
        {
            Console.WriteLine($"{e.Errors.Count} problem(s)");
            foreach (TokenError error in e.Errors)
            {
                Console.WriteLine($"  {error.Severity} {error.Kind} at {error.Path}: {error.Message}");
            }

            ShowState();
        };

        _watcher = new TokenFileWatcher(_tokens, _folder);
        ShowState();
        Console.WriteLine($"Watching {_folder}; edit and save tuning.tokens.json to change the box.");
        base.Initialize();
    }

    protected override void LoadContent()
    {
        _batch = new SpriteBatch(GraphicsDevice);
        _pixel = new Texture2D(GraphicsDevice, 1, 1);
        _pixel.SetData([Color.White]);
    }

    protected override void Update(GameTime gameTime)
    {
        // One flag check when nothing changed; a saved file is read and applied here.
        _tokens.ApplyPendingChanges();

        _x += _speed.Value * (float)gameTime.ElapsedGameTime.TotalSeconds;
        if (_x > Width)
        {
            _x = -_size.Value;
        }

        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(_background);
        var size = (int)_size.Value;
        _batch!.Begin();
        _batch.Draw(_pixel, new Rectangle((int)_x, (Height - size) / 2, size, size), _boxColor);
        _batch.End();
        base.Draw(gameTime);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _watcher?.Dispose();
            _pixel?.Dispose();
            _batch?.Dispose();
            _graphics.Dispose();
        }

        base.Dispose(disposing);
    }

    // A color in error keeps its last good value, which TryGetColor reads; a missing one keeps the fallback.
    private void ReadColors()
    {
        _boxColor = ToColor("Colors.Box", Color.Orange);
        _background = ToColor("Colors.Background", Color.Black);
    }

    private Color ToColor(string path, Color fallback) =>
        _tokens.TryGetColor(path, out var color) && color.TryToSrgbBytes(out var red, out var green, out var blue, out var alpha)
            ? new Color(red, green, blue, alpha)
            : fallback;

    private void ShowState() =>
        Window.Title = $"AmberIndex KNI sample: size {_size.Value}, speed {_speed.Value}, {_tokens.Errors.Count} problem(s)";
}
