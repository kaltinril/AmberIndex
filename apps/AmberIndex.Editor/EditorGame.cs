namespace AmberIndex.Editor;

using System;
using System.Threading;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;
using AmberIndex.Editor.Screens;
using Gum;
using Gum.Forms.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

/// <summary>The editor's KNI game, shared by the desktop and browser heads.</summary>
public sealed class EditorGame : Game
{
    private readonly GraphicsDeviceManager _graphics;
    private readonly IFileAccess _fileAccess;
    private readonly bool _openAtStartup;
    private readonly EditorSnapshot? _snapshot;
    private EditorView? _view;
    private GameLoopSynchronizationContext? _gameLoop;
    private SynchronizationContext? _previousContext;
    private Task? _snapshotSteps;
    private int _framesSinceSteps;

    /// <param name="fileAccess">How the head lets the user pick token files.</param>
    /// <param name="openAtStartup">Whether to open a file through <paramref name="fileAccess"/> as soon as the window is up.</param>
    /// <param name="snapshot">
    /// A scripted run that ends in a PNG of the editor (<see cref="SnapshotTaken"/>); the head drives it with
    /// <see cref="Game.RunOneFrame"/>, which never shows the window.
    /// </param>
    public EditorGame(IFileAccess fileAccess, bool openAtStartup = false, EditorSnapshot? snapshot = null)
    {
        _graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = EditorView.LayoutWidth,
            PreferredBackBufferHeight = EditorView.LayoutHeight,

            // A snapshot's frame time measures the editor's work, not the wait for the display's refresh.
            SynchronizeWithVerticalRetrace = snapshot is null,
        };
        _fileAccess = fileAccess;
        _openAtStartup = openAtStartup;
        _snapshot = snapshot;
        Content.RootDirectory = "Content";
        IsMouseVisible = true;
        Window.Title = "AmberIndex Editor";
    }

    /// <summary>Gets whether the snapshot's PNG has been written.</summary>
    public bool SnapshotTaken { get; private set; }

    /// <summary>Gets the time the last frame's Update and Draw took: the editor's own work, without the platform's present.</summary>
    public TimeSpan LastFrameWork { get; private set; }

    private long _updateStart;

    private static GumService GumUI => GumService.Default;

    protected override void Initialize()
    {
        GumUI.Initialize(this, "GumProject/GumProject.gumj");

        // The editor resumes awaited file access on the caller's context. KNI DesktopGL's game thread has none, so the
        // desktop gets one that runs continuations once per frame. The browser is single-threaded (any continuation runs
        // on the one thread anyway) and its frames stop while the tab is hidden, so it gets none: work queued for the next
        // frame would wait, and the context would outlive the game on the page's only thread.
        if (!OperatingSystem.IsBrowser())
        {
            _previousContext = SynchronizationContext.Current;
            _gameLoop = new GameLoopSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(_gameLoop);
        }

        var screen = new MainScreen();
        screen.AddToRoot();
        _view = new EditorView(screen, _fileAccess);
        if (_openAtStartup)
        {
            _view.Open();
        }

        base.Initialize();
    }

    protected override void Update(GameTime gameTime)
    {
        _updateStart = System.Diagnostics.Stopwatch.GetTimestamp();
        GumUI.Update(gameTime);
        _gameLoop?.RunPending();
        _view?.Refresh();
        AdvanceSnapshot();
        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        // Two frames after the snapshot's steps finish, so the view has redrawn what they changed.
        if (_snapshot is not null && !SnapshotTaken && _framesSinceSteps >= 2)
        {
            var width = GraphicsDevice.PresentationParameters.BackBufferWidth;
            var height = GraphicsDevice.PresentationParameters.BackBufferHeight;
            using var target = new RenderTarget2D(GraphicsDevice, width, height);
            GraphicsDevice.SetRenderTarget(target);
            GraphicsDevice.Clear(EditorView.WindowBackground);
            GumUI.Draw();
            GraphicsDevice.SetRenderTarget(null);
            target.SaveAsPng(_snapshot.Output, width, height);
            SnapshotTaken = true;
        }

        GraphicsDevice.Clear(EditorView.WindowBackground);
        GumUI.Draw();
        base.Draw(gameTime);
        LastFrameWork = System.Diagnostics.Stopwatch.GetElapsedTime(_updateStart);
    }

    protected override void Dispose(bool disposing)
    {
        // The GraphicsDeviceManager is not disposed here: Game.Dispose disposes it, and a second Dispose throws in KNI,
        // which crashed the editor on every window close.
        if (disposing)
        {
            if (_gameLoop is not null && ReferenceEquals(SynchronizationContext.Current, _gameLoop))
            {
                SynchronizationContext.SetSynchronizationContext(_previousContext);
                _gameLoop = null;
            }
        }

        base.Dispose(disposing);
    }

    private void AdvanceSnapshot()
    {
        if (_snapshot is null || _view is null || !_view.HasOpenFile)
        {
            return;
        }

        _snapshotSteps ??= _view.RunAsync(_snapshot);
        if (_snapshotSteps.IsCompleted)
        {
            _framesSinceSteps++;
        }
    }
}
