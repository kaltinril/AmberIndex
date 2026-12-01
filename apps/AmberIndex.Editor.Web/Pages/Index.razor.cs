namespace AmberIndex.Editor.Web.Pages;

using Microsoft.JSInterop;

public sealed partial class Index : System.IDisposable
{
    private EditorGame? _game;
    private DotNetObjectReference<Index>? _self;

    protected override void OnAfterRender(bool firstRender)
    {
        base.OnAfterRender(firstRender);

        if (firstRender)
        {
            _self = DotNetObjectReference.Create(this);
            _ = JsRuntime.InvokeVoidAsync("initRenderJS", _self);
        }
    }

    // Called by requestAnimationFrame in index.html; the browser owns the loop, so KNI runs one tick per frame.
    [JSInvokable]
    public void TickDotNet()
    {
        if (_game is null)
        {
            _game = new EditorGame(new UnavailableFileAccess());
            _game.Run();
        }

        _game.Tick();
    }

    public void Dispose()
    {
        _self?.Dispose();
        _game?.Dispose();
    }
}
